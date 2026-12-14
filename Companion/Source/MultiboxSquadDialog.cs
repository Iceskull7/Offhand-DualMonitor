using System;
using System.Drawing;
using System.Windows.Forms;

namespace Offhand.Companion
{
    internal sealed class MultiboxSquadDialog : Form
    {
        private readonly Panel scroll;
        private readonly TextBox nameBox;
        private readonly ComboBox[] classBoxes;
        private readonly Label validation;

        internal string SquadName { get; private set; }
        internal string[] Classes { get; private set; }
        internal Func<string, bool> NameTaken { get; set; }

        internal MultiboxSquadDialog(string name, string[] classes, bool saveAs)
        {
            if (classes == null) throw new ArgumentNullException("classes");
            if (classes.Length < 1 || classes.Length > 10) throw new ArgumentOutOfRangeException("classes");

            Text = saveAs ? "Save squad as" : "Edit squad";
            AutoScaleDimensions = new SizeF(96, 96);
            AutoScaleMode = AutoScaleMode.Dpi;
            Font = new Font("Segoe UI", 9);
            ClientSize = new Size(448, 210 + 36 * classes.Length);
            MinimumSize = new Size(320, 225);
            StartPosition = FormStartPosition.CenterParent;
            ShowInTaskbar = false;
            MinimizeBox = MaximizeBox = false;

            scroll = new Panel { Dock = DockStyle.Fill, AutoScroll = true, TabIndex = 0 };
            var fields = new TableLayoutPanel {
                ColumnCount = 2, RowCount = 4 + classes.Length, Dock = DockStyle.Top,
                AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Padding = new Padding(16, 12, 16, 8)
            };
            fields.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 34));
            fields.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            scroll.Controls.Add(fields);
            var bold = new Font(Font, FontStyle.Bold);
            var nameLabel = new Label { Text = "Squad name", AutoSize = true, Font = bold };
            nameBox = new TextBox { AccessibleName = "Squad name", Text = name ?? "", Dock = DockStyle.Top,
                TabIndex = 0, Margin = new Padding(3, 4, 3, 4) };
            var orderLabel = new Label { Text = "Class launch order", AutoSize = true,
                Font = bold, Margin = new Padding(3, 10, 3, 2) };
            var hint = new Label { AutoSize = true, Dock = DockStyle.Fill, Margin = new Padding(3, 0, 3, 6),
                Text = "Choose a class for each WoW client in launch order. Drag tiles on the map to change window positions." };
            int row = 0;
            foreach (Control control in new Control[] { nameLabel, nameBox, orderLabel, hint }) {
                fields.Controls.Add(control, 0, row++);
                fields.SetColumnSpan(control, 2);
            }

            var footer = new Panel { Dock = DockStyle.Bottom, AutoSize = true, TabIndex = 1, Padding = new Padding(16, 4, 16, 10) };
            validation = new Label { AccessibleName = "Squad validation", Dock = DockStyle.Top, AutoSize = true,
                Visible = false, Margin = new Padding(16, 0, 16, 4) };
            nameBox.TextChanged += (sender, args) => validation.Visible = false;
            var actions = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, FlowDirection = FlowDirection.RightToLeft };
            var cancel = new Button { Text = "Cancel", DialogResult = DialogResult.Cancel, AutoSize = true, TabIndex = 1 };
            var save = new Button { Text = saveAs ? "Save squad" : "Save changes", AutoSize = true, TabIndex = 0 };
            save.Click += (sender, args) => SaveSquad();
            actions.Controls.AddRange(new Control[] { cancel, save });
            footer.Controls.Add(validation);
            footer.Controls.Add(actions);
            Controls.Add(scroll);
            Controls.Add(footer);
            AcceptButton = save;
            CancelButton = cancel;
            CompanionUi.Apply(this);
            fields.BackColor = Color.FromArgb(18, 30, 48);
            nameLabel.ForeColor = orderLabel.ForeColor = CompanionUi.Gold;
            hint.ForeColor = Color.FromArgb(169, 185, 204);
            validation.ForeColor = CompanionUi.Warning;
            foreach (Control field in fields.Controls)
                field.BackColor = field is TextBox ? Color.FromArgb(26, 42, 63) : Color.Transparent;

            // Add the class pickers after the theme has installed its generic
            // combo renderer. Their rows use the individual class colors.
            classBoxes = new ComboBox[classes.Length];
            for (int i = 0; i < classes.Length; i++) {
                var number = new Label { Text = (i + 1).ToString(), TextAlign = ContentAlignment.MiddleCenter,
                    Dock = DockStyle.Fill, Margin = new Padding(3, 4, 4, 4), Font = bold, BackColor = Color.Transparent };
                classBoxes[i] = ClassPicker(i, classes[i], number);
                fields.Controls.Add(number, 0, row);
                fields.Controls.Add(classBoxes[i], 1, row++);
            }
        }

        private ComboBox ClassPicker(int index, string saved, Label number)
        {
            var box = new ComboBox { AccessibleName = "Class " + (index + 1), TabIndex = index + 1,
                Dock = DockStyle.Top, Margin = new Padding(3, 4, 3, 4), FlatStyle = FlatStyle.Flat,
                DropDownStyle = ComboBoxStyle.DropDownList, DrawMode = DrawMode.OwnerDrawFixed,
                BackColor = Color.FromArgb(26, 42, 63), MaxDropDownItems = SquadClasses.Names.Length };
            box.ItemHeight = Math.Max(20, box.Font.Height + 6);
            box.FontChanged += (sender, args) => box.ItemHeight = Math.Max(20, box.Font.Height + 6);
            box.DrawItem += DrawClass;
            box.SelectedIndexChanged += (sender, args) => {
                var color = SquadClasses.ColorFor(box.Text);
                number.ForeColor = box.ForeColor = color.IsEmpty ? CompanionUi.Muted : color;
                validation.Visible = false;
            };

            string choice = string.IsNullOrWhiteSpace(saved) ? SquadClasses.Default(index) : saved;
            // Keep the old label visible for migration. It cannot tell us a class.
            if (SquadClasses.ColorFor(choice).IsEmpty) {
                choice = "Choose class · " + saved;
                box.Items.Add(choice);
            }
            box.Items.AddRange(SquadClasses.Names);
            box.SelectedItem = choice;
            return box;
        }

        private static void DrawClass(object sender, DrawItemEventArgs e)
        {
            var box = (ComboBox)sender;
            bool selected = (e.State & DrawItemState.Selected) != 0;
            using (var fill = new SolidBrush(selected ? Color.FromArgb(48, 65, 92) : box.BackColor))
                e.Graphics.FillRectangle(fill, e.Bounds);
            if (e.Index < 0 || e.Index >= box.Items.Count) return;
            string label = (string)box.Items[e.Index];
            Color color = SquadClasses.ColorFor(label);
            if (color.IsEmpty) color = CompanionUi.Muted;
            int edge = Math.Max(4, e.Bounds.Height / 2);
            var text = Rectangle.Inflate(e.Bounds, -edge / 2, 0);
            using (var swatch = new SolidBrush(color))
                e.Graphics.FillRectangle(swatch, text.X, text.Y + (text.Height - edge) / 2, edge, edge);
            text.X += edge * 2;
            text.Width = Math.Max(0, text.Width - edge * 2);
            TextRenderer.DrawText(e.Graphics, label, box.Font, text, SquadClasses.TextColor(color), TextFormatFlags.VerticalCenter |
                TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            if ((e.State & DrawItemState.Focus) != 0) e.DrawFocusRectangle();
        }

        private void InvalidEntry(Control field, string message)
        {
            validation.Text = message;
            validation.Visible = true;
            field.Focus();
            scroll.ScrollControlIntoView(field);
            if (field == nameBox) nameBox.SelectAll();
        }

        private void SaveSquad()
        {
            string name = nameBox.Text.Trim();
            if (!CharacterNames.IsLabel(name, CharacterNames.MaximumNameLength)) {
                InvalidEntry(nameBox, "Squad name must be a single line of 1–" + CharacterNames.MaximumNameLength + " characters.");
                return;
            }
            if (NameTaken != null && NameTaken(name)) {
                InvalidEntry(nameBox, "That name is already in use. Choose another squad name.");
                return;
            }
            var classes = new string[classBoxes.Length];
            for (int i = 0; i < classes.Length; i++) {
                classes[i] = classBoxes[i].SelectedItem as string;
                if (classes[i] == null || SquadClasses.ColorFor(classes[i]).IsEmpty) {
                    InvalidEntry(classBoxes[i], "Choose a class for client " + (i + 1) + ".");
                    return;
                }
            }

            SquadName = name;
            Classes = classes;
            DialogResult = DialogResult.OK;
        }
    }
}
