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
            internal Color ClassColor;
            internal bool IsOffhand;
        }

        internal sealed class MapItem
        {
            internal int MonitorIndex;
            internal Slot Slot;
            internal Rectangle Area;
            internal Rectangle Header;
            internal string Title;
            internal string Detail;
            internal bool Reserved;

            // Use the display's actual drawing transform for editing, including
            // the caption inset of a display stacked beneath another one.
            internal PointF Origin;
            internal float Scale;

            internal Rectangle ToMap(Rectangle bounds)
            {
                var placed = DisplayPreview.Place(bounds, Scale, Origin);
                return Rectangle.FromLTRB((int)Math.Round(placed.Left), (int)Math.Round(placed.Top),
                    (int)Math.Round(placed.Right), (int)Math.Round(placed.Bottom));
            }

            internal Point ToDesktop(Point point)
            {
                return new Point((int)Math.Round((point.X - Origin.X) / Scale),
                    (int)Math.Round((point.Y - Origin.Y) / Scale));
            }
        }

        private sealed class Drag
        {
            internal Slot Source;
            internal Point Start, GrabOffset;
            internal bool Resize, Left, Top, Active;
            internal MapItem Destination, SwapTarget;
            internal Rectangle Preview;
            internal int GuideX, GuideY;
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
        private Drag drag;

        internal bool CoverTaskbar { get; set; }
        internal PlannerFit FitMode { get; set; }
        internal event Action<int> SlotSelected;
        internal event Action<int> MonitorSelected;
        internal event Action<int, int> SlotsSwapped;
        internal event Action<int, int, Rectangle> SlotMoved;

        internal MultiboxMonitorMap()
        {
            DoubleBuffered = true;
            SetStyle(ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            BackColor = Color.FromArgb(14, 17, 24);
            ForeColor = Color.FromArgb(233, 227, 211);
            AccessibleName = "Monitor layout";
            AccessibleDescription = "Drag a tile to position it, or onto the center of another tile to swap. Drag a corner to resize. Use the arrow keys to browse and Enter to choose.";
            CoverTaskbar = true;
            TabStop = true;
        }

        internal static Color SlotColor(int number)
        {
            return accents[(Math.Max(number, 1) - 1) % accents.Length];
        }

        internal void SetScene(IList<MonitorSelection.Display> currentDisplays, IList<Slot> currentSlots,
            int selectedNumber, int mainMonitorIndex)
        {
            // The dashboard refreshes even during a drag. A topology or client
            // change invalidates a preview, but an identical poll must not.
            if (drag != null && (!MonitorSelection.SameDisplays(displays, currentDisplays)
                || !SameSlots(currentSlots) || drag.Source.Number != selectedNumber)) CancelDrag();
            displays = currentDisplays;
            slots = currentSlots;
            this.selectedNumber = selectedNumber;
            mainMonitor = mainMonitorIndex;
            UpdateItems();
        }

        private bool SameSlots(IList<Slot> next)
        {
            if (next == null || slots.Count != next.Count) return false;
            for (int i = 0; i < slots.Count; i++) {
                Slot a = slots[i], b = next[i];
                if (a == null || b == null || a.Number != b.Number || a.MonitorIndex != b.MonitorIndex
                    || a.ClassColor != b.ClassColor || a.IsOffhand != b.IsOffhand || a.Bounds != b.Bounds || a.Label != b.Label) return false;
            }
            return true;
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
            // A top display should not shrink only the middle client of an
            // otherwise flush row. Give a shared caption strip to the row
            // whenever there is a clean horizontal split through the desktop.
            var rows = new List<int>();
            foreach (var lower in bounds) {
                if (!rows.Contains(lower.Top) && bounds.Exists(r => r.Bottom == lower.Top
                    && r.Left < lower.Right && r.Right > lower.Left)
                    && !bounds.Exists(r => r.Top < lower.Top && r.Bottom > lower.Top))
                    rows.Add(lower.Top);
            }
            if (canvas.Height < (rows.Count + 1) * captionHeight * 2) rows.Clear();
            var mapSize = new Size(canvas.Width, Math.Max(0, canvas.Height - (rows.Count + 1) * captionHeight));
            float scale = DisplayPreview.Fit(bounds, mapSize, Math.Max(3, lineHeight / 2), out origin);
            if (scale <= 0) return result;
            origin.Y += captionHeight;
            var monitors = new Dictionary<Rectangle, Rectangle>();
            foreach (var rect in bounds) {
                var placed = Rectangle.Round(DisplayPreview.Place(rect, scale, origin));
                foreach (int top in rows)
                    if (rect.Top >= top) placed.Offset(0, captionHeight);
                placed.Inflate(-1, -1);
                monitors[rect] = placed;
            }

            for (int i = 0; i < displays.Count; ++i)
            {
                var display = displays[i];
                if (display == null || display.Bounds.Width <= 0 || display.Bounds.Height <= 0) continue;
                Rectangle monitor = monitors[display.Bounds];
                if (monitor.Width < 2 || monitor.Height < 2) continue;
                var header = new Rectangle(monitor.X, monitor.Y - captionHeight, monitor.Width, captionHeight);
                bool inside = false;
                foreach (var other in bounds) {
                    if (other != display.Bounds && monitors[other].IntersectsWith(header)) {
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
                screen.Scale = DisplayPreview.Fit(new[] { display.Bounds }, content.Size, 0, out screen.Origin);
                screen.Origin.X += content.X;
                screen.Origin.Y += content.Y;

                foreach (var slot in slots)
                {
                    if (slot == null || (!slot.IsOffhand && slot.Number < 1) || slot.MonitorIndex != i) continue;
                    if (slot.IsOffhand) screen.Reserved = true;
                    Rectangle visible = Rectangle.Intersect(slot.Bounds, display.Bounds);
                    if (visible.Width <= 0 || visible.Height <= 0) continue;
                    Rectangle box = screen.ToMap(visible);
                    if (box.Width < 1 || box.Height < 1) continue;
                    string label = slot.Label ?? "";
                    string detail = slot.IsOffhand ? "Offhand span" : "Slot " + slot.Number;
                    result.Add(new MapItem { MonitorIndex = i, Slot = slot, Area = box, Title = label, Reserved = slot.IsOffhand,
                        Detail = detail + (label.Length == 0 ? "" : " · " + label) + " · " + name + " · " + Dimensions(slot.Bounds) });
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
                MapItem selected = null;
                foreach (var item in items) {
                    if (item.Slot == null) DrawMonitor(e.Graphics, item, bold);
                    else if (!item.Reserved && item.Slot.Number == selectedNumber) selected = item;
                    else DrawSlot(e.Graphics, item, bold);
                }
                if (selected != null) DrawSlot(e.Graphics, selected, bold);
                if (drag != null && drag.Active) {
                    DrawDrag(e.Graphics, bold);
                    return;
                }
            }
            if (Focused && ShowFocusCues) {
                var item = items[keyboardItem];
                var focus = item.Slot == null ? item.Header : item.Area;
                focus.Inflate(-2, -2);
                if (focus.Width > 0 && focus.Height > 0)
                    ControlPaint.DrawFocusRectangle(e.Graphics, focus, Color.White, BackColor);
            }
        }

        private void DrawDrag(Graphics graphics, Font bold)
        {
            var screen = drag.Destination;
            string action = "Drop on an available monitor";
            if (screen != null) {
                var target = drag.SwapTarget;
                Rectangle box = target == null ? screen.ToMap(drag.Preview) : target.Area;
                action = target != null ? "Swap " + drag.Source.Number + " ↔ " + target.Slot.Number :
                    (drag.Resize ? "Resize " : "Move ") + drag.Source.Number + "   ·   " + Dimensions(drag.Preview);
                using (var fill = new SolidBrush(Color.FromArgb(95, gold)))
                using (var edge = new Pen(gold, 2)) {
                    graphics.FillRectangle(fill, box);
                    graphics.DrawRectangle(edge, box);
                }
                if (target == null) {
                    using (var seam = new Pen(Color.FromArgb(134, 244, 202)) { DashStyle = DashStyle.Dash }) {
                        if (drag.GuideX >= 0) graphics.DrawLine(seam, drag.GuideX, screen.Area.Top, drag.GuideX, screen.Area.Bottom);
                        if (drag.GuideY >= 0) graphics.DrawLine(seam, screen.Area.Left, drag.GuideY, screen.Area.Right, drag.GuideY);
                    }
                }
            }
            int width = Math.Min(Width, TextRenderer.MeasureText(graphics, action, bold).Width + 18);
            var status = new Rectangle((Width - width) / 2, Height - Font.Height - 8, width, Font.Height + 8);
            using (var fill = new SolidBrush(Color.FromArgb(9, 14, 23))) graphics.FillRectangle(fill, status);
            TextRenderer.DrawText(graphics, action, bold, status, gold, TextFlags | TextFormatFlags.HorizontalCenter);
        }

        private void DrawMonitor(Graphics graphics, MapItem item, Font bold)
        {
            var box = item.Area;
            using (var fill = new SolidBrush(Color.FromArgb(23, 29, 42)))
            using (var edge = new Pen(Color.FromArgb(104, 93, 73))) {
                graphics.FillRectangle(fill, box);
                graphics.DrawRectangle(edge, box.X, box.Y, box.Width - 1, box.Height - 1);
            }
            if (box.Width >= 6 * Font.Height && box.Height >= Font.Height * 2 &&
                !items.Exists(tile => tile.MonitorIndex == item.MonitorIndex && tile.Slot != null))
                TextRenderer.DrawText(graphics, "Drop here", Font, box, Color.FromArgb(151, 165, 185),
                    TextFlags | TextFormatFlags.HorizontalCenter);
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
            bool selected = !item.Reserved && item.Slot.Number == selectedNumber;
            Color accent = !item.Slot.ClassColor.IsEmpty ? item.Slot.ClassColor :
                item.Reserved ? gold : SlotColor(item.Slot.Number);
            Color titleColor = item.Slot.ClassColor.IsEmpty ? ForeColor : SquadClasses.TextColor(accent);
            int opacity = selected ? 196 : 255;
            using (var fill = new LinearGradientBrush(box, Color.FromArgb(opacity, 43, 56, 80),
                Color.FromArgb(opacity, 21, 28, 43), 90f))
            using (var stripe = new SolidBrush(accent))
            using (var frame = new Pen(selected || item.Reserved ? gold : Color.FromArgb(92, 102, 120))) {
                graphics.FillRectangle(fill, box);
                graphics.FillRectangle(stripe, box.X, box.Y, box.Width, Math.Min(3, box.Height));
                if (item.Reserved) frame.DashStyle = DashStyle.Dash;
                graphics.DrawRectangle(frame, box.X, box.Y, box.Width - 1, box.Height - 1);
            }
            if (box.Width < 6 || box.Height < 6) return;
            var centered = TextFlags | TextFormatFlags.HorizontalCenter;
            if (item.Reserved) {
                TextRenderer.DrawText(graphics, item.Title.Length == 0 ? "Offhand" : item.Title, bold, box, SquadClasses.TextColor(accent), centered);
                return;
            }
            int corner = CornerSize(box);
            if (selected && corner >= 3) {
                using (var grip = new SolidBrush(gold)) {
                    graphics.FillRectangle(grip, box.Left, box.Top, corner, corner);
                    graphics.FillRectangle(grip, box.Right - corner, box.Top, corner, corner);
                    graphics.FillRectangle(grip, box.Left, box.Bottom - corner, corner, corner);
                    graphics.FillRectangle(grip, box.Right - corner, box.Bottom - corner, corner, corner);
                }
            }
            bool detail = item.Title.Length > 0 && item.Title != "Slot " + item.Slot.Number &&
                box.Height >= Font.Height * 2 + 8 && box.Width >= Font.Height * 2;
            string size = Dimensions(item.Slot.Bounds);
            bool dimensions = box.Height >= Font.Height * 3 + 17 && box.Width >=
                TextRenderer.MeasureText(graphics, size, Font, Size.Empty, TextFlags).Width + 8;
            int textHeight = (detail ? Font.Height + 4 : 0) + (dimensions ? Font.Height + 1 : 0);
            int diameter = Math.Min(Font.Height * 3, Math.Min(box.Width - 6, box.Height - textHeight - 8));
            string number = item.Slot.Number.ToString();
            if (diameter < Font.Height + 4) {
                if (detail) {
                    var caption = new Rectangle(box.Left + 2, box.Top + box.Height / 2, box.Width - 4, Font.Height + 2);
                    TextRenderer.DrawText(graphics, item.Title, Font, caption, titleColor, centered);
                    box.Height /= 2;
                    box.Y += 2;
                }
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
                TextRenderer.DrawText(graphics, item.Title, bold, label, titleColor, centered);
            }
            if (dimensions) {
                var label = new Rectangle(box.Left + 2, badge.Bottom + textHeight - Font.Height, box.Width - 4, Font.Height);
                TextRenderer.DrawText(graphics, size, Font, label, Color.FromArgb(182, 198, 219), centered);
            }
        }

        protected override void OnResize(EventArgs e) { base.OnResize(e); CancelDrag(); UpdateItems(); }
        protected override void OnFontChanged(EventArgs e) { base.OnFontChanged(e); CancelDrag(); UpdateItems(); }

        private int CornerSize(Rectangle area)
        {
            return Math.Min(Math.Max(6, Font.Height / 2), Math.Min(area.Width, area.Height) / 3);
        }

        private bool OnCorner(MapItem item, Point point)
        {
            if (item.Slot == null || item.Reserved || item.Slot.Number != selectedNumber) return false;
            Rectangle area = item.Area;
            int edge = CornerSize(area);
            return edge >= 3 && (point.X < area.Left + edge || point.X >= area.Right - edge)
                && (point.Y < area.Top + edge || point.Y >= area.Bottom - edge);
        }

        private static bool InMiddle(Rectangle area, Point point)
        {
            area.Inflate(-area.Width / 4, -area.Height / 4);
            return area.Contains(point);
        }

        private static string Dimensions(Rectangle bounds)
        {
            return bounds.Width + " × " + bounds.Height;
        }

        private static Cursor CornerCursor(Rectangle area, Point point)
        {
            bool left = point.X < area.Left + area.Width / 2;
            bool top = point.Y < area.Top + area.Height / 2;
            return left == top ? Cursors.SizeNWSE : Cursors.SizeNESW;
        }

        private int Pick(Point point)
        {
            // A slot selected in the squad can still be grabbed if another
            // window partially or completely covers it.
            int selected = items.FindIndex(item => item.Slot != null && item.Slot.Number == selectedNumber
                && item.Area.Contains(point));
            return selected >= 0 ? selected : Hit(items, point);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            CancelDrag();
            if (e.Button != MouseButtons.Left) return;
            Focus();
            int index = Pick(e.Location);
            if (index < 0 || items[index].Reserved) return;
            var item = items[index];
            bool resize = OnCorner(item, e.Location);
            Choose(index);
            if (item.Slot == null) return;
            var display = items.Find(m => m.Slot == null && m.MonitorIndex == item.MonitorIndex);
            if (display == null || display.Reserved || display.Scale <= 0) return;
            var cursor = display.ToDesktop(e.Location);
            drag = new Drag {
                Source = item.Slot, Start = e.Location, Resize = resize,
                GrabOffset = new Point(cursor.X - item.Slot.Bounds.X, cursor.Y - item.Slot.Bounds.Y),
                Left = e.X < item.Area.Left + item.Area.Width / 2, Top = e.Y < item.Area.Top + item.Area.Height / 2
            };
            Capture = true;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (drag != null) {
                UpdateDrag(e.Location);
                return;
            }
            int i = Pick(e.Location);
            string tip = i < 0 ? "" : items[i].Detail;
            if (hint.GetToolTip(this) != tip) hint.SetToolTip(this, tip);
            if (i < 0 || items[i].Reserved) Cursor = Cursors.Default;
            else if (OnCorner(items[i], e.Location)) Cursor = CornerCursor(items[i].Area, e.Location);
            else Cursor = items[i].Slot == null ? Cursors.Hand : Cursors.SizeAll;
        }

        private void UpdateDrag(Point point)
        {
            if (!drag.Active) {
                var slop = SystemInformation.DragSize;
                if (Math.Abs(point.X - drag.Start.X) <= slop.Width / 2 &&
                    Math.Abs(point.Y - drag.Start.Y) <= slop.Height / 2) return;
                drag.Active = true;
                hint.SetToolTip(this, "");
            }

            // Resizing stays on the original monitor and clamps at its edges.
            // Moving onto an unoccupied screen uses that screen's own scale.
            drag.Destination = items.Find(item => item.Slot == null && !item.Reserved && item.Scale > 0 &&
                (drag.Resize ? item.MonitorIndex == drag.Source.MonitorIndex :
                    item.Area.Contains(point) || item.Header.Contains(point)));
            drag.SwapTarget = null;
            var screen = drag.Destination;
            if (screen == null) {
                Cursor = Cursors.No;
                Invalidate();
                return;
            }
            Cursor = drag.Resize ? (drag.Left == drag.Top ? Cursors.SizeNWSE : Cursors.SizeNESW) : Cursors.SizeAll;
            if (!drag.Resize)
                drag.SwapTarget = items.FindLast(item => item.Slot != null && !item.Reserved &&
                    item.MonitorIndex == screen.MonitorIndex && item.Slot.Number != drag.Source.Number &&
                    InMiddle(item.Area, point));

            if (drag.SwapTarget == null) PreviewPlacement(screen, point);
            Invalidate();
        }

        private void PreviewPlacement(MapItem screen, Point point)
        {
            int index = screen.MonitorIndex;
            Rectangle area = CoverTaskbar ? displays[index].Bounds : displays[index].WorkArea;
            var neighbors = new List<Rectangle>();
            foreach (var slot in slots)
                if (slot != null && slot.MonitorIndex == index && slot.Number != drag.Source.Number)
                    neighbors.Add(slot.Bounds);
            int threshold = Math.Max(1, (int)Math.Round(10 / screen.Scale));
            Rectangle source = drag.Source.Bounds;
            Point cursor = screen.ToDesktop(point);
            if (drag.Resize) {
                Point start = screen.ToDesktop(drag.Start);
                int dx = cursor.X - start.X, dy = cursor.Y - start.Y;
                Rectangle proposed = Rectangle.FromLTRB(
                    drag.Left ? Math.Min(source.Left + dx, source.Right - 1) : source.Left,
                    drag.Top ? Math.Min(source.Top + dy, source.Bottom - 1) : source.Top,
                    drag.Left ? source.Right : Math.Max(source.Right + dx, source.Left + 1),
                    drag.Top ? source.Bottom : Math.Max(source.Bottom + dy, source.Top + 1));
                drag.Preview = MultiboxGeometry.Resize(proposed, area, neighbors, threshold, FitMode, drag.Left, drag.Top);
            }
            else {
                var proposed = new Rectangle(cursor.X - drag.GrabOffset.X, cursor.Y - drag.GrabOffset.Y, source.Width, source.Height);
                drag.Preview = MultiboxGeometry.Move(proposed, area, neighbors, threshold, FitMode);
            }

            // Mark exact seams in physical pixels, not coincidental rounding
            // matches on the much smaller preview.
            drag.GuideX = drag.GuideY = -1;
            neighbors.Add(area);
            Rectangle preview = drag.Preview;
            Rectangle box = screen.ToMap(preview);
            foreach (var other in neighbors) {
                if (preview.Left == other.Left || preview.Left == other.Right) drag.GuideX = box.Left;
                if (preview.Right == other.Left || preview.Right == other.Right) drag.GuideX = box.Right;
                if (preview.Top == other.Top || preview.Top == other.Bottom) drag.GuideY = box.Top;
                if (preview.Bottom == other.Top || preview.Bottom == other.Bottom) drag.GuideY = box.Bottom;
            }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (e.Button != MouseButtons.Left || drag == null) return;
            UpdateDrag(e.Location);
            Drag edit = drag;
            CancelDrag();
            if (edit.Destination == null || !ClientRectangle.Contains(e.Location)) return;
            if (edit.SwapTarget != null) {
                var swap = SlotsSwapped;
                if (swap != null) swap(edit.Source.Number, edit.SwapTarget.Slot.Number);
            }
            else if (edit.Preview.Width > 0 && edit.Preview.Height > 0) {
                var move = SlotMoved;
                if (move != null) move(edit.Source.Number, edit.Destination.MonitorIndex, edit.Preview);
            }
        }

        private void CancelDrag()
        {
            if (drag == null) return;
            drag = null;
            Capture = false;
            Cursor = Cursors.Default;
            Invalidate();
        }

        protected override void OnMouseCaptureChanged(EventArgs e)
        {
            base.OnMouseCaptureChanged(e);
            if (!Capture) CancelDrag();
        }

        private void Choose(int i)
        {
            if (i < 0 || i >= items.Count || items[i].Reserved) return;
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

        protected override bool IsInputKey(Keys keyData)
        {
            var key = keyData & Keys.KeyCode;
            return (key == Keys.Escape && drag != null) || key == Keys.Left || key == Keys.Right || key == Keys.Up || key == Keys.Down ||
                base.IsInputKey(keyData);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (items.Count == 0) return;
            switch (e.KeyCode) {
                case Keys.Escape:
                    if (drag == null) return;
                    CancelDrag();
                    break;
                case Keys.Right: case Keys.Down: keyboardItem = (keyboardItem + 1) % items.Count; break;
                case Keys.Left: case Keys.Up: keyboardItem = (keyboardItem + items.Count - 1) % items.Count; break;
                case Keys.Enter: case Keys.Space: Choose(keyboardItem); break;
                default: return;
            }
            e.SuppressKeyPress = true;
            Invalidate();
        }

        protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
        protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); CancelDrag(); Invalidate(); }
        protected override void Dispose(bool disposing)
        {
            if (disposing) hint.Dispose();
            base.Dispose(disposing);
        }
    }
}
