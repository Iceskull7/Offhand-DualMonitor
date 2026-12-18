using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace Offhand.Companion
{
    public partial class CompanionForm
    {
        private readonly Dictionary<string, MultiboxSquad> squads = new Dictionary<string, MultiboxSquad>();
        private const string AutomaticMode = "Automatic · launch order";
        private const string ManualMode = "Manual selection";
        private string squadKey;
        private MultiboxLaunchOrder squadLaunches;
        // A saved squad adds classes and geometry to the same launch-order
        // matcher used by the default, unnamed plan.
        private bool LaunchOrderActive { get { return squadLaunches != null; } }
        private bool AutomaticPlan { get { return LaunchOrderActive && !SquadActive; } }
        private int OffhandIndexFor(int count)
        {
            int index = SquadActive ? squads[squadKey].OffhandIndex : AutomaticPlan ? 1 : 0;
            return index < count ? index : 0;
        }
        private int PlannerOffhandIndex { get { return OffhandIndexFor(plannerSlots.Count); } }
        private int PlannerOffhandNumber { get { return PlannerOffhandIndex + 1; } }
        private ComboBox squadPicker;
        private Button squadSave, squadEdit, squadDelete, manualNames;
        private Label squadStatus;
        private bool squadLoading, squadDirty, squadPickerUpdating;
        private int unreadableSquads;
        private bool SquadActive { get { return squadKey != null; } }

        private string SquadClass(int index)
        {
            if (!SquadActive) return "";
            var squad = squads[squadKey];
            if (index >= squad.Members.Length) return SquadClasses.Default(index);
            return squad.Version == 1 ? "" : squad.Members[index].ClassName;
        }

        private string SquadLabel(int index)
        {
            string label = SquadClass(index);
            return label.Length == 0 ? "Client " + (index + 1) : label;
        }

        private Color SquadAccent(int index)
        {
            return SquadClasses.ColorFor(SquadClass(index));
        }

        private Color LaunchLabelColor(int index)
        {
            if (!LaunchOrderActive || index >= plannerSlots.Count) return Color.Empty;
            Color accent = SquadAccent(index);
            if (!accent.IsEmpty) return SquadClasses.TextColor(accent);
            return plannerSlots[index].Client == null ? PlannerMuted : PlannerText;
        }

        private Control CreateSquadBar()
        {
            var bar = PlannerColumns(100);
            bar.BackColor = PlannerNavy;
            bar.Padding = new Padding(10, 7, 10, 0);
            var row = PlannerTable();
            row.ColumnCount = 6;
            row.RowCount = 1;
            row.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            row.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            var title = PlannerLabel("Squad", true);
            title.Margin = new Padding(0, 0, 10, 0);
            title.TextAlign = ContentAlignment.MiddleLeft;
            row.Controls.Add(title, 0, 0);
            squadPicker = PlannerCombo("Squad");
            CompanionUi.StyleCombo(squadPicker);
            squadPicker.Margin = new Padding(0, 3, 5, 0);
            squadPicker.SelectedIndexChanged += (sender, args) => {
                if (squadPickerUpdating || squadPicker.SelectedIndex < 0) return;
                var name = squadPicker.SelectedIndex < 2 ? null : squadPicker.SelectedItem as string;
                try {
                    if (squadDirty && MessageBox.Show(this, "Discard the unsaved layout changes for " +
                        squads[squadKey].Name + "?", "Switch squad", MessageBoxButtons.YesNo,
                        MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes) {
                        UpdateSquadPicker();
                        return;
                    }
                    if (squadPicker.SelectedIndex == 1) SwitchSquad(null, false, true);
                    else LoadSquad(name);
                }
                catch (Exception ex) {
                    UpdateSquadPicker();
                    SetMultiboxResult(ex.Message);
                }
            };
            row.Controls.Add(squadPicker, 1, 0);
            var create = CreateButton("Save as…", 0, 0, 90, 28, cBtnPrimaryBg, PlannerGold, PlannerGold);
            create.AccessibleName = "Save as new squad";
            squadSave = CreateButton("Save", 0, 0, 65, 28, PlannerField, PlannerText, PlannerLine);
            squadSave.AccessibleName = "Save squad layout";
            squadEdit = CreateButton("Edit…", 0, 0, 65, 28, PlannerField, PlannerText, PlannerLine);
            squadEdit.AccessibleName = "Edit squad and launch order";
            squadDelete = CreateButton("Delete", 0, 0, 70, 28, PlannerField, PlannerText, PlannerLine);
            squadDelete.AccessibleName = "Delete squad";
            uiToolTips.SetToolTip(create, "Save this layout and choose classes in launch order.");
            uiToolTips.SetToolTip(squadSave, "Update the selected squad with the current layout.");
            uiToolTips.SetToolTip(squadEdit, "Edit the squad name and the class for each launch number.");
            create.Click += (sender, args) => EditSquad(true, true);
            squadEdit.Click += (sender, args) => EditSquad(false, true);
            squadSave.Click += (sender, args) => EditSquad(false, false);
            squadDelete.Click += (sender, args) => {
                if (!SquadActive || MessageBox.Show(this, "Delete the saved squad “" + squads[squadKey].Name +
                    "” and its layout?", "Delete squad", MessageBoxButtons.YesNo, MessageBoxIcon.Warning,
                    MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
                try { DeleteSquad(); }
                catch (Exception ex) { SetMultiboxResult(ex.Message); }
            };
            int column = 2;
            foreach (var button in new[] { create, squadSave, squadEdit, squadDelete }) {
                row.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
                button.Margin = new Padding(3, 0, 0, 0);
                row.Controls.Add(button, column++, 0);
            }
            PlannerAdd(bar, row);
            squadStatus = PlannerLabel("", false);
            squadStatus.AccessibleName = "Squad status";
            squadStatus.Margin = new Padding(0, 4, 0, 0);
            PlannerAdd(bar, squadStatus);
            return bar;
        }

        private void InitializeSquads()
        {
            foreach (var pair in appSettings) {
                if (!pair.Key.StartsWith(MultiboxSquad.Prefix, StringComparison.Ordinal)) continue;
                var squad = MultiboxSquad.Read(pair.Value);
                if (squad == null || SquadKeyFor(squad.Name) != null) unreadableSquads++;
                else squads.Add(pair.Key, squad);
            }
            string last;
            if (appSettings.TryGetValue(MultiboxSquad.Last, out last) && squads.ContainsKey(last) &&
                !ChangingSquadBlocked()) ActivateSquad(last);
            else if (last == ManualMode) {
                SetPlannerCount(Math.Min(countButtons.Length, Math.Max(1, plannerClients.Count)));
                UpdateSquadPicker();
            }
            else ActivateSquad(null);
        }

        private void StartAutomaticPlan()
        {
            // Reserve the complete layout even when only the first client is running.
            plannerSlots.Clear();
            plannerCountPinned = false;
            plannerMain = plannerDisplays.Find(display => display.Primary);
            plannerPreset = PlannerPreset.CenterSides;
            ratioChosen = false;
            squadLaunches = new MultiboxLaunchOrder(0);
            int count = Math.Min(countButtons.Length, Math.Max(5, plannerClients.Count));
            plannerSelected = OffhandIndexFor(count);
            SetPlannerCount(count);
        }

        private string SquadKeyFor(string name)
        {
            foreach (var pair in squads)
                if (string.Equals(name, pair.Value.Name, StringComparison.OrdinalIgnoreCase)) return pair.Key;
            return null;
        }

        private bool SquadNameTaken(string name, bool saveAs)
        {
            string existing = SquadKeyFor(name);
            return string.Equals(name, ManualMode, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(name, AutomaticMode, StringComparison.OrdinalIgnoreCase) ||
                (existing != null && (saveAs || existing != squadKey));
        }

        private void UpdateSquadPicker()
        {
            squadPickerUpdating = true;
            try {
                var names = new List<string>();
                foreach (var squad in squads.Values) names.Add(squad.Name);
                names.Sort(StringComparer.CurrentCultureIgnoreCase);
                squadPicker.Items.Clear();
                squadPicker.Items.Add(AutomaticMode);
                squadPicker.Items.Add(ManualMode);
                foreach (var name in names) squadPicker.Items.Add(name);
                squadPicker.SelectedIndex = SquadActive ? names.IndexOf(squads[squadKey].Name) + 2 :
                    LaunchOrderActive ? 0 : 1;
            }
            finally { squadPickerUpdating = false; }
        }

        private void UpdateSquadStatus()
        {
            squadSave.Enabled = squadEdit.Enabled = squadDelete.Enabled = SquadActive;
            manualNames.Visible = !LaunchOrderActive;
            string text = "Choose each client below or select Automatic to match windows by launch order.";
            if (LaunchOrderActive) {
                int ready = plannerSlots.FindAll(slot => slot.Client != null).Count;
                int extra = plannerClients.Count - ready;
                text = ready + "/" + plannerSlots.Count + " running  ·  " + (SquadActive
                    ? "Start WoW in numbered order. Drag tiles to change positions."
                    : "Clients follow launch order. Offhand uses client " + PlannerOffhandNumber + ".");
                if (SquadActive && squads[squadKey].Version == 1) text += "  ·  Choose Edit… to assign classes";
                if (extra > 0) text += "  ·  " + extra + " unassigned";
                if (squadDirty) text += "  ·  Unsaved changes";
            }
            if (unreadableSquads != 0) text += "  ·  Unreadable squads skipped: " + unreadableSquads;
            squadStatus.Text = text;
        }

        private void MarkSquadEdited()
        {
            if (SquadActive && !squadLoading) squadDirty = true;
        }

        private bool ChangingSquadBlocked()
        {
            return spanInProgress || plannerSpanActive || spannedPids.Count != 0 || spanVerificationTimer != null;
        }

        private void BindSquadClients()
        {
            var matches = squadLaunches.Match(plannerClients);
            for (int i = 0; i < plannerSlots.Count; i++) plannerSlots[i].Client = matches[i];
        }

        private void EditSquad(bool saveAs, bool prompt)
        {
            string name = saveAs ? "" : squads[squadKey].Name;
            string[] classes = new string[plannerSlots.Count];
            var current = SquadActive ? squads[squadKey] : null;
            bool legacy = current != null && current.Version == 1;
            for (int i = 0; i < classes.Length; i++)
                classes[i] = legacy && i < current.Members.Length ? current.Members[i].Character : SquadClass(i);
            if (saveAs || prompt || legacy || classes.Length != current.Members.Length) {
                using (var dialog = new MultiboxSquadDialog(name, classes, saveAs)) {
                    dialog.NameTaken = value => SquadNameTaken(value, saveAs);
                    if (dialog.ShowDialog(this) != DialogResult.OK) return;
                    name = dialog.SquadName;
                    classes = dialog.Classes;
                }
            }
            try { SaveSquad(name, classes, saveAs); }
            catch (Exception ex) { SetMultiboxResult("Could not save squad. " + ex.Message); }
        }

        private void SaveSquad(string name, string[] classes, bool saveAs)
        {
            name = (name ?? "").Trim();
            string key = saveAs ? MultiboxSquad.Prefix + Guid.NewGuid().ToString("N") : squadKey;
            if (key == null || classes == null || classes.Length != plannerSlots.Count)
                throw new InvalidOperationException("Review the squad and its client count before saving.");
            if (SquadNameTaken(name, saveAs)) throw new InvalidOperationException("This squad name is already in use.");
            var launches = squadLaunches ?? new MultiboxLaunchOrder(plannerSlots.Count);
            if (saveAs && ChangingSquadBlocked() && (!plannerSpanActive || PlannerSpanClient == null ||
                !PlannerSpanClient.SameWindow(launches.Match(plannerClients)[PlannerOffhandIndex])))
                throw new InvalidOperationException("Restore Offhand before assigning a new launch order.");
            if (PlannerSquadSpanMismatch || (PlannerSpanEnabled && (IsCustomSelection() || chkSingleSplit.Checked)))
                throw new InvalidOperationException("Use a standard Offhand pair or disable the span before saving.");
            if (PlannerSpanEnabled && PlannerSpanDisplays().Count != 2)
                throw new InvalidOperationException("Choose two displays for Offhand before saving.");
            var areas = PlannerAreas();
            var tiles = PlannedRectangles();
            var squad = new MultiboxSquad {
                Version = 2, Name = name, Layout = plannerLayout, Fit = WindowFit, Preset = plannerPreset,
                Custom = plannerCustom, FullMonitor = multiboxFullMonitor.Checked, Borderless = multiboxTitles.Checked,
                Main = MultiboxSquad.Screen.Of(plannerMain), Span = PlannerSpanEnabled, OffhandIndex = PlannerOffhandIndex,
                Mainhand = SavedScreen(PlannerMainhandMonitor), Workspace = SavedScreen(PlannerWorkspaceMonitor),
                Members = new MultiboxSquad.Member[plannerSlots.Count]
            };
            for (int i = 0; i < squad.Members.Length; i++) {
                var slot = plannerSlots[i];
                var member = new MultiboxSquad.Member { ClassName = (classes[i] ?? "").Trim(), Order = slot.Order,
                    Monitor = MultiboxSquad.Screen.Of(slot.Monitor) };
                if (!IsSpanSlot(slot)) {
                    var tile = tiles.Find(item => item.Number == i + 1);
                    if (tile == null) throw new InvalidOperationException("Choose a connected monitor for slot " + (i + 1) + ".");
                    if (slot.Manual.HasValue) member.Place(tile.Bounds, areas[tile.MonitorIndex]);
                }
                squad.Members[i] = member;
            }
            var next = new Dictionary<string, string>(appSettings);
            next[key] = squad.Encode();
            next[MultiboxSquad.Last] = key;
            PreferenceFile.Write(configPath, next);
            appSettings = next;
            squads[key] = squad;
            // Editing a name or saving a new position must not compact a gap
            // left by a closed client. Keep this session's launch matcher.
            squadLaunches = launches;
            squadKey = key;
            BindSquadClients();
            squadLoading = true;
            try { ApplySquadSpan(squad.Span, ResolveScreen(squad.Mainhand), ResolveScreen(squad.Workspace)); }
            finally { squadLoading = false; }
            FinishSquadChange();
        }

        private MultiboxSquad.Screen SavedScreen(int index)
        {
            return index < 0 || index >= plannerDisplays.Count ? null : MultiboxSquad.Screen.Of(plannerDisplays[index]);
        }

        private int ResolveScreen(MultiboxSquad.Screen screen)
        {
            return screen == null ? -1 : PlannerMonitorIndex(screen.Reference(), plannerDisplays);
        }

        private void LoadSquad(string name)
        {
            string key = SquadKeyFor(name);
            if (key == null && name != null) throw new InvalidOperationException("This squad is unavailable.");
            SwitchSquad(key, false);
        }

        private void DeleteSquad()
        {
            if (SquadActive) SwitchSquad(null, true);
        }

        private void SwitchSquad(string key, bool delete, bool manual = false)
        {
            if (ChangingSquadBlocked()) throw new InvalidOperationException("Restore Offhand before switching squads.");
            var next = new Dictionary<string, string>(appSettings);
            if (key != null) next[MultiboxSquad.Last] = key;
            else if (manual) next[MultiboxSquad.Last] = ManualMode;
            else next.Remove(MultiboxSquad.Last);
            if (delete) next.Remove(squadKey);
            PreferenceFile.Write(configPath, next);
            appSettings = next;
            if (delete) squads.Remove(squadKey);
            ActivateSquad(key, manual);
        }

        private void ActivateSquad(string key, bool manual = false)
        {
            bool sameRoster = key != null && key == squadKey && plannerSlots.Count == squads[key].Members.Length;
            squadLoading = true;
            try {
                bool leavingSquad = SquadActive;
                bool leavingAutomatic = AutomaticPlan;
                squadKey = key;
                if (key == null) {
                    squadLaunches = null;
                    if (leavingSquad || PlannerSpanEnabled) ResetSquadSpan();
                    string saved;
                    multiboxFullMonitor.Checked = !appSettings.TryGetValue(FullMonitorKey, out saved) ||
                        !string.Equals(saved, bool.FalseString, StringComparison.OrdinalIgnoreCase);
                    if (!manual) StartAutomaticPlan();
                    else if (leavingAutomatic && plannerPreset.HasValue) SelectPlannerLayout(plannerPreset.ToString());
                }
                else {
                    var squad = squads[key];
                    plannerSlots.Clear();
                    plannerSelected = squad.OffhandIndex;
                    plannerPreset = squad.Preset;
                    plannerLayout = squad.Layout;
                    plannerCustom = squad.Custom;
                    ratioChosen = true;
                    plannerRatio.SelectedIndex = (int)squad.Fit;
                    multiboxTitles.Checked = squad.Borderless;
                    multiboxFullMonitor.Checked = squad.FullMonitor;
                    int main = ResolveScreen(squad.Main);
                    plannerMain = main < 0 ? null : plannerDisplays[main];
                    foreach (var member in squad.Members) {
                        int index = ResolveScreen(member.Monitor);
                        var display = index < 0 ? null : plannerDisplays[index];
                        var slot = new PlannerSlot { Order = member.Order, Monitor = display };
                        if (display != null) slot.Manual = member.Restore(squad.FullMonitor ? display.Bounds : display.WorkArea);
                        plannerSlots.Add(slot);
                    }
                    // Reprojecting a saved layout after a monitor change must
                    // preserve launch gaps in the current session.
                    if (!sameRoster) squadLaunches = new MultiboxLaunchOrder(plannerSlots.Count);
                    BindSquadClients();
                    RebuildPlannerRows();
                    ApplySquadSpan(squad.Span, ResolveScreen(squad.Mainhand), ResolveScreen(squad.Workspace));
                }
            }
            finally { squadLoading = false; }
            FinishSquadChange();
        }

        private void FinishSquadChange()
        {
            squadDirty = false;
            plannerLastAction = null;
            RefreshPlannerSpan(clientSelection.Current);
            FillPlannerChoices();
            UpdateSquadPicker();
            UpdatePlannerView();
            QueueDashboardFit();
        }
    }
}
