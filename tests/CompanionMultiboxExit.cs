// UI_PREVIEW isolates the real Companion form's settings beside this fixture's private executable.
#if !UI_PREVIEW
#error Compile the persistence fixture with UI_PREVIEW to isolate preferences from the Windows user.
#endif
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;

namespace Offhand.Companion
{
    internal static class CompanionMultiboxExitTest
    {
        private const BindingFlags Members = BindingFlags.Instance | BindingFlags.NonPublic;
        private static string DirectoryPath { get { return AppDomain.CurrentDomain.BaseDirectory; } }

        private static void Check(bool condition, string message)
        {
            if (!condition) throw new Exception(message);
        }

        private static object Call(CompanionForm form, string name, params object[] args)
        {
            var method = typeof(CompanionForm).GetMethod(name, Members);
            try { return method.Invoke(form, args); }
            catch (TargetInvocationException ex) { throw new Exception(name + ": " + ex.InnerException.Message, ex.InnerException); }
        }

        private struct Frame
        {
            internal Rectangle Outer, Client;
            internal int Style, ExtendedStyle;
            internal static Frame Read(IntPtr hwnd)
            {
                NativeMethods.RECT outer, client;
                var origin = new Point();
                Check(NativeMethods.GetWindowRect(hwnd, out outer), "Could not read the outer bounds.");
                Check(NativeMethods.GetClientRect(hwnd, out client) && NativeMethods.ClientToScreen(hwnd, ref origin),
                    "Could not read the client bounds.");
                return new Frame {
                    Outer = Rectangle.FromLTRB(outer.Left, outer.Top, outer.Right, outer.Bottom),
                    Client = new Rectangle(origin.X, origin.Y, client.Width, client.Height),
                    Style = NativeMethods.GetWindowLong(hwnd, NativeMethods.GWL_STYLE),
                    ExtendedStyle = NativeMethods.GetWindowLong(hwnd, -20)
                };
            }
        }

        private static WoWClientWindow TestClient(Process process, string root)
        {
            Check(string.Equals(process.MainModule.FileName, Path.Combine(root, "Wow.exe"), StringComparison.OrdinalIgnoreCase),
                "Refusing to use a process outside the temporary fixture directory.");
            var timeout = Stopwatch.StartNew();
            while (!process.HasExited && timeout.ElapsedMilliseconds < 10000)
            {
                process.Refresh();
                var client = CharacterNames.ReadClient(process);
                if (client != null) return client;
                Thread.Sleep(40);
            }
            throw new Exception("Synthetic WoW window did not appear.");
        }

        // Model the two inward-facing tiles on a side monitor, including on runners
        // where the actual taskbar is on another edge or already auto-hidden.
        private static Rectangle[] SideStack(Rectangle display)
        {
            var column = Rectangle.FromLTRB(display.Left + display.Width / 2, display.Top, display.Right, display.Bottom);
            return MultiboxWindows.Slots(column, 2, MultiboxLayout.Rows);
        }

        private static void RunController(string mode, int firstPid, int otherPid)
        {
            using (var first = Process.GetProcessById(firstPid))
            using (var other = Process.GetProcessById(otherPid))
            {
                var a = TestClient(first, DirectoryPath);
                var b = TestClient(other, DirectoryPath);
                var beforeA = Frame.Read(a.Handle);
                var beforeB = Frame.Read(b.Handle);
                using (var form = new CompanionForm())
                {
                    var windows = (MultiboxWindows)typeof(CompanionForm).GetField("multiboxWindows", Members).GetValue(form);
                    // The Windows shell has no getter for MarkFullscreenWindow. Observe the actual
                    // production callback, including any clear, without replacing the shell operation.
                    int markCalls = 0, clears = 0;
                    bool stacked = mode == "--keep-stack" || mode == "--resume-stack";
                    var presenter = typeof(MultiboxWindows).GetField("markFullscreen", Members);
                    var native = (Action<IntPtr, bool>)presenter.GetValue(windows);
                    presenter.SetValue(windows, (Action<IntPtr, bool>)delegate(IntPtr hwnd, bool enabled) {
                        Check(hwnd == a.Handle || hwnd == b.Handle, "Shell notification for an unrelated HWND.");
                        if (stacked) Check(hwnd == b.Handle, "Only the bottom tile overlaps the taskbar strip.");
                        native(hwnd, enabled);
                        markCalls++;
                        if (!enabled) clears++;
                    });
                    form.Show();
                    var found = (List<WoWClientWindow>)Call(form, "MultiboxClients");
                    Check(found.Exists(a.SameWindow) && found.Exists(b.SameWindow), "Live client discovery missed a fixture window.");
                    var monitor = Screen.PrimaryScreen;
                    var tile = MultiboxWindows.Slots(monitor.WorkingArea, 2, MultiboxLayout.Columns)[1];
                    if (stacked)
                    {
                        var display = monitor.Bounds;
                        var stack = SideStack(display);
                        var work = Rectangle.FromLTRB(display.Left, display.Top, display.Right, display.Bottom - 36);
                        if (mode == "--keep-stack")
                        {
                            Call(form, "SetKeepMultiboxLayoutOnExit", true);
                            windows.Apply(a, stack[0], true, display, work);
                            windows.Apply(b, stack[1], true, display, work);
                            Check(markCalls == 1 && clears == 0, "The lower tile did not acquire its shell mark.");
                            Call(form, "SaveRetainedMultiboxChanges");
                        }
                        else
                        {
                            Check(markCalls == 0 && windows.HasChanges(a) && windows.HasChanges(b)
                                && beforeA.Equals(Frame.Read(a.Handle)) && beforeB.Equals(Frame.Read(b.Handle)),
                                "Reopening changed a retained side tile or failed to import its original.");
                            windows.Apply(a, stack[0], true, display, work);
                            windows.Apply(b, stack[1], true, display, work);
                            Check(markCalls == 0, "Reapplying the imported side stack repeated a shell notification.");
                            windows.Apply(b, stack[1], true);
                            Check(markCalls == 1 && clears == 1 && Frame.Read(b.Handle).Client == stack[1],
                                "Disabling taskbar coverage without moving a tile did not release its mark.");
                            windows.Apply(b, stack[1], true, display, work);
                            Check(markCalls == 2 && clears == 1, "The lower tile did not reacquire its mark.");
                            Call(form, "RestoreMultiboxSession");
                            Check(markCalls == 3 && clears == 2 && !windows.HasChanges(a) && !windows.HasChanges(b),
                                "Restoring the stack did not clear the lower tile's mark and both original records.");
                        }
                    }
                    else if (mode == "--keep")
                    {
                        Call(form, "SetKeepMultiboxLayoutOnExit", true);
                        Check(string.IsNullOrEmpty(windows.Apply(a, monitor.Bounds, true, monitor.Bounds)) && markCalls == 1,
                            "The first synthetic client must own a real fullscreen taskbar mark.");
                        windows.Apply(b, tile, true);
                        Call(form, "SaveRetainedMultiboxChanges");
                    }
                    else if (mode == "--resume")
                    {
                        Check(markCalls == 0 && beforeA.Equals(Frame.Read(a.Handle)) && beforeB.Equals(Frame.Read(b.Handle)),
                            "Reopening or refreshing touched a live window or its shell state.");
                        var exported = windows.ExportOriginals();
                        string key = MultiboxWindows.OriginalKey(a);
                        Check(windows.HasChanges(a) && !windows.HasChanges(b) && exported.Count == 1 && exported.ContainsKey(key),
                            "Only the surviving original HWND may be attached to the new Companion.");
                        foreach (var stale in new[] {
                            new WoWClientWindow(a.Pid, a.StartedUtcTicks + 1, a.Handle, a.Title, a.ProcessName),
                            new WoWClientWindow(b.Pid, a.StartedUtcTicks, a.Handle, a.Title, a.ProcessName),
                            new WoWClientWindow(a.Pid, a.StartedUtcTicks, b.Handle, a.Title, a.ProcessName)
                        })
                            Check(!windows.ImportOriginal(stale, key, exported[key]), "A reused process or HWND inherited a saved original.");
                        // Keep the fullscreen mark across an identical reapply and all later saves.
                        windows.Apply(a, monitor.Bounds, true, monitor.Bounds);
                        Check(markCalls == 0, "An imported fullscreen mark was sent a second time.");
                        windows.Apply(a, tile, false);
                        Check(clears == 1 && markCalls == 1 && Frame.Read(a.Handle).Outer == tile,
                            "Switching to a framed tile must clear the fullscreen mark retained from the previous process.");
                        windows.Apply(a, monitor.Bounds, true, monitor.Bounds);
                        Check(markCalls == 2, "Returning to fullscreen must reacquire its mark.");
                        Call(form, "SaveRetainedMultiboxChanges");
                        Call(form, "RestoreMultiboxSession");
                        Check(clears == 2 && markCalls == 3 && !windows.HasChanges(a)
                            && beforeB.Equals(Frame.Read(b.Handle)), "Explicit Restore must release the mark and leave the replacement alone.");
                    }
                    else
                    {
                        Call(form, "SetKeepMultiboxLayoutOnExit", false);
                        windows.Apply(a, tile, true);
                        Check(!beforeA.Equals(Frame.Read(a.Handle)), "Default-exit control case must actually arrange the window.");
                    }
                    bool closed = false;
                    form.FormClosed += (s, e) => { closed = true; };
                    Call(form, "ExitApplication");
                    Check(closed, "The controller failed to close through the normal tray Exit command.");
                    if (mode == "--keep" || mode == "--keep-stack")
                        Check(markCalls == 1 && clears == 0, "Keeping the layout at exit must retain its shell mark.");
                }
            }
        }

        private static Process Start(string path, string arguments)
        {
            return Process.Start(new ProcessStartInfo(path, arguments) { UseShellExecute = false, CreateNoWindow = true });
        }

        private static void Worker(string root, string mode, Process first, Process other)
        {
            var launch = new ProcessStartInfo(Path.Combine(root, "Controller.exe"), mode + " " + first.Id + " " + other.Id)
                { UseShellExecute = false, CreateNoWindow = true, RedirectStandardError = true };
            using (var process = Process.Start(launch))
            {
                var errors = process.StandardError.ReadToEndAsync();
                if (!process.WaitForExit(60000)) { process.Kill(); process.WaitForExit(); throw new Exception(mode + " timed out."); }
                Check(process.ExitCode == 0, mode + " controller failed with exit " + process.ExitCode + ": " + errors.Result);
            }
        }

        private static void Run()
        {
            string root = Path.Combine(Path.GetTempPath(), "Offhand-persistence-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            var children = new List<Process>();
            try
            {
                var wow = Path.Combine(root, "Wow.exe");
                File.Copy(Assembly.GetExecutingAssembly().Location, Path.Combine(root, "Controller.exe"));
                File.Copy(Assembly.GetExecutingAssembly().Location, wow);
                PreferenceFile.Write(Path.Combine(root, "DashboardPreviewConfig.ini"), new Dictionary<string, string> {
                    { "CompanionTutorialSeen", "True" }, { CompanionForm.LastSeenVersionKey, "99.0.0" }, { "AutoSpan", "False" }
                });
                for (int i = 0; i < 2; i++) children.Add(Start(wow, "--window"));
                var a = TestClient(children[0], root);
                var b = TestClient(children[1], root);
                Frame original = Frame.Read(a.Handle);
                Frame originalB = Frame.Read(b.Handle);
                Worker(root, "--keep-stack", children[0], children[1]);
                var tiles = SideStack(Screen.PrimaryScreen.Bounds);
                var upper = Frame.Read(a.Handle);
                var lower = Frame.Read(b.Handle);
                const int Topmost = 0x0008;
                Check(upper.Client == tiles[0] && upper.Outer == tiles[0] && lower.Client == tiles[1] && lower.Outer == tiles[1]
                    && ((upper.ExtendedStyle ^ original.ExtendedStyle) & Topmost) == 0
                    && ((lower.ExtendedStyle ^ originalB.ExtendedStyle) & Topmost) == 0,
                    "The retained side stack lost its exact tile bounds or changed the always-on-top style.");
                Worker(root, "--resume-stack", children[0], children[1]);
                Check(original.Equals(Frame.Read(a.Handle)) && originalB.Equals(Frame.Read(b.Handle)),
                    "Restoring the retained side stack did not return both windows to their original frames and positions.");
                Console.WriteLine("PASS: bottom tile taskbar mark, retained stack, unchanged topmost styles and exact restore.");
                Worker(root, "--keep", children[0], children[1]);
                Check(Frame.Read(a.Handle).Client == Screen.PrimaryScreen.Bounds && !original.Equals(Frame.Read(a.Handle))
                    && Frame.Read(b.Handle).Client == MultiboxWindows.Slots(Screen.PrimaryScreen.WorkingArea, 2, MultiboxLayout.Columns)[1],
                    "Exiting the Companion did not keep both arranged windows.");
                children[1].Kill();
                children[1].WaitForExit();
                children.Add(Start(wow, "--window"));
                var replacement = TestClient(children[2], root);
                var untouched = Frame.Read(replacement.Handle);
                Worker(root, "--resume", children[0], children[2]);
                Check(original.Equals(Frame.Read(a.Handle)) && untouched.Equals(Frame.Read(replacement.Handle)),
                    "A fresh Companion did not restore the true original geometry and styles or changed a replacement.");
                foreach (var key in PreferenceFile.Read(Path.Combine(root, "DashboardPreviewConfig.ini")).Keys)
                    Check(!key.StartsWith(MultiboxWindows.OriginalPrefix, StringComparison.Ordinal), "An obsolete restore record survived.");
                Worker(root, "--default", children[0], children[2]);
                Check(original.Equals(Frame.Read(a.Handle)), "Leaving Keep disabled must restore windows at full exit.");
            }
            finally
            {
                foreach (var child in children)
                    using (child) if (!child.HasExited) { child.Kill(); child.WaitForExit(); }
                Directory.Delete(root, true);
            }
            Console.WriteLine("PASS: real Companion exit/reopen, retained placements, live identity matches, mark cleanup and exact restoration.");
        }

        [STAThread]
        public static int Main(string[] args)
        {
            try
            {
                if (args.Length == 1 && args[0] == "--window")
                {
                    using (var testWindow = new Form { Text = "Synthetic WoW", Size = new Size(420, 290) }) Application.Run(testWindow);
                }
                else if (args.Length == 3 && (args[0] == "--keep" || args[0] == "--resume" || args[0] == "--default"
                    || args[0] == "--keep-stack" || args[0] == "--resume-stack"))
                    RunController(args[0], int.Parse(args[1]), int.Parse(args[2]));
                else if (Environment.OSVersion.Platform == PlatformID.Win32NT) Run();
                else Console.WriteLine("SKIP: the exit/reopen fixture requires native Windows HWNDs.");
                return 0;
            }
            catch (Exception ex) { Console.Error.WriteLine(ex); return 1; }
        }
    }
}
