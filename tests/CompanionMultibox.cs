using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Reflection;
using System.Runtime.InteropServices;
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

        private static void PresetChecks()
        {
            var main = new Rectangle(0, 0, 2560, 1440);
            var screens = new[] {
                new Rectangle(2560, 0, 2560, 1440),
                new Rectangle(312, -1080, 1920, 1080),
                main,
                new Rectangle(-2560, 0, 2560, 1440)
            };
            var wings = MultiboxGeometry.Preset(screens, 2, 5, PlannerPreset.CenterSides, PlannerFit.Wide);
            Check(wings[0] == main && wings[1] == new Rectangle(-1280, 0, 1280, 720) &&
                wings[2] == new Rectangle(-1280, 720, 1280, 720) &&
                wings[3] == new Rectangle(2560, 0, 1280, 720) &&
                wings[4] == new Rectangle(2560, 720, 1280, 720), "Side stacks must meet the center client's edges.");

            var strip = MultiboxGeometry.Preset(screens, 2, 5, PlannerPreset.MainStrip, PlannerFit.Classic);
            for (int i = 1; i < strip.Length; i++)
                Check(strip[i] == new Rectangle((i - 1) * 640, 960, 640, 480) && strip[0].Bottom == strip[i].Top,
                    "The 4:3 bottom row must meet the main window and its neighbors.");
            // Deliberate one-pixel remainders, mixed heights and a taskbar on the left monitor.
            screens[0] = new Rectangle(2560, -117, 1081, 1919);
            screens[2] = new Rectangle(0, 0, 2559, 1393);
            screens[3] = new Rectangle(-2491, 0, 2491, 1391);
            foreach (PlannerPreset preset in Enum.GetValues(typeof(PlannerPreset)))
            foreach (PlannerFit fit in Enum.GetValues(typeof(PlannerFit)))
            for (int count = 1; count <= 10; count++)
            {
                var tiles = MultiboxGeometry.Preset(screens, 2, count, preset, fit);
                Check(tiles.Length == count && screens[2].Contains(tiles[0]), "Wrong primary or client count.");
                long covered = 0;
                for (int i = 0; i < count; ++i)
                {
                    var tile = tiles[i];
                    Check(tile.Width > 0 && tile.Height > 0 && Array.Exists(screens, display => display.Contains(tile))
                        && !screens[1].IntersectsWith(tile), "A preset used the overhead monitor or left desktop bounds.");
                    for (int j = 0; j < i; ++j) Check(!tiles[j].IntersectsWith(tile), "Preset windows overlap.");
                    if (fit != PlannerFit.Fill)
                        Check(Math.Abs(tile.Height - tile.Width / (fit == PlannerFit.Wide ? 16.0 / 9 : 4.0 / 3)) <= 0.51,
                            "Aspect fit lost precision.");
                    covered += (long)tile.Width * tile.Height;
                }
                if (preset == PlannerPreset.CenterSides) {
                    var reserved = new[] { screens[0], Rectangle.Empty, Rectangle.Empty, screens[3] };
                    var sides = MultiboxGeometry.Preset(reserved, 0, count - 1, preset, fit, screens[2]);
                    for (int i = 0; i < sides.Length; i++)
                        Check(sides[i] == tiles[i + 1], "A center + upper span moved a side tile for " + count + " clients, " + fit);
                }
                long expected = screens[2].Width * screens[2].Height;
                if (preset == PlannerPreset.CenterSides && count >= 2) expected += screens[3].Width * screens[3].Height;
                if (preset == PlannerPreset.CenterSides && count >= 3) expected += screens[0].Width * screens[0].Height;
                Check(fit != PlannerFit.Fill || expected == covered, "Fill left a gap in an odd-sized monitor.");
            }
            screens[3] = Rectangle.Empty;
            var singleSide = MultiboxGeometry.Preset(screens, 2, 5, PlannerPreset.CenterSides, PlannerFit.Fill);
            for (int i = 1; i < singleSide.Length; ++i) Check(screens[0].Contains(singleSide[i]), "Used a reserved display.");
            screens[0] = Rectangle.Empty;
            var single = MultiboxGeometry.Preset(screens, 2, 5, PlannerPreset.CenterSides, PlannerFit.Fill);
            Check(Array.TrueForAll(single, tile => screens[2].Contains(tile)), "One screen should fall back to a bottom row.");
            Console.WriteLine("PASS: 60 centered and bottom-strip presets, locked ratios, odd dimensions, one-sided and reserved displays.");
        }

        private static void SnapChecks()
        {
            var area = new Rectangle(-2560, -200, 2560, 1440);
            var neighbor = new Rectangle(-1280, -200, 1280, 720);
            var others = new[] { neighbor };
            var moved = MultiboxGeometry.Move(new Rectangle(-1924, -197, 640, 360), area, others, 5, PlannerFit.Wide);
            Check(moved.Right == neighbor.Left && moved.Top == area.Top && moved.Size == new Size(640, 360),
                "A nearby move should join the adjacent slot and snap to the monitor.");
            var loose = new Rectangle(-1926, -194, 640, 360);
            Check(MultiboxGeometry.Move(loose, area, others, 5, PlannerFit.Wide) == loose, "Distant movement snapped.");
            var odd = MultiboxGeometry.Fit(new Rectangle(-2120, -180, 1919, 1273), PlannerFit.Wide);
            Check(MultiboxGeometry.Move(odd, area, others, 0, PlannerFit.Wide) == odd,
                "Repeated aspect fitting shrank an odd-width tile by a pixel.");
            var oversized = MultiboxGeometry.Move(new Rectangle(0, 0, 3840, 2160), area, others, 5, PlannerFit.Wide);
            Check(oversized == area, "Moving to a smaller display left the usable area.");
            foreach (bool left in new[] { true, false })
            foreach (bool top in new[] { true, false })
            foreach (PlannerFit fit in Enum.GetValues(typeof(PlannerFit)))
            {
                int height = fit == PlannerFit.Classic ? 480 : 360;
                int x = left ? -640 : -1920;
                int y = top ? 520 + height : 520 - height;
                var proposal = new Rectangle(left ? x - 636 : x, top ? y - height + 2 : y, 636, height - 2);
                var tile = MultiboxGeometry.Resize(proposal, area, others, 5, fit, left, top);
                Check((left ? tile.Right : tile.Left) == x && (top ? tile.Bottom : tile.Top) == y &&
                    (left ? tile.Left : tile.Right) == neighbor.Left && (top ? tile.Top : tile.Bottom) == neighbor.Bottom,
                    "Resizing must fix the opposite corner and snap both dragged edges.");
            }
            Console.WriteLine("PASS: move tolerance, smaller destinations and all four resize handles with each aspect mode.");
        }

        private static void LaunchOrderChecks()
        {
            var first = new WoWClientWindow(71, 100, new IntPtr(10), "First", "Wow");
            var second = new WoWClientWindow(32, 200, new IntPtr(20), "Second", "Wow");
            var third = new WoWClientWindow(47, 200, new IntPtr(30), "Third", "Wow");
            var spare = new WoWClientWindow(19, 300, new IntPtr(40), "Spare", "Wow");
            var matcher = new MultiboxLaunchOrder(3);
            var late = new[] { third, second };
            var slots = matcher.Match(late);
            Check(slots.Length == 3 && slots[0] == second && slots[1] == third && slots[2] == null && late[0] == third,
                "Equal launch times must use PID order without sorting the caller's discovery list.");
            slots = matcher.Match(new[] { third, spare, first, second });
            Check(slots[0] == first && slots[1] == second && slots[2] == third,
                "A late first window must restore launch order and leave the extra window unassigned.");
            slots[1] = spare;
            slots = matcher.Match(new[] { spare, third, first });
            Check(slots[0] == first && slots[1] == null && slots[2] == third,
                "Closing a middle client must leave a hole, even with a running spare.");
            matcher.Resize(5);
            slots = matcher.Match(new[] { third, first, spare });
            Check(slots.Length == 5 && slots[1] == null && slots[2] == third,
                "Changing the number of slots promoted a spare or compacted the team.");
            matcher.Resize(3);
            var recreated = new WoWClientWindow(second.Pid, second.StartedUtcTicks, new IntPtr(201), "New title", "Wow");
            slots = matcher.Match(new[] { recreated, third, first, spare });
            Check(slots[1] == recreated && slots[2] == third, "A recreated window should return to its process's slot.");
            slots = matcher.Match(new[] { third, recreated });
            Check(slots[0] == null && slots[1] == recreated && slots[2] == third, "Losing the first window shifted the team.");
            var replacement = new WoWClientWindow(second.Pid, 400, second.Handle, "Second", "Wow");
            slots = matcher.Match(new[] { spare, third, replacement });
            Check(slots[0] == replacement && slots[1] == null && slots[2] == third,
                "A PID reused by a new process must fill the first hole, without taking its previous owner's place.");
            var next = new WoWClientWindow(82, 500, new IntPtr(50), "Next", "Wow");
            slots = matcher.Match(new[] { spare, next, third, replacement });
            Check(slots[0] == replacement && slots[1] == next && slots[2] == third,
                "The next launch must fill the remaining gap and keep other clients in place.");
            Check(Array.TrueForAll(matcher.Match(new WoWClientWindow[0]), slot => slot == null),
                "An empty discovery retained a live window.");
            slots = matcher.Match(new[] { spare, third, third, second });
            Check(slots[0] == second && slots[1] == third && slots[2] == spare,
                "An empty session must forget the prior order and never count the same process twice.");
            var changedPlan = new MultiboxLaunchOrder(2).Match(new[] { spare, first, third });
            Check(changedPlan.Length == 2 && changedPlan[0] == first && changedPlan[1] == third,
                "Replacing the matcher must start an independent plan.");
            matcher.Match(new[] { third });
            matcher.Match(new[] { next, third });
            slots = matcher.Match(new[] { next, replacement, third });
            Check(slots[0] == replacement && slots[1] == third && slots[2] == next,
                "Two replacements discovered in reverse order must fill both holes around the surviving window.");
            Console.WriteLine("PASS: launcher order, delayed discovery, gaps, new HWND, PID reuse, spare windows and session reset.");
        }

        private static void SquadRecordChecks()
        {
            var display = new MonitorSelection.Display { DeviceName = "DISPLAY3", StableId = "squad-monitor" };
            var screen = MultiboxSquad.Screen.Of(display);
            var first = new MultiboxSquad.Member { Character = "Über = healer", Order = 1, Monitor = screen };
            var second = new MultiboxSquad.Member { Character = "Étoile", Order = 0, Monitor = screen };
            var original = new Rectangle(-1920, -1140, 1920, 1080);
            first.Place(new Rectangle(-1920, -1140, 921, 1080), original);
            second.Place(new Rectangle(-999, -1140, 999, 1080), original);
            var squad = new MultiboxSquad { Version = 1, Name = "Duo = 2", Members = new[] { first, second },
                Main = screen, Layout = MultiboxLayout.Columns, Borderless = true, Fit = PlannerFit.Fill, Custom = true };
            string record = squad.Encode();
            var copy = MultiboxSquad.Read(record);
            Check(copy != null && copy.Name == squad.Name && copy.Members[0].Character == first.Character &&
                copy.Members[1].Order == 0 && copy.Members[0].Monitor.Identity == display.StableId && copy.Borderless &&
                copy.Layout == MultiboxLayout.Columns && copy.Custom && !copy.Preset.HasValue,
                "Squad names, display identity or layout did not survive the round trip.");
            var moved = new Rectangle(37, 150, 2559, 1393);
            Rectangle a = copy.Members[0].Restore(moved).Value, b = copy.Members[1].Restore(moved).Value;
            Check(a.Right == b.Left && Rectangle.Union(a, b) == moved && a.Top == b.Top && a.Bottom == b.Bottom,
                "Changing resolution split a shared edge or lost the monitor offset.");
            squad.Preset = PlannerPreset.CenterSides;
            squad.Custom = false;
            Check(MultiboxSquad.Read(squad.Encode()).Preset == PlannerPreset.CenterSides, "Named preset lost on read.");
            foreach (string invalid in new[] { "", "{", "null", "[]", "{}", "{\"Version\":9999999999999999999}",
                record.Replace("\"Version\":1", "\"Version\":2"), record.Replace("\"Order\":1", "\"Order\":0"),
                record.Replace("\"Left\":0", "\"Left\":-1") })
                Check(MultiboxSquad.Read(invalid) == null, "Accepted an invalid squad record: " + invalid);
            string[] defaults = { "Paladin", "Priest", "Mage", "Warlock", "Hunter" };
            int[] colors = { 0xF48CBA, 0xFFFFFF, 0x3FC7EB, 0x8788EE, 0xAAD372 };
            for (int i = 0; i < defaults.Length; i++) {
                Color color = SquadClasses.ColorFor(SquadClasses.Default(i));
                Check(SquadClasses.Default(i) == defaults[i] && color.A == 255 && (color.ToArgb() & 0xFFFFFF) == colors[i],
                    "Wrong launch default or WoW class color at position " + (i + 1));
            }
            // Older squad records have no explicit Offhand owner. A position swap
            // (first.Order == 1) must not change who spans on reload.
            string legacy = record.Replace("\"OffhandIndex\":0,", "");
            Check(legacy != record && MultiboxSquad.Read(legacy).OffhandIndex == 0,
                "A legacy squad must keep its first launch as the Offhand client.");
            squad.Version = 2;
            squad.OffhandIndex = 1;
            first.Character = second.Character = null;
            foreach (string name in SquadClasses.Names) {
                first.ClassName = second.ClassName = name;
                record = squad.Encode();
                copy = MultiboxSquad.Read(record);
                Check(copy != null && copy.OffhandIndex == 1 && copy.Members[0].ClassName == name && copy.Members[1].ClassName == name &&
                    copy.Members[0].Order == 1 && copy.Members[0].Restore(moved) == a,
                    "Repeated class failed to retain both launch positions and geometry for " + name);
            }
            foreach (string invalid in new[] {
                record.Replace("\"OffhandIndex\":1", "\"OffhandIndex\":-1"),
                record.Replace("\"OffhandIndex\":1", "\"OffhandIndex\":2"),
                record.Replace(first.ClassName, "Unknown"), record.Replace("\"Version\":2", "\"Version\":3"),
                record.Replace("\"Order\":1", "\"Order\":\"invalid\""), record.Replace("\"Left\":0", "\"Left\":4294967296")
            })
                Check(MultiboxSquad.Read(invalid) == null && MultiboxSquad.Read(record) != null,
                    "A malformed class squad was accepted or prevented reading the next squad.");
            Console.WriteLine("PASS: squad validation, legacy names, class colors, duplicates, order, presets and display-relative edges.");
        }

        private static void FullMonitorChecks()
        {
            var displays = new[] {
                new MonitorSelection.Display { Bounds = new Rectangle(0, 0, 1920, 1080), WorkArea = new Rectangle(0, 0, 1920, 1032) },
                new MonitorSelection.Display { Bounds = new Rectangle(-1200, -180, 1200, 1920), WorkArea = new Rectangle(-1144, -180, 1144, 1920) }
            };
            foreach (var display in displays)
            {
                foreach (MultiboxLayout layout in Enum.GetValues(typeof(MultiboxLayout)))
                {
                    var full = MultiboxWindows.Slots(display.Bounds, 1, layout)[0];
                    Check(full == display.Bounds && MultiboxWindows.ShouldMarkFullscreen(full, true, display.Bounds),
                        "One borderless slot with full-monitor mode must cover its monitor, including the reserved strip.");
                    Check(!MultiboxWindows.ShouldMarkFullscreen(full, false, display.Bounds),
                        "A framed full-monitor window was announced as a borderless presentation.");
                    Check(!MultiboxWindows.ShouldMarkFullscreen(full, true, null),
                        "Notifications must remain disabled even when an auto-hidden taskbar makes both rectangles equal.");
                    var work = MultiboxWindows.Slots(display.WorkArea, 1, layout)[0];
                    Check(display.Bounds.Contains(work) && !MultiboxWindows.ShouldMarkFullscreen(work, true, display.Bounds),
                        "The work-area rectangle doesn't cover the monitor's reserved strip.");

                    var splits = MultiboxWindows.Slots(display.Bounds, 3, layout);
                    var union = splits[0];
                    long area = 0;
                    foreach (var part in splits)
                    {
                        union = Rectangle.Union(union, part);
                        area += (long)part.Width * part.Height;
                        Check(!MultiboxWindows.ShouldMarkFullscreen(part, true, display.Bounds),
                            "A partial tile needs work-area information before requesting fullscreen.");
                        Check(MultiboxWindows.ShouldMarkFullscreen(part, true, display.Bounds, display.WorkArea)
                            == !display.WorkArea.Contains(part),
                            "Only tiles extending into the reserved taskbar strip should request fullscreen.");
                    }
                    Check(union == display.Bounds && area == (long)display.Bounds.Width * display.Bounds.Height,
                        "Three slots must collectively use the taskbar strip in full-monitor mode.");
                }
            }
            // Two inward-aligned 16:9 tiles per side display, with a free strip of desktop outside.
            foreach (int x in new[] { -2560, 2560 })
            {
                var screen = new Rectangle(x, 0, 2560, 1440);
                var work = new Rectangle(x, 0, 2560, 1392);
                var top = new Rectangle(x < 0 ? -1280 : 2560, 0, 1280, 720);
                var lower = new Rectangle(top.Left, 720, 1280, 720);
                var flush = new Rectangle(top.Left, 720, 1280, 672);
                Check(!MultiboxWindows.ShouldMarkFullscreen(top, true, screen, work)
                    && MultiboxWindows.ShouldMarkFullscreen(lower, true, screen, work)
                    && !MultiboxWindows.ShouldMarkFullscreen(flush, true, screen, work),
                    "The lower side client should request presentation exactly when overlapping a taskbar.");
                Check(!MultiboxWindows.ShouldMarkFullscreen(lower, false, screen, work)
                    && !MultiboxWindows.ShouldMarkFullscreen(lower, true, null, work)
                    && !MultiboxWindows.ShouldMarkFullscreen(lower, true, screen, screen)
                    && !MultiboxWindows.ShouldMarkFullscreen(lower, true, screen, Rectangle.Empty)
                    && !MultiboxWindows.ShouldMarkFullscreen(lower, true, screen, displays[0].WorkArea),
                    "Framed, disabled, auto-hidden or invalid taskbar configurations must leave partial tiles alone.");
                var topBar = new Rectangle(x, 48, 2560, 1392);
                var rightBar = new Rectangle(x, 0, 2512, 1440);
                Check(MultiboxWindows.ShouldMarkFullscreen(top, true, screen, topBar)
                    && !MultiboxWindows.ShouldMarkFullscreen(lower, true, screen, topBar)
                    && MultiboxWindows.ShouldMarkFullscreen(lower, true, screen, rightBar) == (x < 0),
                    "The reserved edge and tile alignment must determine which windows overlap the taskbar.");
            }
            var displaced = displays[0].Bounds;
            displaced.Offset(-displaced.Width, 0);
            Check(!MultiboxWindows.ShouldMarkFullscreen(displaced, true, displays[0].Bounds),
                "A same-sized rectangle at another monitor's origin cannot qualify.");
            Console.WriteLine("PASS: full monitor and reserved work areas, left and bottom taskbars, framed and borderless slots, multi-tile coverage and opt-in fullscreen policy.");
        }

        private static void TaskbarAutoHideChecks()
        {
            // Exercise the state transitions without changing the test machine's desktop.
            foreach (uint initial in new uint[] { 0, 1, 2, 3 })
            {
                uint flags = initial;
                int writes = 0;
                Func<uint> read = () => flags;
                Action<uint> write = value => { writes++; flags = value; };
                bool enabled = (initial & 1) != 0;
                MultiboxTaskbar.SetAutoHide(enabled, read, write);
                Check(writes == 0, "A matching auto-hide state must not be written again.");
                MultiboxTaskbar.SetAutoHide(!enabled, read, write);
                Check(flags == (initial ^ 1u) && writes == 1, "Auto-hide changed unrelated taskbar state.");
                MultiboxTaskbar.SetAutoHide(enabled, read, write);
                Check(flags == initial && writes == 2, "Toggling auto-hide back did not restore the original state.");
            }
            bool rejected = false;
            try { MultiboxTaskbar.SetAutoHide(true, () => 2u, value => { }); }
            catch (InvalidOperationException) { rejected = true; }
            Check(rejected, "Windows ignoring an auto-hide change must be reported.");
            Console.WriteLine("PASS: optional Windows taskbar auto-hide, preserved flags and write verification.");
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

        private static Rectangle ClientArea(IntPtr window)
        {
            NativeMethods.RECT rect;
            var origin = new Point();
            Check(NativeMethods.GetClientRect(window, out rect) && NativeMethods.ClientToScreen(window, ref origin),
                "Read synthetic client-area origin and size.");
            return new Rectangle(origin.X, origin.Y, rect.Width, rect.Height);
        }

        private static void NativeFullMonitorChecks(WoWClientWindow[] clients)
        {
            var first = clients[0];
            var second = clients[1];
            var firstOriginal = Bounds(first.Handle);
            var firstClientOriginal = ClientArea(first.Handle);
            var secondOriginal = Bounds(second.Handle);
            var secondClientOriginal = ClientArea(second.Handle);
            var display = Screen.PrimaryScreen;
            Rectangle monitor = display.Bounds;
            var half = MultiboxWindows.Slots(display.WorkingArea, 2, MultiboxLayout.Columns)[0];
            var marked = new HashSet<IntPtr>();
            int changes = 0;
            bool refuseNextMark = false, refuseNextUnmark = false;
            var windows = new MultiboxWindows(delegate(IntPtr window, bool enabled)
            {
                Check(window == first.Handle || window == second.Handle, "A foreign window was sent to the taskbar presenter.");
                ++changes;
                if (enabled)
                {
                    marked.Add(window);
                    if (refuseNextMark)
                    {
                        refuseNextMark = false;
                        throw new InvalidOperationException("Synthetic failure after a fullscreen mark.");
                    }
                }
                else
                {
                    marked.Remove(window);
                    if (refuseNextUnmark)
                    {
                        refuseNextUnmark = false;
                        throw new InvalidOperationException("Synthetic failure after clearing a fullscreen mark.");
                    }
                }
            });

            try
            {
                windows.Apply(first, monitor, true);
                Check(Bounds(first.Handle) == monitor && ClientArea(first.Handle) == monitor && changes == 0,
                    "Legacy placement must keep shell state untouched, even at monitor size.");
                windows.Apply(first, monitor, true, monitor);
                Check(marked.SetEquals(new[] { first.Handle }), "Changing only fullscreen intent failed to mark the window.");
                int markedCalls = changes;
                windows.Apply(first, monitor, true, monitor);
                Check(changes == markedCalls, "Reapplying the same presentation sent another shell notification.");
                windows.Apply(first, monitor, true);
                Check(marked.Count == 0 && Bounds(first.Handle) == monitor && ClientArea(first.Handle) == monitor,
                    "Disabling fullscreen intent must clear the mark even when the layout rectangle stays identical.");
                windows.Apply(first, monitor, true, monitor);
                windows.Apply(second, monitor, true, monitor);
                Check(marked.Contains(second.Handle), "The second test client could not be marked.");
                refuseNextUnmark = true;
                bool clearFailed = false;
                try { windows.Apply(first, half, true, monitor); }
                catch (Exception) { clearFailed = true; }
                Check(clearFailed && !refuseNextUnmark && marked.SetEquals(new[] { first.Handle, second.Handle })
                    && ClientArea(first.Handle) == monitor, "A failed unmark must roll back to full-monitor placement and its shell mark.");
                windows.Apply(first, half, true, monitor);
                Check(marked.SetEquals(new[] { second.Handle }) && ClientArea(first.Handle) == half,
                    "Changing a fullscreen client into a split slot must clear only its own mark.");
                windows.Apply(first, monitor, false, monitor);
                Check(!marked.Contains(first.Handle) && Frame(first.Handle) != 0 && Bounds(first.Handle) == monitor
                    && ClientArea(first.Handle) != monitor, "A framed window must use full outer bounds, without a shell mark.");

                var framedArea = ClientArea(first.Handle);
                refuseNextMark = true;
                bool failed = false;
                try { windows.Apply(first, monitor, true, monitor); }
                catch (Exception) { failed = true; }
                Check(failed && !refuseNextMark && marked.SetEquals(new[] { second.Handle }) && Bounds(first.Handle) == monitor
                    && ClientArea(first.Handle) == framedArea && Frame(first.Handle) != 0,
                    "A failed reapply must compensate the shell mark and return to the last framed placement.");
                windows.Restore(first);
                Check(!windows.HasChanges(first) && marked.SetEquals(new[] { second.Handle })
                    && Bounds(first.Handle) == firstOriginal && ClientArea(first.Handle) == firstClientOriginal,
                    "Restoring one client lost its original window or changed another client's presentation.");
                windows.RestoreAll();
                Check(marked.Count == 0 && !windows.HasChanges(second) && Bounds(second.Handle) == secondOriginal
                    && ClientArea(second.Handle) == secondClientOriginal, "Restore All must clear marks and restore the second client exactly.");
            }
            finally { windows.RestoreAll(); }
            Console.WriteLine("PASS: native full-monitor bounds, client area, frame transitions, shell mark lifetime, rollback and two-window restoration.");
        }

        private sealed class PassiveWindow : Form
        {
            protected override bool ShowWithoutActivation { get { return true; } }
        }

        private static void NativeBorderlessShellCheck(Process child)
        {
            var client = WindowFor(child);
            var original = Bounds(client.Handle);
            Check(Frame(client.Handle) == 0 && ClientArea(client.Handle) == original,
                "The shell integration fixture must already be borderless.");
            var screen = Screen.PrimaryScreen;
            var monitor = screen.Bounds;
            var foreground = NativeMethods.GetForegroundWindow();
            Check(foreground != client.Handle, "The passive fullscreen fixture must start without activating.");
            var windows = new MultiboxWindows();
            try
            {
                string warning = windows.Apply(client, monitor, false, monitor);
                Check(string.IsNullOrEmpty(warning), "Expected a working Windows Shell presenter on this runner: " + warning);
                Check(Bounds(client.Handle) == monitor && ClientArea(client.Handle) == monitor
                    && NativeMethods.GetForegroundWindow() == foreground, "Real fullscreen presentation changed focus or missed the monitor edges.");
                windows.Apply(client, screen.WorkingArea, false);
                Check(Bounds(client.Handle) == screen.WorkingArea && ClientArea(client.Handle) == screen.WorkingArea
                    && NativeMethods.GetForegroundWindow() == foreground, "Real work-area presentation changed focus or missed the work-area bounds.");
            }
            finally { windows.RestoreAll(); }
            Check(Frame(client.Handle) == 0 && Bounds(client.Handle) == original && ClientArea(client.Handle) == original,
                "Restoration must keep the original borderless frame and client rectangle.");

            int marks = 0;
            var unavailable = new MultiboxWindows(delegate(IntPtr window, bool enabled)
            {
                Check(window == client.Handle && enabled, "An unsupported presenter must not be sent an unmark.");
                marks++;
                throw new COMException("Synthetic unsupported fullscreen API", unchecked((int)0x80004001)); // E_NOTIMPL
            });
            try
            {
                string warning = unavailable.Apply(client, monitor, false, monitor);
                Check(!string.IsNullOrEmpty(warning) && marks == 1 && unavailable.HasChanges(client)
                    && ClientArea(client.Handle) == monitor && Bounds(client.Handle) == monitor,
                    "Unavailable shell presentation should keep the exact placement and report the limitation.");
            }
            finally { unavailable.Restore(client); }
            Check(marks == 1 && !unavailable.HasChanges(client) && ClientArea(client.Handle) == original
                && Bounds(client.Handle) == original, "Unsupported shell presentation lost the original placement.");
            Console.WriteLine("PASS: real shell presenter, foreground preservation, full monitor and work area, originally borderless restore and unsupported-shell fallback.");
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
                NativeFullMonitorChecks(clients);
                var borderlessChild = Process.Start(new ProcessStartInfo(exe, "--borderless-window")
                    { UseShellExecute = false, CreateNoWindow = true });
                children.Add(borderlessChild);
                NativeBorderlessShellCheck(borderlessChild);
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
            if (args.Length == 1 && (args[0] == "--window" || args[0] == "--borderless-window"))
            {
                using (Form form = args[0] == "--borderless-window" ? new PassiveWindow() : new Form())
                {
                    form.Text = "Offhand multibox test";
                    form.Size = new Size(420, 290);
                    if (args[0] == "--borderless-window") form.FormBorderStyle = FormBorderStyle.None;
                    Application.Run(form);
                }
                return;
            }
            LayoutChecks();
            PresetChecks();
            SnapChecks();
            LaunchOrderChecks();
            SquadRecordChecks();
            FullMonitorChecks();
            TaskbarAutoHideChecks();
            MapChecks();
            HoverChecks();
            FocusChecks();
            if (Environment.OSVersion.Platform == PlatformID.Win32NT) NativeChecks();
        }
    }
}
