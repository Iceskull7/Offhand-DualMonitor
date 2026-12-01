using System;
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

            var primary = new WoWClientWindow(42, 123, new IntPtr(7), "main", "Wow");
            rejected = false;
            try { new MultiboxWindows().Apply(primary, primary, area, true); }
            catch (InvalidOperationException) { rejected = true; }
            Check(rejected, "A secondary layout must reject the primary before a Windows call.");
            Console.WriteLine("PASS: 39 monitor layouts, negative coordinates, pixel remainders, undersized layout and primary exclusion.");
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

        private static void NativeChecks()
        {
            string exe = Assembly.GetExecutingAssembly().Location;
            using (Process first = Process.Start(exe, "--window"))
            {
                try
                {
                    using (Process second = Process.Start(exe, "--window"))
                    {
                        try
                        {
                            var main = WindowFor(first);
                            var follower = WindowFor(second);
                            var mainBounds = Bounds(main.Handle);
                            var original = Bounds(follower.Handle);
                            int frame = Frame(follower.Handle);
                            Check(frame != 0, "Test fixture requires a title bar.");
                            var slots = MultiboxWindows.Slots(Screen.PrimaryScreen.WorkingArea, 2, MultiboxLayout.Columns);
                            var windows = new MultiboxWindows();
                            windows.Apply(main, follower, slots[0], true);
                            Check(Bounds(main.Handle) == mainBounds, "Primary moved.");
                            Check(Frame(follower.Handle) == 0 && Bounds(follower.Handle) == slots[0], "Borderless placement.");
                            var stale = new WoWClientWindow(follower.Pid, follower.StartedUtcTicks - 1,
                                follower.Handle, follower.Title, follower.ProcessName);
                            Check(!windows.HasChanges(stale), "Recycled identity matched.");
                            windows.Restore(stale);
                            Check(Bounds(follower.Handle) == slots[0], "A stale identity restored the window.");
                            windows.Apply(main, follower, slots[1], false);
                            Check(Frame(follower.Handle) == frame && Bounds(follower.Handle) == slots[1], "Framed placement.");
                            windows.RestoreAll();
                            Check(Frame(follower.Handle) == frame && Bounds(follower.Handle) == original,
                                "Original placement or title bar lost after reapplying.");
                            Check(!windows.HasChanges(follower), "Restored state was retained.");
                            bool hover = MultiboxWindows.ReadHover();
                            if (string.Equals(Environment.GetEnvironmentVariable("GITHUB_ACTIONS"), "true",
                                StringComparison.OrdinalIgnoreCase))
                            {
                                try
                                {
                                    MultiboxWindows.SetHover(!hover);
                                    Check(MultiboxWindows.ReadHover() == !hover, "Could not toggle Windows hover activation.");
                                }
                                finally { MultiboxWindows.SetHover(hover); }
                            }
                            else MultiboxWindows.SetHover(hover);
                            Check(MultiboxWindows.ReadHover() == hover, "Original Windows hover preference lost.");
                        }
                        finally { if (!second.HasExited) { second.Kill(); second.WaitForExit(); } }
                    }
                }
                finally { if (!first.HasExited) { first.Kill(); first.WaitForExit(); } }
            }
            Console.WriteLine("PASS: native secondary placement, title bars, primary exclusion, stale identity, restore and hover readback.");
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
            if (Environment.OSVersion.Platform == PlatformID.Win32NT) NativeChecks();
        }
    }
}
