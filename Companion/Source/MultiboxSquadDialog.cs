using System;
using System.Drawing;
using System.Windows.Forms;

namespace Offhand.Companion
{
    internal sealed class MultiboxSquadDialog : Form
    {
        private readonly Panel scroll;
        private readonly TextBox nameBox;
        private readonly TextBox[] characterBoxes;
        private readonly Label validation;

        internal string SquadName { get; private set; }
        internal string[] Characters { get; private set; }
        internal Func<string, bool> NameTaken { get; set; }

        internal MultiboxSquadDialog(string name, string[] characters, bool saveAs)
        {
            if (characters == null) throw new ArgumentNullException("characters");
            if (characters.Length < 1 || characters.Length > 10) throw new ArgumentOutOfRangeException("characters");

            Text = saveAs ? "Save squad as" : "Edit squad";
            AutoScaleDimensions = new SizeF(96, 96);
            AutoScaleMode = AutoScaleMode.Dpi;
            Font = new Font("Segoe UI", 9);
            ClientSize = new Size(448, 210 + 32 * characters.Length);
            MinimumSize = new Size(320, 225);
            StartPosition = FormStartPosition.CenterParent;
            ShowInTaskbar = false;
            MinimizeBox = MaximizeBox = false;

            scroll = new Panel { Dock = DockStyle.Fill, AutoScroll = true, TabIndex = 0 };
            var fields = new TableLayoutPanel {
                ColumnCount = 2, RowCount = 4 + characters.Length, Dock = DockStyle.Top,
                AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Padding = new Padding(16, 12, 16, 8)
            };
            fields.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 34));
            fields.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            scroll.Controls.Add(fields);
            var bold = new Font(Font, FontStyle.Bold);
            var nameLabel = new Label { Text = "Squad name", AutoSize = true, Font = bold };
            nameBox = Entry("Squad name", name, 0);
            var orderLabel = new Label { Text = "Character launch order", AutoSize = true,
                Font = bold, Margin = new Padding(3, 10, 3, 2) };
            var hint = new Label { AutoSize = true, Dock = DockStyle.Fill, Margin = new Padding(3, 0, 3, 6),
                Text = "Enter names in the order you start the WoW clients. Drag tiles on the map to change window positions." };
            int row = 0;
            foreach (Control control in new Control[] { nameLabel, nameBox, orderLabel, hint }) {
                fields.Controls.Add(control, 0, row++);
                fields.SetColumnSpan(control, 2);
            }

            characterBoxes = new TextBox[characters.Length];
            var numbers = new Label[characters.Length];
            for (int i = 0; i < characters.Length; i++) {
                int position = i + 1;
                numbers[i] = new Label { Text = position.ToString(), TextAlign = ContentAlignment.MiddleCenter,
                    Dock = DockStyle.Fill, Margin = new Padding(3, 4, 4, 4), Font = bold };
                characterBoxes[i] = Entry("Character " + position, characters[i], position);
                fields.Controls.Add(numbers[i], 0, row);
                fields.Controls.Add(characterBoxes[i], 1, row++);
            }

            var footer = new Panel { Dock = DockStyle.Bottom, AutoSize = true, TabIndex = 1, Padding = new Padding(16, 4, 16, 10) };
            validation = new Label { AccessibleName = "Squad validation", Dock = DockStyle.Top, AutoSize = true,
                Visible = false, Margin = new Padding(16, 0, 16, 4) };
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
            for (int i = 0; i < numbers.Length; i++) numbers[i].ForeColor = MultiboxMonitorMap.SlotColor(i + 1);
            foreach (Control field in fields.Controls)
                field.BackColor = field is TextBox ? Color.FromArgb(26, 42, 63) : Color.Transparent;
        }

        private TextBox Entry(string caption, string value, int order)
        {
            var box = new TextBox { AccessibleName = caption, Text = value ?? "", Dock = DockStyle.Top,
                TabIndex = order, Margin = new Padding(3, 4, 3, 4) };
            box.TextChanged += (sender, args) => validation.Visible = false;
            return box;
        }

        private bool CheckEntry(TextBox box, out string value)
        {
            value = box.Text.Trim();
            if (CharacterNames.IsLabel(value, CharacterNames.MaximumNameLength)) return true;
            validation.Text = box.AccessibleName + " must be a single line of 1–" + CharacterNames.MaximumNameLength + " characters.";
            validation.Visible = true;
            box.Focus();
            scroll.ScrollControlIntoView(box);
            box.SelectAll();
            return false;
        }

        private void SaveSquad()
        {
            string name;
            if (!CheckEntry(nameBox, out name)) return;
            if (NameTaken != null && NameTaken(name)) {
                validation.Text = "That name is already in use. Choose another squad name.";
                validation.Visible = true;
                nameBox.Focus();
                scroll.ScrollControlIntoView(nameBox);
                nameBox.SelectAll();
                return;
            }
            var characters = new string[characterBoxes.Length];
            for (int i = 0; i < characters.Length; i++)
                if (!CheckEntry(characterBoxes[i], out characters[i])) return;

            SquadName = name;
            Characters = characters;
            DialogResult = DialogResult.OK;
        }
    }
}
