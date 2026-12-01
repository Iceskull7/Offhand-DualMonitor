using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace Offhand.Companion
{
    internal static class CompanionMultiboxHoverTest
    {
        [DllImport("user32.dll", SetLastError = true)]
        private static extern IntPtr OpenInputDesktop(uint flags, bool inherit, uint access);
        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool CloseDesktop(IntPtr desktop);
        [DllImport("user32.dll")]
        private static extern IntPtr GetThreadDesktop(uint thread);
        [DllImport("kernel32.dll")]
        private static extern uint GetCurrentThreadId();
        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool GetUserObjectInformation(IntPtr handle, int index, StringBuilder name, int bytes, out int needed);
        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool GetCursorPos(out Point point);
        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool SetCursorPos(int x, int y);
        [DllImport("user32.dll")]
        private static extern IntPtr WindowFromPoint(Point point);
        [DllImport("user32.dll")]
        private static extern IntPtr GetAncestor(IntPtr handle, uint flags);

        private static string DesktopName(IntPtr desktop)
        {
            var name = new StringBuilder(512);
            int needed;
            if (!GetUserObjectInformation(desktop, 2, name, name.Capacity * 2, out needed))
                throw new Win32Exception(Marshal.GetLastWin32Error(), "Could not read the Windows desktop name.");
            return name.ToString();
        }

        private static string UnavailableDesktop()
        {
            if (!Environment.UserInteractive) return "the runner has a noninteractive window station";
            using (var process = Process.GetCurrentProcess())
                if (process.SessionId == 0) return "the runner is in service session 0";
            IntPtr input = OpenInputDesktop(0, false, 1); // DESKTOP_READOBJECTS
            if (input == IntPtr.Zero)
            {
                int error = Marshal.GetLastWin32Error();
                if (error == 5) return "the input desktop is inaccessible (Windows error 5)";
                throw new Win32Exception(error, "Could not open the Windows input desktop.");
            }
            try
            {
                return string.Equals(DesktopName(input), DesktopName(GetThreadDesktop(GetCurrentThreadId())),
                    StringComparison.OrdinalIgnoreCase) ? null : "the runner is on a different desktop from the input cursor";
            }
            finally { CloseDesktop(input); }
        }

        private static void Report(string outcome, string message, string testName = "Windows hover foreground transfer")
        {
            string result = outcome + ": " + message;
            Console.WriteLine(result);
            if (Environment.GetEnvironmentVariable("GITHUB_ACTIONS") != "true") return;
            string level = outcome == "PASS" ? "notice" : outcome == "SKIP" ? "warning" : "error";
            string escaped = result.Replace("%", "%25").Replace("\r", "%0D").Replace("\n", "%0A");
            Console.WriteLine("::" + level + " title=" + testName + "::" + escaped);
            string summary = Environment.GetEnvironmentVariable("GITHUB_STEP_SUMMARY");
            if (!string.IsNullOrEmpty(summary)) File.AppendAllText(summary, "**" + testName + "** — " + result + Environment.NewLine);
        }

        private static WoWClientWindow WaitForWindow(Process child)
        {
            var timer = Stopwatch.StartNew();
            while (timer.ElapsedMilliseconds < 10000)
            {
                child.Refresh();
                if (child.HasExited) throw new Exception("Synthetic WoW client exited before showing its window.");
                IntPtr handle = child.MainWindowHandle;
                if (handle != IntPtr.Zero)
                    return new WoWClientWindow(child.Id, child.StartTime.ToUniversalTime().Ticks,
                        handle, child.MainWindowTitle, child.ProcessName);
                Thread.Sleep(40);
            }
            throw new Exception("Timed out waiting for a synthetic WoW window.");
        }

        private static void Move(Point point)
        {
            if (!SetCursorPos(point.X, point.Y)) throw new Win32Exception(Marshal.GetLastWin32Error(), "Could not move the runner cursor.");
        }

        private static bool TargetIsFocused(WoWClientWindow[] clients, WoWClientWindow expected)
        {
            var reading = MultiboxWindows.ReadHoverFocus(clients);
            return reading.SameTopLevelWindow && expected.SameWindow(reading.UnderPointer)
                && expected.SameWindow(reading.Foreground);
        }

        private static void Hover(WoWClientWindow[] clients, int index, Rectangle slot)
        {
            var client = clients[index];
            var center = new Point(slot.Left + slot.Width / 2, slot.Top + slot.Height / 2);
            // GA_ROOT resolves client-area child windows to the visible application window.
            if (GetAncestor(WindowFromPoint(center), 2) != client.Handle)
                throw new Exception("The test client's tile is covered. " + FocusDetails(client, center));
            Move(new Point(center.X - 3, center.Y - 2));
            Move(center);
            var timer = Stopwatch.StartNew();
            do
            {
                if (TargetIsFocused(clients, client)) break;
                Thread.Sleep(15);
            } while (timer.ElapsedMilliseconds < 3000);
            if (!TargetIsFocused(clients, client))
                throw new Exception("Foreground and pointer target did not match within 3 seconds at rest. " + FocusDetails(client, center));

            timer.Restart();
            do
            {
                if (!TargetIsFocused(clients, client))
                    throw new Exception("Foreground and pointer target matched, then diverged during the dwell. " + FocusDetails(client, center));
                Thread.Sleep(20);
            } while (timer.ElapsedMilliseconds < 1100);
            Point actual;
            if (!GetCursorPos(out actual) || actual != center)
                throw new Exception("The runner cursor did not stay over the target client. " + FocusDetails(client, center));
        }

        private static string FocusDetails(WoWClientWindow client, Point center)
        {
            uint foregroundPid, hitPid;
            IntPtr foreground = NativeMethods.GetForegroundWindow();
            IntPtr hit = GetAncestor(WindowFromPoint(center), 2);
            NativeMethods.GetWindowThreadProcessId(foreground, out foregroundPid);
            NativeMethods.GetWindowThreadProcessId(hit, out hitPid);
            return string.Format("Expected HWND/PID {0}/{1}; foreground {2}/{3}; target-point window {4}/{5}; tracking {6}.",
                client.Handle, client.Pid, foreground, foregroundPid, hit, hitPid, MultiboxWindows.ReadHoverSettings());
        }

        private sealed class ResizeWindow : Form
        {
            protected override CreateParams CreateParams
            {
                get
                {
                    var parameters = base.CreateParams;
                    parameters.ExStyle |= 0x0200; // WS_EX_CLIENTEDGE: a real nonclient edge to remove and restore.
                    return parameters;
                }
            }

            protected override void WndProc(ref Message message)
            {
                if (message.Msg == 0x0005) // WM_SIZE: Windows supplies the client width and height in lParam.
                {
                    long size = message.LParam.ToInt64();
                    Console.WriteLine("{0}x{1}", size & 0xFFFF, (size >> 16) & 0xFFFF);
                    Console.Out.Flush();
                }
                base.WndProc(ref message);
            }
        }

        private static Rectangle WindowBounds(IntPtr handle, bool client)
        {
            NativeMethods.RECT rect;
            if (!(client ? NativeMethods.GetClientRect(handle, out rect) : NativeMethods.GetWindowRect(handle, out rect)))
                throw new Win32Exception(Marshal.GetLastWin32Error(), "Could not read the fixture window rectangle.");
            var origin = new Point(rect.Left, rect.Top);
            if (client && !NativeMethods.ClientToScreen(handle, ref origin))
                throw new Win32Exception(Marshal.GetLastWin32Error(), "Could not locate the fixture client area on screen.");
            return new Rectangle(origin.X, origin.Y, rect.Width, rect.Height);
        }

        private static void CheckResize(string testName)
        {
            if (Environment.OSVersion.Platform != PlatformID.Win32NT)
            {
                Report("SKIP", "The native WM_SIZE fixture requires Windows.", testName);
                return;
            }
            const int GwlExStyle = -20, ExEdges = 0x0001 | 0x0100 | 0x0200 | 0x20000;
            const int borders = NativeMethods.WS_CAPTION | NativeMethods.WS_THICKFRAME | 0x00030000;
            const int popupBits = unchecked((int)0x80000000) | 0x10000000 | 0x04000000 | 0x00080000;
            var messages = new List<string>();
            var start = new ProcessStartInfo(Assembly.GetExecutingAssembly().Location, "--resize-window")
                { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true };
            using (var child = Process.Start(start))
            {
                try
                {
                    child.OutputDataReceived += (sender, args) => { if (args.Data != null) lock (messages) messages.Add(args.Data); };
                    child.BeginOutputReadLine();
                    var client = WaitForWindow(child);
                    var handle = client.Handle;
                    var original = WindowBounds(handle, false);
                    var originalClient = WindowBounds(handle, true);
                    int style = NativeMethods.GetWindowLong(handle, NativeMethods.GWL_STYLE);
                    int extended = NativeMethods.GetWindowLong(handle, GwlExStyle);
                    if ((extended & 0x0200) == 0 || (style & borders) == 0)
                        throw new Exception("Fixture window did not start with the expected title bar and client edge.");

                    var area = Screen.FromHandle(handle).WorkingArea;
                    var target = new Rectangle(area.Left + 20, area.Top + 20, 383, 271);
                    var windows = new MultiboxWindows();
                    windows.Apply(client, target, true);
                    if (WindowBounds(handle, true) != target || WindowBounds(handle, false) != target)
                        throw new Exception("The actual borderless client area or outer bounds failed to fill the assigned rectangle.");
                    int borderless = NativeMethods.GetWindowLong(handle, NativeMethods.GWL_STYLE);
                    if ((borderless & popupBits) != popupBits || (borderless & borders) != 0
                        || (NativeMethods.GetWindowLong(handle, GwlExStyle) & ExEdges) != 0)
                        throw new Exception("Incorrect borderless popup style or remaining nonclient edge.");

                    string pulse = (target.Width + 1) + "x" + target.Height, final = target.Width + "x" + target.Height;
                    var timer = Stopwatch.StartNew();
                    int count;
                    while (true)
                    {
                        lock (messages)
                        {
                            int first = messages.IndexOf(pulse);
                            if (first >= 0 && messages.IndexOf(final, first + 1) >= 0) { count = messages.Count; break; }
                            if (timer.ElapsedMilliseconds >= 3000)
                                throw new Exception("Missing ordered WM_SIZE pulse " + pulse + " then " + final + ". Saw: "
                                    + string.Join(", ", messages.ToArray()));
                        }
                        if (child.HasExited) throw new Exception("Synthetic resize client exited.");
                        Thread.Sleep(20);
                    }
                    windows.Apply(client, target, true);
                    Thread.Sleep(250);
                    lock (messages)
                        if (messages.Count != count) throw new Exception("An unchanged borderless layout sent another WM_SIZE.");

                    windows.Apply(client, target, false);
                    if (WindowBounds(handle, false) != target || WindowBounds(handle, true).Size == target.Size
                        || ((NativeMethods.GetWindowLong(handle, NativeMethods.GWL_STYLE) ^ style) & (popupBits | borders)) != 0
                        || ((NativeMethods.GetWindowLong(handle, GwlExStyle) ^ extended) & ExEdges) != 0)
                        throw new Exception("Reframing failed to restore the original style and client edge at the target bounds.");
                    windows.RestoreAll();
                    if (WindowBounds(handle, false) != original || WindowBounds(handle, true) != originalClient
                        || ((NativeMethods.GetWindowLong(handle, NativeMethods.GWL_STYLE) ^ style) & (popupBits | borders)) != 0
                        || ((NativeMethods.GetWindowLong(handle, GwlExStyle) ^ extended) & ExEdges) != 0)
                        throw new Exception("Full restoration lost the original client area, outer bounds, frame or extended style.");
                }
                finally { if (!child.HasExited) { child.Kill(); child.WaitForExit(); } }
            }
            Report("PASS", "The borderless client received the width+1 and final WM_SIZE in order, filled its assigned rectangle, stayed unchanged on reapply and restored its original frame and bounds.", testName);
        }

        [STAThread]
        public static int Main(string[] args)
        {
            if (args.Length == 1 && args[0] == "--window")
            {
                using (var form = new Form { Text = "Offhand hover fixture", Size = new Size(420, 290) }) Application.Run(form);
                return 0;
            }
            if (args.Length == 1 && args[0] == "--resize-window")
            {
                using (var form = new ResizeWindow { Text = "Offhand resize fixture", Size = new Size(420, 290) })
                    Application.Run(form);
                return 0;
            }
            if (args.Length == 1 && args[0] == "--resize-check")
            {
                const string testName = "Windows borderless client resize";
                try { CheckResize(testName); return 0; }
                catch (Exception ex) { Report("FAIL", ex.Message, testName); return 1; }
            }
            try { Run(); return 0; }
            catch (Exception ex) { Report("FAIL", ex.Message); return 1; }
        }

        private static void Run()
        {
            if (Environment.OSVersion.Platform != PlatformID.Win32NT
                || Environment.GetEnvironmentVariable("GITHUB_ACTIONS") != "true"
                || Environment.GetEnvironmentVariable("RUNNER_ENVIRONMENT") != "github-hosted")
            {
                Report("SKIP", "cursor movement is reserved for a disposable GitHub-hosted Windows runner.");
                return;
            }
            string unavailable = UnavailableDesktop();
            if (unavailable != null)
            {
                Report("SKIP", "Hover foreground transfer could not run because " + unavailable + ".");
                return;
            }

            Point previousCursor;
            if (!GetCursorPos(out previousCursor)) throw new Win32Exception(Marshal.GetLastWin32Error(), "Cannot save the cursor position.");
            var previousHover = MultiboxWindows.ReadHoverSettings();
            var children = new Process[2];
            try
            {
                var clients = new WoWClientWindow[2];
                var slots = MultiboxWindows.Slots(Screen.PrimaryScreen.WorkingArea, 2, MultiboxLayout.Columns);
                var windows = new MultiboxWindows();
                for (int i = 0; i < clients.Length; ++i)
                {
                    children[i] = Process.Start(new ProcessStartInfo(Assembly.GetExecutingAssembly().Location, "--window")
                        { UseShellExecute = false, CreateNoWindow = true });
                    clients[i] = WaitForWindow(children[i]);
                }
                MultiboxWindows.WriteHoverSettings(previousHover.WithEnabled(true));
                foreach (bool borderless in new[] { false, true })
                {
                    for (int i = 0; i < clients.Length; ++i) windows.Apply(clients[i], slots[i], borderless);
                    Hover(clients, 1, slots[1]);
                    Hover(clients, 0, slots[0]);
                    Hover(clients, 1, slots[1]);
                }
                windows.RestoreAll();
            }
            finally
            {
                try
                {
                    foreach (var child in children)
                        if (child != null) using (child) { if (!child.HasExited) { child.Kill(); child.WaitForExit(); } }
                }
                finally
                {
                    try { MultiboxWindows.WriteHoverSettings(previousHover); }
                    finally { Move(previousCursor); }
                }
            }
            Report("PASS", "Foreground and pointer targets matched in both directions after framed and borderless Multibox placement and remained matched during the stationary dwell.");
        }
    }
}
