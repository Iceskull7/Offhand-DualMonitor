using System;
using System.Collections.Generic;
using System.Drawing;

namespace Offhand.Companion
{
    using System.ComponentModel;
    using System.Diagnostics;
    using System.Runtime.InteropServices;

    internal enum MultiboxLayout { Grid, Rows, Columns }

    internal sealed class MultiboxWindows
    {
        private const int FrameMask = NativeMethods.WS_CAPTION | NativeMethods.WS_THICKFRAME;
        private const uint FrameFlags = NativeMethods.SWP_NOZORDER | NativeMethods.SWP_NOACTIVATE | NativeMethods.SWP_FRAMECHANGED;

        private sealed class Snapshot
        {
            internal WoWClientWindow Client;
            internal NativeMethods.WINDOWPLACEMENT Placement;
            internal int Frame;
            internal Size ClientSize;
            internal bool FrameChanged;
        }

        // HWNDs can be reused. Each lookup also checks PID and process creation time.
        private readonly Dictionary<IntPtr, Snapshot> originals = new Dictionary<IntPtr, Snapshot>();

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
                Frame = ReadStyle(client.Handle) & FrameMask };
        }

        private static int ReadStyle(IntPtr window)
        {
            // GWL_STYLE is a 32-bit value on both Win32 and Win64.
            NativeMethods.SetLastError(0);
            int style = NativeMethods.GetWindowLong(window, NativeMethods.GWL_STYLE);
            if (style == 0)
            {
                int error = Marshal.GetLastWin32Error();
                if (error != 0) throw new Win32Exception(error, "Could not read the WoW window style.");
            }
            return style;
        }

        private static void SetFrame(IntPtr window, int frame)
        {
            int style = ReadStyle(window);
            int next = (style & ~FrameMask) | frame;
            if (style == next) return;
            NativeMethods.SetLastError(0);
            if (NativeMethods.SetWindowLong(window, NativeMethods.GWL_STYLE, next) == 0)
            {
                int error = Marshal.GetLastWin32Error();
                if (error != 0) throw new Win32Exception(error, "Windows refused the title bar change.");
            }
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

        internal void Apply(WoWClientWindow client, Rectangle bounds, bool removeTitleBars)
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
                originals[window] = original;

                try
                {
                    if (NativeMethods.IsIconic(window) || NativeMethods.IsZoomed(window))
                    {
                        var normal = before.Placement;
                        normal.flags = 0;
                        normal.showCmd = 4; // SW_SHOWNOACTIVATE
                        if (!NativeMethods.SetWindowPlacement(window, ref normal))
                            throw new Win32Exception(Marshal.GetLastWin32Error(), "Windows could not restore the window for tiling.");
                    }
                    int frame = removeTitleBars ? 0 : (original.FrameChanged ? original.Frame : before.Frame);
                    if (frame != before.Frame)
                    {
                        SetFrame(window, frame);
                        original.FrameChanged = true;
                    }
                    if (!NativeMethods.SetWindowPos(window, IntPtr.Zero, bounds.X, bounds.Y,
                        bounds.Width, bounds.Height, FrameFlags))
                        throw new Win32Exception(Marshal.GetLastWin32Error(), "Windows refused the requested layout.");
                    NativeMethods.RECT actual;
                    if (!NativeMethods.GetWindowRect(window, out actual) || actual.Left != bounds.Left
                        || actual.Top != bounds.Top || actual.Width != bounds.Width || actual.Height != bounds.Height
                        || (ReadStyle(window) & FrameMask) != frame)
                        throw new InvalidOperationException("WoW did not accept the requested window size, position or title bar.");
                }
                catch (Exception failure)
                {
                    try
                    {
                        RestoreSnapshot(before, true);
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

        private static void RestoreSnapshot(Snapshot state, bool restoreFrame)
        {
            using (Process process = CompanionForm.OpenLiveClient(state.Client))
            {
                if (process == null) return; // The original window no longer exists.
                IntPtr window = state.Client.Handle;
                if (NativeMethods.IsHungAppWindow(window))
                    throw new InvalidOperationException("The WoW window is not responding.");
                if (restoreFrame)
                {
                    SetFrame(window, state.Frame);
                    const uint noSizeOrMove = 0x0001 | 0x0002;
                    if (!NativeMethods.SetWindowPos(window, IntPtr.Zero, 0, 0, 0, 0, FrameFlags | noSizeOrMove))
                        throw new Win32Exception(Marshal.GetLastWin32Error(), "Windows could not refresh the original title bar.");
                }
                var placement = state.Placement;
                if (!NativeMethods.SetWindowPlacement(window, ref placement))
                    throw new Win32Exception(Marshal.GetLastWin32Error(), "Windows could not restore the original placement.");
            }
        }

        internal void Restore(WoWClientWindow client)
        {
            if (!HasChanges(client)) return;
            var state = originals[client.Handle];
            RestoreSnapshot(state, state.FrameChanged);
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

        private static uint CheckedHoverDelay(int delay)
        {
            if (delay < 0 || delay > MaxHoverDelayMs) throw new ArgumentOutOfRangeException("delay");
            return (uint)delay;
        }

        internal static void SetHoverDelay(int delay)
        {
            SetWindowsHoverDelay(CheckedHoverDelay(delay));
        }

        internal static void SetHover(bool enabled, int desiredDelayMs)
        {
            if (!enabled) { SetWindowsHoverTracking(false); return; }
            uint desired = CheckedHoverDelay(desiredDelayMs);
            EnableHover(ReadHover(), ReadHoverDelay(), desired, SetWindowsHoverTracking, SetWindowsHoverDelay);
        }

        internal static void EnableHover(bool wasEnabled, uint previousDelay, uint desiredDelay,
            Action<bool> setTracking, Action<uint> setDelay)
        {
            bool changeDelay = previousDelay != desiredDelay;
            bool attemptedTracking = false;
            try
            {
                if (changeDelay) setDelay(desiredDelay);
                if (!wasEnabled)
                {
                    attemptedTracking = true;
                    setTracking(true);
                }
            }
            catch (Exception failure)
            {
                // A failed readback may follow a successful native write. The setters
                // read the current value again and skip changes that did not take effect.
                var errors = new List<string>();
                if (attemptedTracking)
                    try { setTracking(false); } catch (Exception error) { errors.Add(error.Message); }
                if (changeDelay)
                    try { setDelay(previousDelay); } catch (Exception error) { errors.Add(error.Message); }
                if (errors.Count != 0)
                    throw new InvalidOperationException(failure.Message + " Restoring the Windows hover settings also failed: "
                        + string.Join(" ", errors), failure);
                throw;
            }
        }

    }
}
