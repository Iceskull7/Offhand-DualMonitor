using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;

namespace Offhand.Companion
{
    internal static class CompanionMultiboxTest
    {
        private static void Check(bool value, string message)
        {
            if (!value) throw new Exception(message);
        }

        private static void LayoutChecks()
        {
            var area = new Rectangle(-1921, -711, 1921, 1079);
            foreach (MultiboxLayout layout in Enum.GetValues(typeof(MultiboxLayout)))
            for (int count = 0; count <= 12; count++)
            {
                Rectangle[] slots = MultiboxWindows.Slots(area, count, layout);
                Check(slots.Length == count, "Incorrect number of slots.");
                long covered = 0;
                for (int i = 0; i < slots.Length; i++)
                {
                    Check(slots[i].Width > 0 && slots[i].Height > 0 && area.Contains(slots[i]), "Slot outside the work area.");
                    if (layout == MultiboxLayout.Rows) Check(slots[i].Width == area.Width, "Row width.");
                    if (layout == MultiboxLayout.Columns) Check(slots[i].Height == area.Height, "Column height.");
                    for (int j = 0; j < i; j++) Check(!slots[i].IntersectsWith(slots[j]), "Overlapping slots.");
                    covered += slots[i].Width * slots[i].Height;
                }
                Check(count == 0 || covered == area.Width * area.Height, "Pixel gaps in the layout.");
            }
            bool rejected = false;
            try { MultiboxWindows.Slots(new Rectangle(0, 0, 1, 1), 2, MultiboxLayout.Columns); }
            catch (InvalidOperationException) { rejected = true; }
            Check(rejected, "Zero-width slot accepted.");

            rejected = false;
            try { new MultiboxWindows().Apply(null, area, true); }
            catch (ArgumentNullException) { rejected = true; }
            Check(rejected, "Placement requires a target before a Windows call.");
            Console.WriteLine("PASS: 39 monitor layouts, negative coordinates, pixel remainders, undersized layout and missing target.");
        }

        private static WoWClientWindow WindowFor(Process process)
        {
            for (int i = 0; i < 100; i++)
            {
                process.Refresh();
                if (process.MainWindowHandle != IntPtr.Zero)
                    return new WoWClientWindow(process.Id, process.StartTime.ToUniversalTime().Ticks,
                        process.MainWindowHandle, process.MainWindowTitle, process.ProcessName);
                Thread.Sleep(100);
            }
            throw new Exception("Synthetic client window did not appear.");
        }

        private static Rectangle Bounds(IntPtr window)
        {
            NativeMethods.RECT rect;
            Check(NativeMethods.GetWindowRect(window, out rect), "Could not read synthetic bounds.");
            return Rectangle.FromLTRB(rect.Left, rect.Top, rect.Right, rect.Bottom);
        }

        private static int Frame(IntPtr window)
        {
            return NativeMethods.GetWindowLong(window, NativeMethods.GWL_STYLE)
                & (NativeMethods.WS_CAPTION | NativeMethods.WS_THICKFRAME);
        }

        private static void FocusChecks()
        {
            var a = new WoWClientWindow(42, 100, new IntPtr(7), "WoW A", "Wow");
            var b = new WoWClientWindow(43, 101, new IntPtr(8), "WoW B", "Wow");
            var clients = new[] { a, b };
            var matched = MultiboxWindows.MatchHoverFocus(clients, a.Handle, 42, a.Handle, 42);
            Check(matched.SameTopLevelWindow && matched.UnderPointer == a && matched.Foreground == a, "Matching hover focus.");
            var different = MultiboxWindows.MatchHoverFocus(clients, a.Handle, 42, b.Handle, 43);
            Check(!different.SameTopLevelWindow && different.UnderPointer == a && different.Foreground == b, "Different hover focus.");
            var stale = MultiboxWindows.MatchHoverFocus(clients, a.Handle, 43, new IntPtr(9), 43);
            Check(stale.UnderPointer == null && stale.Foreground == null, "Reused handle or unrelated HWND classified by PID alone.");
            var outside = MultiboxWindows.MatchHoverFocus(clients, new IntPtr(10), 0, new IntPtr(10), 0);
            Check(outside.SameTopLevelWindow && outside.UnderPointer == null && outside.Foreground == null, "Outside-window identity.");
            var missing = MultiboxWindows.MatchHoverFocus(clients, IntPtr.Zero, 0, IntPtr.Zero, 0);
            Check(!missing.SameTopLevelWindow && missing.UnderPointer == null && missing.Foreground == null, "Missing windows.");
            Console.WriteLine("PASS: focus snapshot distinguishes target, foreground, stale identities and unrelated windows.");
        }

        private static void HoverChecks()
        {
            var original = new HoverSettings(false, 1250, false);
            var active = original.WithEnabled(true);
            Check(active.Equals(new HoverSettings(true, 30, false)), "Enabling hover should reset the delay to 30 ms.");
            Check(active.WithDelay(210).WithEnabled(false).Equals(new HoverSettings(false, 210, false)), "Disabling must preserve delay.");
            Check(original.WithDelay(-5).DelayMs == 0 && original.WithDelay(701).DelayMs == 500, "Slider range.");
            Check(original.WithBringToFront(true).Equals(new HoverSettings(false, 1250, true)), "Stacking changed another setting.");
            HoverSettings parsed;
            foreach (var sample in new[] { original, active.WithBringToFront(true), new HoverSettings(false, uint.MaxValue, true) })
                Check(HoverSettings.TryParse(sample.ToString(), out parsed) && sample.Equals(parsed), "Lost original Windows settings.");
            foreach (string value in new[] { null, "", "1|30", "1|99999999999|0", "0|-1|1", "T|30|0", "0|0|false" })
                Check(!HoverSettings.TryParse(value, out parsed) && parsed == null, "Accepted damaged snapshot.");

            // Fail after each of three simulated native writes. The full original
            // desktop setting must survive a failed readback of any changed field.
            var wanted = active.WithBringToFront(true);
            for (int failAt = 1; failAt <= 3; failAt++)
            {
                bool tracking = original.Enabled, front = original.BringToFront, failed = false;
                uint delay = original.DelayMs;
                int calls = 0;
                Action afterWrite = delegate { if (++calls == failAt) throw new InvalidOperationException("readback"); };
                try
                {
                    MultiboxWindows.ApplyHoverSettings(original, wanted,
                        delegate(bool value) { tracking = value; afterWrite(); },
                        delegate(uint value) { delay = value; afterWrite(); },
                        delegate(bool value) { front = value; afterWrite(); });
                }
                catch (InvalidOperationException) { failed = true; }
                Check(failed && original.Equals(new HoverSettings(tracking, delay, front)), "Partial hover update did not roll back.");
            }
            int writes = 0;
            MultiboxWindows.ApplyHoverSettings(original, original, delegate { writes++; }, delegate { writes++; }, delegate { writes++; });
            Check(writes == 0, "Hover settings rewritten without changes.");
            Console.WriteLine("PASS: hover defaults, slider range, preserved stacking, exact snapshots and all three rollback stages.");
        }

        private static void CheckNativeHover()
        {
            var original = MultiboxWindows.ReadHoverSettings();
            if (string.Equals(Environment.GetEnvironmentVariable("GITHUB_ACTIONS"), "true", StringComparison.OrdinalIgnoreCase))
            {
                try
                {
                    var current = original.WithEnabled(false);
                    MultiboxWindows.WriteHoverSettings(current);
                    Check(current.Equals(MultiboxWindows.ReadHoverSettings()), "Disabling hover must preserve delay and stacking.");
                    current = current.WithEnabled(true);
                    MultiboxWindows.WriteHoverSettings(current);
                    Check(current.Equals(MultiboxWindows.ReadHoverSettings()), "Hover enable and default delay.");
                    current = current.WithBringToFront(!current.BringToFront);
                    MultiboxWindows.WriteHoverSettings(current);
                    Check(current.Equals(MultiboxWindows.ReadHoverSettings()), "Could not toggle hover stacking.");
                    foreach (int delay in new[] { 0, 175, MultiboxWindows.MaxHoverDelayMs })
                    {
                        current = current.WithDelay(delay);
                        MultiboxWindows.WriteHoverSettings(current);
                        Check(current.Equals(MultiboxWindows.ReadHoverSettings()), "Windows delay readback.");
                    }
                }
                finally { MultiboxWindows.WriteHoverSettings(original); }
            }
            Check(original.Equals(MultiboxWindows.ReadHoverSettings()), "Original Windows hover settings lost.");
        }

        private static T FormField<T>(CompanionForm form, string name)
        {
            return (T)typeof(CompanionForm).GetField(name, BindingFlags.NonPublic | BindingFlags.Instance).GetValue(form);
        }

        private static void CheckEligibility(WoWClientWindow[] clients)
        {
            using (var form = new CompanionForm())
            {
                var known = FormField<List<WoWClientWindow>>(form, "knownClients");
                known.Clear();
                known.AddRange(clients);
                var selection = FormField<WoWClientSelection>(form, "clientSelection");
                selection.Select(null);
                foreach (var client in clients)
                    Check(form.CanArrangeMultiboxClient(client), "All discovered clients are eligible without an Offhand selection.");
                selection.Select(clients[0]);
                Check(form.CanArrangeMultiboxClient(clients[0]), "An unspanned Offhand selection was excluded.");
                var spanned = FormField<HashSet<int>>(form, "spannedPids");
                spanned.Add(clients[0].Pid);
                Check(!form.CanArrangeMultiboxClient(clients[0]) && form.CanArrangeMultiboxClient(clients[1]),
                    "Protect just the client currently spanned by Offhand.");
                spanned.Clear();
                var busy = typeof(CompanionForm).GetField("spanInProgress", BindingFlags.NonPublic | BindingFlags.Instance);
                busy.SetValue(form, true);
                Check(!form.CanArrangeMultiboxClient(clients[0]) && form.CanArrangeMultiboxClient(clients[1]),
                    "An in-progress span or trial must protect its client.");
                busy.SetValue(form, false);
                Check(!form.CanArrangeMultiboxClient(new WoWClientWindow(clients[0].Pid, clients[0].StartedUtcTicks - 1,
                    clients[0].Handle, "", "")), "A stale snapshot cannot be arranged.");
            }
        }

        private static void NativeChecks()
        {
            string exe = Assembly.GetExecutingAssembly().Location;
            var children = new List<Process>();
            try
            {
                var clients = new WoWClientWindow[3];
                var original = new Rectangle[3];
                var frames = new int[3];
                for (int i = 0; i < clients.Length; ++i)
                {
                    var child = Process.Start(exe, "--window");
                    children.Add(child);
                    clients[i] = WindowFor(child);
                    original[i] = Bounds(clients[i].Handle);
                    frames[i] = Frame(clients[i].Handle);
                    Check(frames[i] != 0, "Test fixture requires a title bar.");
                }
                CheckEligibility(clients);
                var slots = MultiboxWindows.Slots(Screen.PrimaryScreen.WorkingArea, 3, MultiboxLayout.Grid);
                var windows = new MultiboxWindows();
                windows.Apply(clients[1], slots[1], true);
                Check(Bounds(clients[0].Handle) == original[0] && Bounds(clients[2].Handle) == original[2],
                    "An unassigned window was moved.");
                windows.Apply(clients[0], slots[0], true);
                windows.Apply(clients[2], slots[2], true);
                for (int i = 0; i < clients.Length; ++i)
                    Check(Frame(clients[i].Handle) == 0 && Bounds(clients[i].Handle) == slots[i],
                        "Three-window borderless placement failed.");
                var first = clients[0];
                var stale = new WoWClientWindow(first.Pid, first.StartedUtcTicks - 1, first.Handle, first.Title, first.ProcessName);
                Check(!windows.HasChanges(stale), "Recycled identity matched.");
                windows.Restore(stale);
                Check(Bounds(first.Handle) == slots[0], "A stale identity restored the window.");
                windows.Apply(first, slots[1], false);
                Check(Frame(first.Handle) == frames[0] && Bounds(first.Handle) == slots[1], "Framed placement.");
                windows.RestoreAll();
                for (int i = 0; i < clients.Length; ++i)
                    Check(Frame(clients[i].Handle) == frames[i] && Bounds(clients[i].Handle) == original[i]
                        && !windows.HasChanges(clients[i]), "Restoration failed after reapplying a layout.");
                CheckNativeHover();
            }
            finally
            {
                foreach (var child in children)
                {
                    using (child)
                        if (!child.HasExited) { child.Kill(); child.WaitForExit(); }
                }
            }
            Console.WriteLine("PASS: three tiled clients, Offhand ownership guards, title bars, stale identity, restore and hover readback.");
        }

        private static void MapChecks()
        {
            // Enumeration order differs from both horizontal and vertical screen order.
            var screens = new[] {
                new MonitorSelection.Display { Bounds = new Rectangle(0, 0, 1600, 900), Primary = true },
                new MonitorSelection.Display { Bounds = new Rectangle(-900, 0, 900, 1600) },
                new MonitorSelection.Display { Bounds = new Rectangle(0, -900, 1600, 900) }
            };
            var slots = new[] {
                new MultiboxMonitorMap.Slot { Number = 1, MonitorIndex = 0, Bounds = screens[0].Bounds },
                new MultiboxMonitorMap.Slot { Number = 2, MonitorIndex = 0, Bounds = new Rectangle(800, 450, 480, 270), Label = "Mage" },
                new MultiboxMonitorMap.Slot { Number = 3, MonitorIndex = 1, Bounds = new Rectangle(-900, 0, 900, 800) },
                new MultiboxMonitorMap.Slot { Number = 4, MonitorIndex = 2, Bounds = new Rectangle(0, -900, 1600, 900) }
            };
            var scene = MultiboxMonitorMap.Project(screens, slots, -1, new Size(800, 580), 15);
            Check(scene.Count == 7, "Map lost a screen or slot.");
            var primary = scene.Find(i => i.Slot == null && i.MonitorIndex == 0);
            var left = scene.Find(i => i.Slot == null && i.MonitorIndex == 1);
            var above = scene.Find(i => i.Slot == null && i.MonitorIndex == 2);
            Check(left.Area.Right <= primary.Area.Left && above.Area.Bottom <= primary.Area.Top,
                "Negative desktop origin or stacked screens projected incorrectly.");
            var overlay = scene.Find(i => i.Slot == slots[1]);
            Check(overlay.Title == "Mage" && primary.Area.Contains(overlay.Area) && overlay.Area.Top >= primary.Header.Bottom &&
                Math.Abs(overlay.Area.Width - overlay.Area.Height * (16.0 / 9)) < 2,
                "Overlay escaped the display or lost its aspect ratio.");
            var hit = MultiboxMonitorMap.Hit(scene, new Point(overlay.Area.Left + 2, overlay.Area.Top + 2));
            Check(hit >= 0 && scene[hit] == overlay, "Overlay click selected its background.");
            Check(scene[MultiboxMonitorMap.Hit(scene, new Point(primary.Header.Left + 4, primary.Header.Top + 4))] == primary,
                "Fully assigned monitor has no assignment target.");
            Check(MultiboxMonitorMap.Hit(scene, Point.Empty) == -1, "Empty desktop area is interactive.");
            Console.WriteLine("PASS: physical monitor geometry, slot aspect, overlap selection and monitor assignment targets.");
        }

        [STAThread]
        public static void Main(string[] args)
        {
            if (args.Length == 1 && args[0] == "--window")
            {
                using (var form = new Form { Text = "Offhand multibox test", Size = new Size(420, 290) })
                    Application.Run(form);
                return;
            }
            LayoutChecks();
            MapChecks();
            HoverChecks();
            FocusChecks();
            if (Environment.OSVersion.Platform == PlatformID.Win32NT) NativeChecks();
        }
    }
}
