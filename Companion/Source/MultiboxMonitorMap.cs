using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace Offhand.Companion
{
    internal sealed class MultiboxMonitorMap : Control
    {
        internal sealed class Slot
        {
            internal int Number;
            internal int MonitorIndex;
            internal Rectangle Bounds;
            internal string Label;
        }

        internal sealed class MapItem
        {
            internal int MonitorIndex;
            internal Slot Slot;
            internal Rectangle Area;
            internal Rectangle Header;
            internal string Title;
            internal string Detail;
        }

        private static readonly Color[] accents = {
            Color.FromArgb(224, 179, 84), Color.FromArgb(98, 182, 219), Color.FromArgb(163, 138, 220),
            Color.FromArgb(124, 191, 142), Color.FromArgb(223, 141, 108), Color.FromArgb(216, 144, 182),
            Color.FromArgb(122, 199, 193), Color.FromArgb(175, 192, 106), Color.FromArgb(128, 155, 227),
            Color.FromArgb(205, 164, 129)
        };
        private static readonly Color gold = Color.FromArgb(234, 195, 106);
        private const TextFormatFlags TextFlags = TextFormatFlags.NoPadding | TextFormatFlags.SingleLine |
            TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis;

        private IList<MonitorSelection.Display> displays;
        private IList<Slot> slots;
        private int selectedNumber;
        private int mainMonitor;
        private List<MapItem> items = new List<MapItem>();
        private int keyboardItem;
        private readonly ToolTip hint = new ToolTip();

        internal event Action<int> SlotSelected;
        internal event Action<int> MonitorSelected;

        internal MultiboxMonitorMap()
        {
            DoubleBuffered = true;
            SetStyle(ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            BackColor = Color.FromArgb(14, 17, 24);
            ForeColor = Color.FromArgb(233, 227, 211);
            AccessibleName = "Monitor layout";
            AccessibleDescription = "Select a slot, then select a monitor to assign it. Use the arrow keys to browse and Enter to choose.";
            TabStop = true;
        }

        internal static Color SlotColor(int number)
        {
            return accents[(Math.Max(number, 1) - 1) % accents.Length];
        }

        internal void SetScene(IList<MonitorSelection.Display> currentDisplays, IList<Slot> currentSlots,
            int selectedNumber, int mainMonitorIndex)
        {
            displays = currentDisplays;
            slots = currentSlots;
            this.selectedNumber = selectedNumber;
            mainMonitor = mainMonitorIndex;
            UpdateItems();
        }

        private void UpdateItems()
        {
            items = Project(displays, slots, mainMonitor, ClientSize, Font.Height);
            keyboardItem = Math.Max(0, Math.Min(items.Count - 1, keyboardItem));
            Invalidate();
        }

        internal static List<MapItem> Project(IList<MonitorSelection.Display> displays, IList<Slot> slots,
            int mainMonitorIndex, Size canvas, int lineHeight)
        {
            var result = new List<MapItem>();
            var bounds = new List<Rectangle>();
            if (displays == null) return result;
            foreach (var display in displays)
                if (display != null && display.Bounds.Width > 0 && display.Bounds.Height > 0)
                    bounds.Add(display.Bounds);

            PointF origin;
            int captionHeight = lineHeight + 4;
            var mapSize = new Size(canvas.Width, Math.Max(0, canvas.Height - captionHeight));
            float scale = DisplayPreview.Fit(bounds, mapSize, Math.Max(3, lineHeight / 2), out origin);
            if (scale <= 0) return result;
            origin.Y += captionHeight;

            for (int i = 0; i < displays.Count; ++i)
            {
                var display = displays[i];
                if (display == null || display.Bounds.Width <= 0 || display.Bounds.Height <= 0) continue;
                Rectangle monitor = Rectangle.Round(DisplayPreview.Place(display.Bounds, scale, origin));
                monitor.Inflate(-1, -1);
                if (monitor.Width < 2 || monitor.Height < 2) continue;
                var header = new Rectangle(monitor.X, monitor.Y - captionHeight, monitor.Width, captionHeight);
                bool inside = false;
                foreach (var other in bounds) {
                    if (other != display.Bounds && Rectangle.Round(DisplayPreview.Place(other, scale, origin)).IntersectsWith(header)) {
                        inside = true;
                        break;
                    }
                }
                if (inside) header = new Rectangle(monitor.X, monitor.Y, monitor.Width,
                    Math.Min(captionHeight, monitor.Height / 3));
                string name = "Display " + (i + 1);
                string role = display.Primary ? "Primary" : "";
                if (i == mainMonitorIndex) role = role.Length == 0 ? "Main" : role + " / Main";
                string title = role.Length == 0 ? name : name + " · " + role;
                var screen = new MapItem { MonitorIndex = i, Area = monitor, Title = title,
                    Header = header,
                    Detail = title + " · " + display.Bounds.Width + "×" + display.Bounds.Height };
                result.Add(screen);

                // Stacked monitors can leave no space for an external caption. Inset the
                // content on that screen so its caption remains clickable even when all slots are full.
                Rectangle content = Rectangle.FromLTRB(monitor.Left + 2, inside ? header.Bottom + 1 : monitor.Top + 2,
                    monitor.Right - 2, monitor.Bottom - 2);
                if (slots == null || content.Width < 1 || content.Height < 1) continue;
                PointF innerOrigin;
                float innerScale = DisplayPreview.Fit(new[] { display.Bounds }, content.Size, 0, out innerOrigin);
                innerOrigin.X += content.X;
                innerOrigin.Y += content.Y;

                foreach (var slot in slots)
                {
                    if (slot == null || slot.Number < 1 || slot.MonitorIndex != i) continue;
                    Rectangle visible = Rectangle.Intersect(slot.Bounds, display.Bounds);
                    if (visible.Width <= 0 || visible.Height <= 0) continue;
                    Rectangle box = Rectangle.Round(DisplayPreview.Place(visible, innerScale, innerOrigin));
                    if (box.Width < 1 || box.Height < 1) continue;
                    string label = slot.Label ?? "";
                    result.Add(new MapItem { MonitorIndex = i, Slot = slot, Area = box, Title = label,
                        Detail = "Slot " + slot.Number + (label.Length == 0 ? "" : " · " + label) + " · " + name });
                }
            }
            return result;
        }

        // Small overlays supplied after a larger window are drawn last and hit first.
        internal static int Hit(IList<MapItem> scene, Point location)
        {
            for (int i = scene.Count - 1; i >= 0; --i)
                if (scene[i].Area.Contains(location) || scene[i].Header.Contains(location)) return i;
            return -1;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            if (items.Count == 0) {
                TextRenderer.DrawText(e.Graphics, "No monitors found", Font, ClientRectangle, ForeColor,
                    TextFlags | TextFormatFlags.HorizontalCenter);
                return;
            }
            using (var bold = new Font(Font, FontStyle.Bold))
            {
                foreach (var item in items)
                    if (item.Slot == null) DrawMonitor(e.Graphics, item, bold);
                    else DrawSlot(e.Graphics, item, bold);
            }
            if (Focused && ShowFocusCues) {
                var item = items[keyboardItem];
                var focus = item.Slot == null ? item.Header : item.Area;
                focus.Inflate(-2, -2);
                if (focus.Width > 0 && focus.Height > 0)
                    ControlPaint.DrawFocusRectangle(e.Graphics, focus, Color.White, BackColor);
            }
        }

        private void DrawMonitor(Graphics graphics, MapItem item, Font bold)
        {
            var box = item.Area;
            using (var fill = new SolidBrush(Color.FromArgb(23, 29, 42)))
            using (var edge = new Pen(Color.FromArgb(104, 93, 73))) {
                graphics.FillRectangle(fill, box);
                graphics.DrawRectangle(edge, box.X, box.Y, box.Width - 1, box.Height - 1);
            }
            var header = item.Header;
            header.Inflate(-3, 0);
            if (header.Width <= 0 || header.Height <= 0) return;
            string title = item.Detail;
            if (TextRenderer.MeasureText(graphics, title, bold, Size.Empty, TextFlags).Width > header.Width)
                title = item.Title;
            if (TextRenderer.MeasureText(graphics, title, bold, Size.Empty, TextFlags).Width > header.Width)
                title = (item.MonitorIndex + 1) + (displays[item.MonitorIndex].Primary ? " · Primary" : "");
            if (TextRenderer.MeasureText(graphics, title, bold, Size.Empty, TextFlags).Width > header.Width)
                title = (item.MonitorIndex + 1).ToString();
            TextRenderer.DrawText(graphics, title, bold, header, gold, TextFlags);
        }

        private void DrawSlot(Graphics graphics, MapItem item, Font bold)
        {
            Rectangle box = item.Area;
            if (box.Width >= 8 && box.Height >= 8) box.Inflate(-1, -1);
            Color accent = SlotColor(item.Slot.Number);
            using (var fill = new LinearGradientBrush(box, Color.FromArgb(45, 54, 72),
                Color.FromArgb(25, 32, 46), 90f))
            using (var stripe = new SolidBrush(accent))
            using (var frame = new Pen(item.Slot.Number == selectedNumber ? gold : Color.FromArgb(92, 102, 120))) {
                graphics.FillRectangle(fill, box);
                graphics.FillRectangle(stripe, box.X, box.Y, box.Width, Math.Min(3, box.Height));
                graphics.DrawRectangle(frame, box.X, box.Y, box.Width - 1, box.Height - 1);
                if (item.Slot.Number == selectedNumber && box.Width > 5 && box.Height > 5)
                    graphics.DrawRectangle(frame, box.X + 1, box.Y + 1, box.Width - 3, box.Height - 3);
            }
            if (box.Width < 6 || box.Height < 6) return;
            bool detail = item.Title.Length > 0 && box.Height >= Font.Height * 3 && box.Width >= Font.Height * 2;
            int textHeight = detail ? Font.Height + 4 : 0;
            int diameter = Math.Min(Font.Height * 3, Math.Min(box.Width - 6, box.Height - textHeight - 8));
            var centered = TextFlags | TextFormatFlags.HorizontalCenter;
            string number = item.Slot.Number.ToString();
            if (diameter < Font.Height + 4) {
                TextRenderer.DrawText(graphics, number, bold, box, accent, centered);
                return;
            }

            var badge = new Rectangle(box.Left + (box.Width - diameter) / 2,
                box.Top + (box.Height - diameter - textHeight) / 2, diameter, diameter);
            var smoothing = graphics.SmoothingMode;
            graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using (var fill = new SolidBrush(Color.FromArgb(21, 25, 34)))
            using (var rim = new Pen(accent, diameter >= 28 ? 2 : 1)) {
                graphics.FillEllipse(fill, badge);
                graphics.DrawEllipse(rim, badge);
            }
            graphics.SmoothingMode = smoothing;
            using (var numeral = new Font(bold.FontFamily, diameter * 0.53f, FontStyle.Bold, GraphicsUnit.Pixel))
                TextRenderer.DrawText(graphics, number, numeral, badge, accent, centered);
            if (detail) {
                var label = new Rectangle(box.Left + 2, badge.Bottom + 3, box.Width - 4, Font.Height + 1);
                TextRenderer.DrawText(graphics, item.Title, Font, label, ForeColor, centered);
            }
        }

        protected override void OnResize(EventArgs e) { base.OnResize(e); UpdateItems(); }
        protected override void OnFontChanged(EventArgs e) { base.OnFontChanged(e); UpdateItems(); }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            int i = Hit(items, e.Location);
            string tip = i < 0 ? "" : items[i].Detail;
            if (hint.GetToolTip(this) != tip) hint.SetToolTip(this, tip);
            Cursor = i < 0 ? Cursors.Default : Cursors.Hand;
        }

        private void Choose(int i)
        {
            if (i < 0 || i >= items.Count) return;
            keyboardItem = i;
            var item = items[i];
            if (item.Slot == null) {
                var action = MonitorSelected;
                if (action != null) action(item.MonitorIndex);
            } else {
                var action = SlotSelected;
                if (action != null) action(item.Slot.Number);
            }
            Invalidate();
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button == MouseButtons.Left) { Focus(); Choose(Hit(items, e.Location)); }
        }

        protected override bool IsInputKey(Keys keyData)
        {
            var key = keyData & Keys.KeyCode;
            return key == Keys.Left || key == Keys.Right || key == Keys.Up || key == Keys.Down ||
                base.IsInputKey(keyData);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (items.Count == 0) return;
            switch (e.KeyCode) {
                case Keys.Right: case Keys.Down: keyboardItem = (keyboardItem + 1) % items.Count; break;
                case Keys.Left: case Keys.Up: keyboardItem = (keyboardItem + items.Count - 1) % items.Count; break;
                case Keys.Enter: case Keys.Space: Choose(keyboardItem); break;
                default: return;
            }
            e.SuppressKeyPress = true;
            Invalidate();
        }

        protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
        protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }
        protected override void Dispose(bool disposing)
        {
            if (disposing) hint.Dispose();
            base.Dispose(disposing);
        }
    }
}
