using System;
using System.Collections.Generic;
using System.Drawing;

namespace Offhand.Companion
{
    using System.ComponentModel;
    using System.Diagnostics;
    using System.Globalization;
    using System.Runtime.InteropServices;

    internal enum MultiboxLayout { Grid, Rows, Columns }

    // Windows stores hover timing as a DWORD. A saved original may be outside the
    // slider's range and must round-trip without losing precision.
    internal sealed class HoverSettings : IEquatable<HoverSettings>
    {
        internal readonly bool Enabled, BringToFront;
        internal readonly uint DelayMs;

        internal HoverSettings(bool enabled, uint delayMs, bool bringToFront)
        {
            Enabled = enabled;
            DelayMs = delayMs;
            BringToFront = bringToFront;
        }

        internal HoverSettings WithEnabled(bool enabled)
        {
            return new HoverSettings(enabled, enabled ? (uint)MultiboxWindows.DefaultHoverDelayMs : DelayMs, BringToFront);
        }

        internal HoverSettings WithDelay(int delay)
        {
            return new HoverSettings(Enabled, (uint)Math.Max(0, Math.Min(delay, MultiboxWindows.MaxHoverDelayMs)), BringToFront);
        }

        internal HoverSettings WithBringToFront(bool bringToFront)
        {
            return new HoverSettings(Enabled, DelayMs, bringToFront);
        }

        public bool Equals(HoverSettings other)
        {
            return other != null && Enabled == other.Enabled && DelayMs == other.DelayMs && BringToFront == other.BringToFront;
        }
        public override bool Equals(object obj) { return Equals(obj as HoverSettings); }
        public override int GetHashCode() { return unchecked((int)DelayMs * 397) ^ (Enabled ? 2 : 0) ^ (BringToFront ? 1 : 0); }

        public override string ToString()
        {
            return (Enabled ? "1|" : "0|") + DelayMs.ToString(System.Globalization.CultureInfo.InvariantCulture)
                + (BringToFront ? "|1" : "|0");
        }

        internal static bool TryParse(string value, out HoverSettings settings)
        {
            settings = null;
            if (string.IsNullOrEmpty(value)) return false;
            string[] fields = value.Split('|');
            uint delay;
            if (fields.Length != 3 || (fields[0] != "0" && fields[0] != "1") || (fields[2] != "0" && fields[2] != "1")
                || !uint.TryParse(fields[1], System.Globalization.NumberStyles.None,
                    System.Globalization.CultureInfo.InvariantCulture, out delay)) return false;
            settings = new HoverSettings(fields[0] == "1", delay, fields[2] == "1");
            return true;
        }
    }

    internal sealed class MultiboxHoverFocus
    {
        internal readonly WoWClientWindow UnderPointer, Foreground;
        internal readonly bool SameTopLevelWindow;

        internal MultiboxHoverFocus(WoWClientWindow underPointer, WoWClientWindow foreground, bool sameTopLevelWindow)
        {
            UnderPointer = underPointer;
            Foreground = foreground;
            SameTopLevelWindow = sameTopLevelWindow;
        }
    }

    // Auto-hide belongs to the Windows desktop, independently of any layout.
    // Only the dedicated checkbox writes it. No taskbar window is hidden or moved.
    internal static class MultiboxTaskbar
    {
        private const uint AutoHide = 1;

        [StructLayout(LayoutKind.Sequential)]
        private struct AppBarData
        {
            internal uint Size;
            internal IntPtr Window;
            internal uint CallbackMessage, Edge;
            internal NativeMethods.RECT Bounds;
            internal IntPtr Parameter;
        }

        [DllImport("shell32.dll", ExactSpelling = true)]
        private static extern UIntPtr SHAppBarMessage(uint message, ref AppBarData data);

        [DllImport("user32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        private static extern IntPtr FindWindowW(string className, string title);

        private static uint ReadState()
        {
            var data = new AppBarData { Size = (uint)Marshal.SizeOf(typeof(AppBarData)) };
            return SHAppBarMessage(4, ref data).ToUInt32(); // ABM_GETSTATE
        }

        private static void WriteState(uint flags)
        {
            var data = new AppBarData {
                Size = (uint)Marshal.SizeOf(typeof(AppBarData)),
                Window = FindWindowW("Shell_TrayWnd", null),
                Parameter = new IntPtr((int)flags)
            };
            if (data.Window == IntPtr.Zero) throw new InvalidOperationException("The Windows taskbar is unavailable.");
            SHAppBarMessage(10, ref data); // ABM_SETSTATE always returns TRUE. Verify by reading the state.
        }

        internal static bool ReadAutoHide() { return (ReadState() & AutoHide) != 0; }

        internal static void SetAutoHide(bool enabled)
        {
            SetAutoHide(enabled, ReadState, WriteState);
        }

        internal static void SetAutoHide(bool enabled, Func<uint> read, Action<uint> write)
        {
            uint state = read();
            uint requested = enabled ? state | AutoHide : state & ~AutoHide;
            if (requested == state) return;
            write(requested);
            if (((read() & AutoHide) != 0) != enabled)
                throw new InvalidOperationException("Windows did not confirm the change. Check Taskbar settings in Windows.");
        }
    }

    internal sealed class MultiboxWindows
    {
        private const int GwlExStyle = -20;
        private const int WsMinimizeBox = 0x20000, WsMaximizeBox = 0x10000, WsSysMenu = 0x80000;
        private const int WsVisible = 0x10000000, WsClipSiblings = 0x04000000;
        // Apply and restore only the bits owned by the popup conversion.
        private const int PopupFrame = NativeMethods.WS_POPUP | WsVisible | WsClipSiblings | WsSysMenu;
        private const int FrameMask = NativeMethods.WS_CAPTION | NativeMethods.WS_THICKFRAME |
            WsMinimizeBox | WsMaximizeBox | PopupFrame;
        // WS_EX_DLGMODALFRAME, WS_EX_WINDOWEDGE, WS_EX_CLIENTEDGE and WS_EX_STATICEDGE.
        private const int EdgeMask = 0x1 | 0x100 | 0x200 | 0x20000;
        private const uint PlaceFlags = NativeMethods.SWP_NOZORDER | NativeMethods.SWP_NOACTIVATE;
        private const uint FrameFlags = PlaceFlags | NativeMethods.SWP_FRAMECHANGED;

        private sealed class Snapshot
        {
            internal WoWClientWindow Client;
            internal NativeMethods.WINDOWPLACEMENT Placement;
            internal int Frame, Edges;
            internal Size ClientSize;
            internal bool FrameChanged;
            // Null means the Shell call failed and its effect needs to be reconciled.
            internal bool? ShellFullscreen = false;
        }

        // HWNDs can be reused. Each lookup also checks PID and process creation time.
        private readonly Dictionary<IntPtr, Snapshot> originals = new Dictionary<IntPtr, Snapshot>();

        internal const string OriginalPrefix = "MultiboxOriginal.";

        private static string FormatOriginalKey(int pid, long started, IntPtr hwnd)
        {
            return string.Format(CultureInfo.InvariantCulture, "{0}{1}.{2}.{3:X}", OriginalPrefix, pid, started, hwnd.ToInt64());
        }

        internal static string OriginalKey(WoWClientWindow client)
        {
            return FormatOriginalKey(client.Pid, client.StartedUtcTicks, client.Handle);
        }

        internal static bool TryOriginalIdentity(string key, out int pid, out long started, out IntPtr hwnd)
        {
            pid = 0;
            started = 0;
            hwnd = IntPtr.Zero;
            if (string.IsNullOrEmpty(key) || key.Length > 80 || !key.StartsWith(OriginalPrefix, StringComparison.Ordinal)) return false;
            string[] identity = key.Substring(OriginalPrefix.Length).Split('.');
            long address;
            if (identity.Length != 3 ||
                !int.TryParse(identity[0], NumberStyles.None, CultureInfo.InvariantCulture, out pid) || pid <= 0 ||
                !long.TryParse(identity[1], NumberStyles.None, CultureInfo.InvariantCulture, out started) ||
                started <= 0 || started > DateTime.MaxValue.Ticks ||
                !long.TryParse(identity[2], NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out address) ||
                address == 0 || (IntPtr.Size == 4 && (address < int.MinValue || address > int.MaxValue))) return false;
            hwnd = new IntPtr(address);
            return key == FormatOriginalKey(pid, started, hwnd);
        }

        internal Dictionary<string, string> ExportOriginals()
        {
            var records = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var state in originals.Values)
            {
                var p = state.Placement;
                var r = p.rcNormalPosition;
                int[] fields = { p.flags, p.showCmd, p.ptMinPosition.X, p.ptMinPosition.Y, p.ptMaxPosition.X, p.ptMaxPosition.Y,
                    r.Left, r.Top, r.Right, r.Bottom, state.Frame, state.Edges, state.ClientSize.Width, state.ClientSize.Height,
                    state.FrameChanged ? 1 : 0, state.ShellFullscreen.HasValue ? (state.ShellFullscreen.Value ? 1 : 0) : -1 };
                records.Add(OriginalKey(state.Client), "v1|" + string.Join("|",
                    Array.ConvertAll(fields, value => value.ToString(CultureInfo.InvariantCulture))));
            }
            return records;
        }

        // A completed discovery proved this identity has gone. A reused HWND may
        // already own a different original in the manager.
        internal void ForgetOriginal(string key)
        {
            int pid; long started; IntPtr hwnd;
            Snapshot state;
            if (TryOriginalIdentity(key, out pid, out started, out hwnd) && originals.TryGetValue(hwnd, out state) &&
                state.Client.Pid == pid && state.Client.StartedUtcTicks == started) originals.Remove(hwnd);
        }

        // confirmedClient comes from this session's game discovery. Persisted text can
        // supply a baseline for that exact client, never select a process or window.
        internal bool ImportOriginal(WoWClientWindow confirmedClient, string key, string value)
        {
            int pid; long started; IntPtr hwnd;
            if (confirmedClient == null || !TryOriginalIdentity(key, out pid, out started, out hwnd) ||
                confirmedClient.Pid != pid || confirmedClient.StartedUtcTicks != started || confirmedClient.Handle != hwnd ||
                !Array.Exists(WoWClientWindow.ProcessNames, name => string.Equals(name, confirmedClient.ProcessName, StringComparison.OrdinalIgnoreCase)) ||
                string.IsNullOrEmpty(value) || value.Length > 240) return false;
            string[] fields = value.Split('|');
            if (fields.Length != 17 || fields[0] != "v1") return false;
            var data = new int[16];
            for (int i = 0; i < data.Length; i++)
                if (!int.TryParse(fields[i + 1], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out data[i])) return false;

            var normal = new NativeMethods.RECT { Left = data[6], Top = data[7], Right = data[8], Bottom = data[9] };
            int flags = data[0], show = data[1], frame = data[10], edges = data[11];
            var clientSize = new Size(data[12], data[13]);
            int changed = data[14], marked = data[15];
            // GetWindowPlacement reports SW_SHOWNORMAL, SW_SHOWMINIMIZED or SW_SHOWMAXIMIZED.
            // Accept only documented WPF flags and the style bits the manager itself can own.
            long width = (long)normal.Right - normal.Left, height = (long)normal.Bottom - normal.Top;
            if ((flags & ~7) != 0 || show < 1 || show > 3 || width <= 0 || height <= 0 ||
                width > int.MaxValue || height > int.MaxValue || (frame & ~FrameMask) != 0 || (edges & ~EdgeMask) != 0 ||
                clientSize.Width < 0 || clientSize.Height < 0 || (changed != 0 && changed != 1) || marked < -1 || marked > 1)
                return false;

            if (!HasChanges(confirmedClient))
            {
                var placement = new NativeMethods.WINDOWPLACEMENT {
                    length = Marshal.SizeOf(typeof(NativeMethods.WINDOWPLACEMENT)), flags = flags, showCmd = show,
                    ptMinPosition = new Point(data[2], data[3]), ptMaxPosition = new Point(data[4], data[5]), rcNormalPosition = normal
                };
                originals[hwnd] = new Snapshot { Client = confirmedClient, Placement = placement, Frame = frame,
                    Edges = edges, ClientSize = clientSize, FrameChanged = changed == 1, ShellFullscreen = marked < 0 ? (bool?)null : marked == 1 };
            }
            return true;
        }

        private readonly Action<IntPtr, bool> markFullscreen;

        internal MultiboxWindows() : this(MarkShellFullscreen) { }

        internal MultiboxWindows(Action<IntPtr, bool> markFullscreen)
        {
            if (markFullscreen == null) throw new ArgumentNullException("markFullscreen");
            this.markFullscreen = markFullscreen;
        }

        private static void MarkShellFullscreen(IntPtr window, bool fullscreen)
        {
            string failure;
            int? hresult;
            if (!TaskbarPresentation.TrySetFullscreen(window, fullscreen, out failure, out hresult))
                throw new COMException("Windows could not update fullscreen taskbar presentation: " + failure,
                    hresult ?? unchecked((int)0x80004005)); // E_FAIL for a vanished HWND
        }

        private static bool UnsupportedTaskbar(int hresult)
        {
            return hresult == unchecked((int)0x80040154)   // REGDB_E_CLASSNOTREG
                || hresult == unchecked((int)0x80040111)   // CLASS_E_CLASSNOTAVAILABLE
                || hresult == unchecked((int)0x80004002)   // E_NOINTERFACE
                || hresult == unchecked((int)0x80004001);  // E_NOTIMPL
        }

        internal static bool ShouldMarkFullscreen(Rectangle slot, bool borderless,
            Rectangle? fullscreenDisplayBounds, Rectangle? workArea = null)
        {
            if (!borderless || !fullscreenDisplayBounds.HasValue || slot.Width <= 0 || slot.Height <= 0)
                return false;
            var display = fullscreenDisplayBounds.Value;
            if (slot == display) return true;
            // A lower tile in a 16:9 stack can cover the taskbar without filling
            // the display. Compare physical edges, including left/top taskbars.
            if (!workArea.HasValue || !display.Contains(slot)) return false;
            var work = workArea.Value;
            return work.Width > 0 && work.Height > 0 && display.Contains(work) &&
                work.IntersectsWith(slot) && !work.Contains(slot);
        }

        private string SetShellFullscreen(Snapshot owner, bool fullscreen, bool allowUnsupported = false)
        {
            if (owner.ShellFullscreen == fullscreen) return null;
            using (var process = CompanionForm.OpenLiveClient(owner.Client))
            {
                if (process == null)
                {
                    if (fullscreen || OriginalWindowMayExist(owner.Client))
                        throw new InvalidOperationException("The arranged WoW window could not be verified for taskbar presentation.");
                    // Explorer drops its registration when a window is destroyed. Never
                    // clear the Shell state on a new owner of a recycled handle.
                    owner.ShellFullscreen = false;
                    return null;
                }
                bool noPriorMark = owner.ShellFullscreen == false;
                owner.ShellFullscreen = null;
                try { markFullscreen(owner.Client.Handle, fullscreen); }
                catch (COMException error)
                {
                    if (!allowUnsupported || !fullscreen || !noPriorMark || !UnsupportedTaskbar(error.ErrorCode)) throw;
                    // The shell cannot implement this mark. Geometry remains valid and
                    // there is no registration for this window to undo.
                    owner.ShellFullscreen = false;
                    return "This Windows shell does not support fullscreen taskbar presentation. The taskbar may remain visible.";
                }
                owner.ShellFullscreen = fullscreen;
                return null;
            }
        }

        private static bool OriginalWindowMayExist(WoWClientWindow client)
        {
            try
            {
                using (var process = Process.GetProcessById(client.Pid))
                {
                    if (process.HasExited || process.StartTime.ToUniversalTime().Ticks != client.StartedUtcTicks) return false;
                }
            }
            catch (ArgumentException) { return false; }
            catch (InvalidOperationException) { return false; }
            uint owner;
            NativeMethods.SetLastError(0);
            if (NativeMethods.GetWindowThreadProcessId(client.Handle, out owner) != 0) return owner == client.Pid;
            // Keep a potentially live baseline on access errors. ERROR_INVALID_WINDOW_HANDLE
            // positively identifies a destroyed window even when its process is still alive.
            return Marshal.GetLastWin32Error() != 1400;
        }

        internal static Rectangle[] Slots(Rectangle area, int count, MultiboxLayout layout)
        {
            if (count < 0) throw new ArgumentOutOfRangeException("count");
            if (count == 0) return new Rectangle[0];
            int columns;
            switch (layout)
            {
                case MultiboxLayout.Rows: columns = 1; break;
                case MultiboxLayout.Columns: columns = count; break;
                case MultiboxLayout.Grid: columns = (int)Math.Ceiling(Math.Sqrt(count)); break;
                default: throw new ArgumentOutOfRangeException("layout");
            }
            int rows = 1 + (count - 1) / columns;
            if (columns > area.Width || rows > area.Height)
                throw new InvalidOperationException("The selected work area is too small for this layout.");

            var slots = new Rectangle[count];
            for (int i = 0; i < count; i++)
            {
                int row = i / columns, column = i % columns;
                int inRow = Math.Min(columns, count - row * columns);
                int left = area.Left + (int)((long)area.Width * column / inRow);
                int right = area.Left + (int)((long)area.Width * (column + 1) / inRow);
                int top = area.Top + (int)((long)area.Height * row / rows);
                int bottom = area.Top + (int)((long)area.Height * (row + 1) / rows);
                slots[i] = Rectangle.FromLTRB(left, top, right, bottom);
            }
            return slots;
        }

        private static Snapshot Capture(WoWClientWindow client)
        {
            var placement = new NativeMethods.WINDOWPLACEMENT();
            placement.length = Marshal.SizeOf(typeof(NativeMethods.WINDOWPLACEMENT));
            if (!NativeMethods.GetWindowPlacement(client.Handle, ref placement))
                throw new Win32Exception(Marshal.GetLastWin32Error(), "Could not read the WoW window placement.");
            NativeMethods.RECT rect;
            var size = NativeMethods.GetClientRect(client.Handle, out rect) ? new Size(rect.Width, rect.Height) : Size.Empty;
            return new Snapshot { Client = client, Placement = placement, ClientSize = size,
                Frame = ReadStyle(client.Handle, NativeMethods.GWL_STYLE) & FrameMask,
                Edges = ReadStyle(client.Handle, GwlExStyle) & EdgeMask };
        }

        private static int ReadStyle(IntPtr window, int index)
        {
            // GWL_STYLE is a 32-bit value on both Win32 and Win64.
            NativeMethods.SetLastError(0);
            int style = NativeMethods.GetWindowLong(window, index);
            if (style == 0)
            {
                int error = Marshal.GetLastWin32Error();
                if (error != 0) throw new Win32Exception(error, "Could not read the WoW window style.");
            }
            return style;
        }

        private static void SetStyleBits(IntPtr window, int index, int mask, int bits)
        {
            int style = ReadStyle(window, index);
            int next = (style & ~mask) | bits;
            if (style == next) return;
            NativeMethods.SetLastError(0);
            if (NativeMethods.SetWindowLong(window, index, next) == 0)
            {
                int error = Marshal.GetLastWin32Error();
                if (error != 0) throw new Win32Exception(error, "Windows refused the title bar change.");
            }
        }

        private static void SetFrame(IntPtr window, int frame, int edges)
        {
            SetStyleBits(window, NativeMethods.GWL_STYLE, FrameMask, frame);
            SetStyleBits(window, GwlExStyle, EdgeMask, edges);
        }

        private static bool AtBounds(IntPtr window, Rectangle bounds, bool borderless)
        {
            NativeMethods.RECT outer;
            if (!NativeMethods.GetWindowRect(window, out outer) || outer.Left != bounds.Left || outer.Top != bounds.Top
                || outer.Width != bounds.Width || outer.Height != bounds.Height) return false;
            if (!borderless) return true;
            NativeMethods.RECT client;
            if (!NativeMethods.GetClientRect(window, out client)) return false;
            var topLeft = new Point(client.Left, client.Top);
            var bottomRight = new Point(client.Right, client.Bottom);
            return NativeMethods.ClientToScreen(window, ref topLeft) && NativeMethods.ClientToScreen(window, ref bottomRight)
                && topLeft == bounds.Location && bottomRight.X == bounds.Right && bottomRight.Y == bounds.Bottom;
        }

        private static void Place(WoWClientWindow client, Process process, Rectangle bounds, uint flags)
        {
            if (!CompanionForm.IsLiveClient(process, client))
                throw new InvalidOperationException("The selected WoW window changed during placement.");
            if (!NativeMethods.SetWindowPos(client.Handle, IntPtr.Zero, bounds.X, bounds.Y,
                bounds.Width, bounds.Height, flags))
                throw new Win32Exception(Marshal.GetLastWin32Error(), "Windows refused the requested layout.");
        }

        internal Size OriginalClientSize(WoWClientWindow client)
        {
            return HasChanges(client) ? originals[client.Handle].ClientSize : Size.Empty;
        }

        internal bool HasChanges(WoWClientWindow client)
        {
            Snapshot snapshot;
            return client != null && originals.TryGetValue(client.Handle, out snapshot) && snapshot.Client.SameWindow(client);
        }

        internal string Apply(WoWClientWindow client, Rectangle bounds, bool removeTitleBars,
            Rectangle? fullscreenDisplayBounds = null, Rectangle? workArea = null)
        {
            if (client == null) throw new ArgumentNullException("client");
            if (bounds.Width < 1 || bounds.Height < 1)
                throw new ArgumentOutOfRangeException("bounds");

            using (Process process = CompanionForm.OpenLiveClient(client))
            {
                if (process == null)
                    throw new InvalidOperationException("A WoW window has closed or changed. Refresh the client list.");
                IntPtr window = client.Handle;
                if (NativeMethods.IsHungAppWindow(window))
                    throw new InvalidOperationException("The selected WoW window is not responding.");
                var before = Capture(client);
                bool wasManaged = HasChanges(client);
                var original = wasManaged ? originals[window] : before;
                bool frameWasChanged = original.FrameChanged;
                bool previousFullscreen = original.ShellFullscreen == true;
                originals[window] = original;

                try
                {
                    int frame = ApplyGeometry(client, process, bounds, removeTitleBars, before, original, wasManaged);
                    bool borderless = (frame & (NativeMethods.WS_CAPTION | NativeMethods.WS_THICKFRAME)) == 0;
                    bool fullscreen = ShouldMarkFullscreen(bounds, borderless, fullscreenDisplayBounds, workArea)
                        && AtBounds(window, bounds, true);
                    return SetShellFullscreen(original, fullscreen, true);
                }
                catch (Exception failure)
                {
                    try
                    {
                        RestoreState(before, true, original, previousFullscreen);
                        original.FrameChanged = frameWasChanged;
                        if (!wasManaged) originals.Remove(window);
                    }
                    catch (Exception rollback)
                    {
                        throw new InvalidOperationException(failure.Message + " Restoring the previous placement also failed: " + rollback.Message, failure);
                    }
                    throw;
                }
            }
        }

        private static int ApplyGeometry(WoWClientWindow client, Process process, Rectangle bounds,
            bool removeTitleBars, Snapshot before, Snapshot original, bool wasManaged)
        {
            IntPtr window = client.Handle;
            bool normalized = NativeMethods.IsIconic(window) || NativeMethods.IsZoomed(window);
            if (normalized)
            {
                var normal = before.Placement;
                normal.flags = 0;
                normal.showCmd = 4; // SW_SHOWNOACTIVATE
                if (!NativeMethods.SetWindowPlacement(window, ref normal))
                    throw new Win32Exception(Marshal.GetLastWin32Error(), "Windows could not restore the window for tiling.");
            }
            var framed = original.FrameChanged ? original : before;
            int frame = removeTitleBars ? PopupFrame : framed.Frame;
            int edges = removeTitleBars ? 0 : framed.Edges;
            bool styleChanged = frame != before.Frame || edges != before.Edges;
            if (!normalized && !styleChanged && (!removeTitleBars || wasManaged) &&
                AtBounds(window, bounds, removeTitleBars)) return frame;
            if (styleChanged) {
                if (!CompanionForm.IsLiveClient(process, client))
                    throw new InvalidOperationException("The selected WoW window changed before applying its frame.");
                original.FrameChanged = true;
                SetFrame(window, frame, edges);
            }

            Place(client, process, bounds, FrameFlags);
            if (removeTitleBars) {
                // Popup chrome makes the game area equal to the slot. Follow WoWBoxer's
                // resize sequence so the game observes a real client-size transition and
                // can refresh its mouse bounds even when the original outer size matched.
                var intermediate = new Rectangle(bounds.X, bounds.Y, checked(bounds.Width + 1), bounds.Height);
                Place(client, process, intermediate, PlaceFlags);
                Place(client, process, bounds, FrameFlags);
            }
            if (!AtBounds(window, bounds, removeTitleBars) ||
                (ReadStyle(window, NativeMethods.GWL_STYLE) & FrameMask) != frame ||
                (ReadStyle(window, GwlExStyle) & EdgeMask) != edges)
                throw new InvalidOperationException("WoW did not accept the requested window frame, position or game area.");
            return frame;
        }

        private void RestoreState(Snapshot placement, bool restoreFrame, Snapshot owner, bool fullscreen)
        {
            // Attempt both parts even when WoW refuses geometry or Explorer is unavailable.
            // Keep the original snapshot on failure so Restore can be retried.
            Exception placementError = null;
            try { RestoreSnapshot(placement, restoreFrame); }
            catch (Exception error) { placementError = error; }
            try { SetShellFullscreen(owner, fullscreen); }
            catch (Exception error)
            {
                if (placementError == null) throw;
                throw new InvalidOperationException(placementError.Message + " " + error.Message, placementError);
            }
            if (placementError != null) throw new InvalidOperationException(placementError.Message, placementError);
        }

        private static void RestoreSnapshot(Snapshot state, bool restoreFrame)
        {
            using (Process process = CompanionForm.OpenLiveClient(state.Client))
            {
                if (process == null)
                {
                    if (OriginalWindowMayExist(state.Client))
                        throw new InvalidOperationException("The arranged WoW window is currently unavailable. Its original placement was kept for retry.");
                    return;
                }
                IntPtr window = state.Client.Handle;
                if (NativeMethods.IsHungAppWindow(window))
                    throw new InvalidOperationException("The WoW window is not responding.");
                if (restoreFrame)
                {
                    SetFrame(window, state.Frame, state.Edges);
                    const uint noSizeOrMove = 0x0001 | 0x0002;
                    if (!NativeMethods.SetWindowPos(window, IntPtr.Zero, 0, 0, 0, 0, FrameFlags | noSizeOrMove))
                        throw new Win32Exception(Marshal.GetLastWin32Error(), "Windows could not refresh the original title bar.");
                }
                var placement = state.Placement;
                if (!NativeMethods.SetWindowPlacement(window, ref placement))
                    throw new Win32Exception(Marshal.GetLastWin32Error(), "Windows could not restore the original placement.");
                if (restoreFrame && ((ReadStyle(window, NativeMethods.GWL_STYLE) & FrameMask) != state.Frame ||
                    (ReadStyle(window, GwlExStyle) & EdgeMask) != state.Edges))
                    throw new InvalidOperationException("WoW did not keep its original window frame.");
            }
        }

        internal void Restore(WoWClientWindow client)
        {
            if (!HasChanges(client)) return;
            var state = originals[client.Handle];
            RestoreState(state, state.FrameChanged, state, false);
            originals.Remove(client.Handle);
        }

        internal void RestoreAll()
        {
            var failures = new List<string>();
            foreach (var state in new List<Snapshot>(originals.Values))
            {
                try { Restore(state.Client); }
                catch (Exception error) { failures.Add(state.Client + ": " + error.Message); }
            }
            if (failures.Count != 0) throw new InvalidOperationException(string.Join(Environment.NewLine, failures));
        }

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool GetCursorPos(out Point point);
        [DllImport("user32.dll")]
        private static extern IntPtr WindowFromPoint(Point point);
        [DllImport("user32.dll")]
        private static extern IntPtr GetAncestor(IntPtr handle, uint flags);

        internal static MultiboxHoverFocus ReadHoverFocus(IList<WoWClientWindow> clients)
        {
            Point point;
            if (!GetCursorPos(out point))
                throw new Win32Exception(Marshal.GetLastWin32Error(), "Could not read the pointer position on this desktop.");
            IntPtr hit = WindowFromPoint(point);
            IntPtr pointerRoot = hit == IntPtr.Zero ? IntPtr.Zero : GetAncestor(hit, 2); // GA_ROOT, including child controls
            IntPtr foreground = NativeMethods.GetForegroundWindow();
            uint pointerPid = ReadKnownOwner(clients, pointerRoot);
            uint foregroundPid = foreground == pointerRoot ? pointerPid : ReadKnownOwner(clients, foreground);
            return MatchHoverFocus(clients, pointerRoot, pointerPid, foreground, foregroundPid);
        }

        // Query window ownership only for handles in this discovery snapshot.
        // Overlays or dialogs in the same process are not the recognized game window.
        private static uint ReadKnownOwner(IList<WoWClientWindow> clients, IntPtr window)
        {
            if (window != IntPtr.Zero)
                foreach (var client in clients)
                    if (client.Handle == window)
                    {
                        uint owner;
                        return NativeMethods.GetWindowThreadProcessId(window, out owner) != 0 ? owner : 0;
                    }
            return 0;
        }

        internal static MultiboxHoverFocus MatchHoverFocus(IList<WoWClientWindow> clients, IntPtr pointerRoot,
            uint pointerPid, IntPtr foreground, uint foregroundPid)
        {
            WoWClientWindow pointed = null, active = null;
            foreach (var client in clients)
            {
                if (pointerPid != 0 && client.Handle == pointerRoot && client.Pid == pointerPid) pointed = client;
                if (foregroundPid != 0 && client.Handle == foreground && client.Pid == foregroundPid) active = client;
            }
            return new MultiboxHoverFocus(pointed, active, pointerRoot != IntPtr.Zero && pointerRoot == foreground);
        }

        [DllImport("user32.dll", EntryPoint = "SystemParametersInfoW", SetLastError = true)]
        private static extern bool GetTracking(uint action, uint parameter, out uint value, uint flags);
        [DllImport("user32.dll", EntryPoint = "SystemParametersInfoW", SetLastError = true)]
        private static extern bool SetTracking(uint action, uint parameter, UIntPtr value, uint flags);

        internal const int DefaultHoverDelayMs = 30;
        internal const int MaxHoverDelayMs = 500;

        internal static bool ReadHover()
        {
            uint enabled;
            if (!GetTracking(0x1000, 0, out enabled, 0)) // SPI_GETACTIVEWINDOWTRACKING
                throw new Win32Exception(Marshal.GetLastWin32Error(), "Could not read Windows hover activation.");
            return enabled != 0;
        }

        internal static uint ReadHoverDelay()
        {
            uint delay;
            if (!GetTracking(0x2002, 0, out delay, 0)) // SPI_GETACTIVEWNDTRKTIMEOUT
                throw new Win32Exception(Marshal.GetLastWin32Error(), "Could not read the Windows hover delay.");
            return delay;
        }

        private static bool ReadHoverBringToFront()
        {
            uint front;
            if (!GetTracking(0x100C, 0, out front, 0)) // SPI_GETACTIVEWNDTRKZORDER
                throw new Win32Exception(Marshal.GetLastWin32Error(), "Could not read the Windows hover stacking preference.");
            return front != 0;
        }

        internal static HoverSettings ReadHoverSettings()
        {
            return new HoverSettings(ReadHover(), ReadHoverDelay(), ReadHoverBringToFront());
        }

        private static void SetWindowsHoverTracking(bool enabled)
        {
            if (ReadHover() == enabled) return;
            if (!SetTracking(0x1001, 0, new UIntPtr(enabled ? 1u : 0u), 0x0001 | 0x0002))
                throw new Win32Exception(Marshal.GetLastWin32Error(), "Windows refused the hover activation change.");
            if (ReadHover() != enabled) throw new InvalidOperationException("Windows did not apply hover activation.");
        }

        // Preserve the full DWORD for rollback, including values set outside this app's slider range.
        internal static void SetWindowsHoverDelay(uint delay)
        {
            if (ReadHoverDelay() == delay) return;
            if (!SetTracking(0x2003, 0, new UIntPtr(delay), 0x0001 | 0x0002)) // SPI_SETACTIVEWNDTRKTIMEOUT
                throw new Win32Exception(Marshal.GetLastWin32Error(), "Windows refused the hover delay change.");
            if (ReadHoverDelay() != delay) throw new InvalidOperationException("Windows did not apply the hover delay.");
        }

        private static void SetWindowsHoverBringToFront(bool front)
        {
            if (ReadHoverBringToFront() == front) return;
            if (!SetTracking(0x100D, 0, new UIntPtr(front ? 1u : 0u), 0x0001 | 0x0002)) // SPI_SETACTIVEWNDTRKZORDER
                throw new Win32Exception(Marshal.GetLastWin32Error(), "Windows refused the hover stacking change.");
            if (ReadHoverBringToFront() != front) throw new InvalidOperationException("Windows did not apply hover stacking.");
        }

        internal static void WriteHoverSettings(HoverSettings desired)
        {
            ApplyHoverSettings(ReadHoverSettings(), desired, SetWindowsHoverTracking, SetWindowsHoverDelay,
                SetWindowsHoverBringToFront);
        }

        internal static void ApplyHoverSettings(HoverSettings previous, HoverSettings desired, Action<bool> setTracking,
            Action<uint> setDelay, Action<bool> setBringToFront)
        {
            if (desired == null) throw new ArgumentNullException("desired");
            if (previous.Equals(desired)) return;
            var rollback = new Stack<Action>(3);
            try
            {
                if (previous.DelayMs != desired.DelayMs)
                {
                    rollback.Push(delegate { setDelay(previous.DelayMs); });
                    setDelay(desired.DelayMs);
                }
                if (previous.BringToFront != desired.BringToFront)
                {
                    rollback.Push(delegate { setBringToFront(previous.BringToFront); });
                    setBringToFront(desired.BringToFront);
                }
                if (previous.Enabled != desired.Enabled)
                {
                    rollback.Push(delegate { setTracking(previous.Enabled); });
                    setTracking(desired.Enabled);
                }
            }
            catch (Exception failure)
            {
                // A failed readback may follow a successful native write. Restore
                // attempted settings in reverse order, even if one restore fails.
                var errors = new List<string>();
                foreach (Action restore in rollback)
                    try { restore(); } catch (Exception error) { errors.Add(error.Message); }
                if (errors.Count != 0)
                    throw new InvalidOperationException(failure.Message + " Restoring the Windows hover settings also failed: "
                        + string.Join(" ", errors), failure);
                throw;
            }
        }
    }
}
