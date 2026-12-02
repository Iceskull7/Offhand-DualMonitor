using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace Offhand.Companion
{
    public partial class CompanionForm
    {
        internal static void FitCharacterDropDown(ComboBox picker)
        {
            int width = picker.Width;
            foreach (var item in picker.Items) {
                int textWidth = TextRenderer.MeasureText(picker.GetItemText(item), picker.Font).Width;
                width = Math.Max(width, textWidth + SystemInformation.VerticalScrollBarWidth + 12);
            }
            picker.DropDownWidth = Math.Min(width, Screen.FromControl(picker).WorkingArea.Width);
        }

        private Button CreateCharacterNamesButton(Func<WoWClientWindow> current)
        {
            var button = CreateButton("Character names…", 0, 0, 135, 28, cBtnBg, cText, cBorderDim);
            button.AccessibleName = "Edit character names";
            button.Anchor = AnchorStyles.Left;
            button.Margin = new Padding(6, 0, 0, 0);
            button.Click += (sender, args) => {
                SuspendUiPolling();
                try {
                    Func<List<WoWClientWindow>> scan = () => {
                        int processCount;
                        return DiscoverClients(out processCount);
                    };
                    using (var dialog = new CharacterNamesDialog(scan, CharacterRoster.Read, SetClientCharacterName, current()))
                        dialog.ShowDialog(this);
                }
                finally { ResumeUiPolling(); }
            };
            return button;
        }
    }

    internal sealed class CharacterNamesDialog : Form
    {
        private readonly Func<List<WoWClientWindow>> scan;
        private readonly Func<WoWClientWindow, List<string>> suggestions;
        private readonly Action<WoWClientWindow, string> save;
        private readonly ComboBox clientPicker, nameBox;
        private readonly Label status;
        private readonly Button saveButton, clearButton, pickButton;
        private readonly Timer pickTimer = new Timer { Interval = 5000 };
        private List<WoWClientWindow> armedClients;
        private WoWClientWindow target;
        private bool updating;

        internal CharacterNamesDialog(Func<List<WoWClientWindow>> scan,
            Func<WoWClientWindow, List<string>> suggestions, Action<WoWClientWindow, string> save, WoWClientWindow initial)
        {
            this.scan = scan;
            this.suggestions = suggestions;
            this.save = save;
            Text = "Character names";
            AutoScaleMode = AutoScaleMode.Dpi;
            Font = new Font("Segoe UI", 9);
            ClientSize = new Size(480, 340);
            MinimumSize = new Size(340, 270);
            StartPosition = FormStartPosition.CenterParent;
            ShowInTaskbar = false;
            MinimizeBox = MaximizeBox = false;

            var body = new Panel { Dock = DockStyle.Fill, AutoScroll = true };
            var table = new TableLayoutPanel { Dock = DockStyle.Top, ColumnCount = 1, AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink, Padding = new Padding(14), Margin = Padding.Empty };
            table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            body.Controls.Add(table);
            Controls.Add(body);

            AddRow(table, FieldLabel("Running WoW client"));
            var pickerRow = new TableLayoutPanel { Dock = DockStyle.Top, ColumnCount = 2, RowCount = 1, AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink, Padding = Padding.Empty, Margin = Padding.Empty };
            pickerRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            pickerRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            clientPicker = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Anchor = AnchorStyles.Left | AnchorStyles.Right,
                MaxDropDownItems = 12, AccessibleName = "Running WoW client" };
            pickButton = DialogButton("Pick in WoW");
            pickButton.Click += (sender, args) => ArmForegroundPick();
            pickerRow.Controls.Add(clientPicker, 0, 0);
            pickerRow.Controls.Add(pickButton, 1, 0);
            AddRow(table, pickerRow);
            AddRow(table, FieldLabel("Character name and realm"));
            nameBox = new ComboBox { DropDownStyle = ComboBoxStyle.DropDown, Dock = DockStyle.Top, MaxDropDownItems = 12,
                MaxLength = CharacterNames.MaximumNameLength,
                AccessibleName = "Character name and realm" };
            AddRow(table, nameBox);
            var help = new Label { Text = "Type a name or choose a character from this installation. If WoW shows a generic title, update the assigned name after switching characters.",
                AutoSize = true, Dock = DockStyle.Top, Margin = new Padding(3, 5, 3, 8), UseMnemonic = false };
            AddRow(table, help);

            var actions = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, Margin = Padding.Empty, WrapContents = true };
            saveButton = DialogButton("Save name");
            clearButton = DialogButton("Use window title");
            var close = DialogButton("Close");
            close.DialogResult = DialogResult.Cancel;
            actions.Controls.AddRange(new Control[] { saveButton, clearButton, close });
            AddRow(table, actions);
            status = new Label { Text = "", Dock = DockStyle.Top, AutoSize = true, UseMnemonic = false,
                AccessibleName = "Character name status", Margin = new Padding(3, 8, 3, 0) };
            AddRow(table, status);
            AcceptButton = saveButton;
            CancelButton = close;
            CompanionUi.Apply(this);

            clientPicker.SelectedIndexChanged += (sender, args) => {
                if (!updating) SelectTarget(clientPicker.SelectedItem as WoWClientWindow);
            };
            clientPicker.DropDown += (sender, args) => {
                ReloadTargets(target, true);
                CompanionForm.FitCharacterDropDown(clientPicker);
            };
            nameBox.TextChanged += (sender, args) => UpdateActions();
            saveButton.Click += (sender, args) => SaveName(false);
            clearButton.Click += (sender, args) => SaveName(true);
            pickTimer.Tick += (sender, args) => CompleteForegroundPick();
            var clients = scan();
            SetTargets(clients, initial ?? (clients.Count == 1 ? clients[0] : null), false);
        }

        private static Label FieldLabel(string caption)
        {
            return new Label { Text = caption, AutoSize = true, Font = new Font("Segoe UI", 9, FontStyle.Bold),
                Margin = new Padding(3, 8, 3, 2), UseMnemonic = false };
        }

        private static Button DialogButton(string caption)
        {
            return new Button { Text = caption, AutoSize = true, Margin = new Padding(3, 2, 3, 2) };
        }

        private static void AddRow(TableLayoutPanel table, Control child)
        {
            int row = table.RowCount++;
            table.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            table.Controls.Add(child, 0, row);
        }

        private void ReloadTargets(WoWClientWindow preferred, bool keepDraft)
        {
            SetTargets(scan(), preferred, keepDraft);
        }

        private void SetTargets(List<WoWClientWindow> clients, WoWClientWindow preferred, bool keepDraft)
        {
            var live = preferred == null ? null : clients.Find(preferred.SameWindow);
            bool same = live != null && live.SameWindow(target) &&
                string.Equals(live.TitleCharacterName, target.TitleCharacterName, StringComparison.OrdinalIgnoreCase);
            updating = true;
            clientPicker.BeginUpdate();
            try {
                clientPicker.Items.Clear();
                clientPicker.Items.Add(clients.Count == 0 ? "No running WoW clients" : "Choose a client");
                foreach (var client in clients) clientPicker.Items.Add(client);
                clientPicker.SelectedIndex = live == null ? 0 : clients.IndexOf(live) + 1;
            }
            finally { clientPicker.EndUpdate(); updating = false; }
            if (same && keepDraft) { target = live; UpdateActions(); }
            else SelectTarget(live);
        }

        private void SelectTarget(WoWClientWindow client)
        {
            target = client;
            nameBox.BeginUpdate();
            try {
                nameBox.Items.Clear();
                if (client != null)
                    foreach (var name in suggestions(client)) nameBox.Items.Add(name);
                nameBox.Text = client == null ? "" : client.CharacterLabel;
            }
            finally { nameBox.EndUpdate(); }
            UpdateActions();
            status.Text = client == null ? "Choose a window above, or use Pick in WoW and activate the client you want to name."
                : !string.IsNullOrEmpty(client.AssignedCharacterName) ? "This window has a manually assigned name."
                : !string.IsNullOrEmpty(client.TitleCharacterName) ? "The current name comes from the WoW window title."
                : "This WoW window has no character name in its title.";
        }

        private void UpdateActions()
        {
            bool canEdit = target != null && !pickTimer.Enabled;
            nameBox.Enabled = canEdit;
            saveButton.Enabled = canEdit && !string.IsNullOrWhiteSpace(nameBox.Text);
            clearButton.Enabled = canEdit && !string.IsNullOrEmpty(target.AssignedCharacterName);
        }

        private void SaveName(bool clear)
        {
            var chosen = target;
            if (chosen == null || pickTimer.Enabled) return;
            try {
                save(chosen, clear ? "" : nameBox.Text.Trim());
                ReloadTargets(chosen, false);
                status.Text = clear ? "Assigned name cleared. The current window title or client identifier is shown."
                    : "Name saved. You can now choose another client.";
            }
            catch (Exception ex) {
                ReloadTargets(chosen, true);
                status.Text = "Name was not saved. " + ex.Message;
            }
        }

        private void ArmForegroundPick()
        {
            if (pickTimer.Enabled) return;
            armedClients = scan();
            if (armedClients.Count == 0) {
                status.Text = "Open a WoW client, then choose Pick in WoW.";
                return;
            }
            pickButton.Enabled = clientPicker.Enabled = false;
            pickTimer.Start();
            UpdateActions();
            status.Text = "Activate the WoW window you want to name within 5 seconds and leave it in front. Then return here.";
        }

        private void CompleteForegroundPick()
        {
            pickTimer.Stop();
            try {
                IntPtr foreground = NativeMethods.GetForegroundWindow();
                var candidate = armedClients.Find(client => client.Handle == foreground);
                uint pid;
                if (candidate == null || NativeMethods.GetWindowThreadProcessId(foreground, out pid) == 0 || pid != candidate.Pid) {
                    status.Text = "No recognized WoW window was in front. Your selection is unchanged.";
                    return;
                }
                var live = scan();
                var picked = live.Find(candidate.SameWindow);
                if (picked == null) {
                    status.Text = "That WoW window closed or restarted. Pick the current window again.";
                    return;
                }
                SetTargets(live, picked, true);
                status.Text = "Selected " + picked.DisplayName + ". Enter or choose the character name for this window.";
            }
            finally {
                armedClients = null;
                pickButton.Enabled = clientPicker.Enabled = true;
                UpdateActions();
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) pickTimer.Dispose();
            base.Dispose(disposing);
        }
    }
}
