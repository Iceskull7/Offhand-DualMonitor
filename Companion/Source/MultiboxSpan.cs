using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace Offhand.Companion
{
    public partial class CompanionForm
    {
        private CheckBox plannerUseSpan;
        private ComboBox plannerSpanPicker, plannerMainPicker, plannerWorkspacePicker;
        private Button plannerSpanAction, plannerRestoreAction;
        private TableLayoutPanel plannerSpanDetails;
        private Label plannerSpanStatus, plannerSpanCaption;
        private bool syncingPlannerSpan, plannerSpanActive;
        private WoWClientWindow plannerSpanOwner, suggestedSpanClient;
        private List<MonitorSelection.Display> spanPickerDisplays;
        private List<WoWClientWindow> spanPickerClients;
        private string spanSetupSelection;
        private MonitorSelection.Plan spanSetupPlan;
        private AppliedTopology plannerAppliedSpan;
        private MonitorSelection.Display squadSpanMain, squadSpanWorkspace;
        private bool squadSpanRequested;
        private List<PlannerSlot> spanFallback;

        private bool PlannerSpanEnabled { get { return plannerUseSpan != null && plannerUseSpan.Checked; } }
        private WoWClientWindow PlannerSpanClient { get { return PlannerSpanEnabled ? plannerSpanOwner : null; } }
        private int PlannerMainhandMonitor { get { return PlannerSpanIndex(plannerMainPicker); } }
        private int PlannerWorkspaceMonitor { get { return PlannerSpanIndex(plannerWorkspacePicker); } }
        private int PlannerSpanIndex(ComboBox picker)
        {
            if (!PlannerSpanEnabled || picker.SelectedIndex < 1 || picker.SelectedIndex > plannerDisplays.Count) return -1;
            return picker.SelectedIndex - 1;
        }
        private WoWClientWindow SquadSpanClient
        {
            get { return plannerSlots.Count == 0 ? null : plannerSlots[PlannerOffhandIndex].Client; }
        }
        private bool PlannerSquadSpanMismatch
        {
            get {
                if (!LaunchOrderActive || !plannerSpanActive) return false;
                if (plannerSpanOwner == null || !plannerSpanOwner.SameWindow(SquadSpanClient)) return true;
                if (!SquadActive) return false;
                return !squadSpanRequested || plannerAppliedSpan == null || plannerAppliedSpan.Screens.Length != 2
                    || PlannerMainhandMonitor < 0 || PlannerWorkspaceMonitor < 0
                    || PlannerMainhandMonitor != PlannerMonitorIndex(squadSpanMain, plannerDisplays)
                    || PlannerWorkspaceMonitor != PlannerMonitorIndex(squadSpanWorkspace, plannerDisplays);
            }
        }

        // Loading a squad stages a draft. Only the explicit Span action may change Setup.
        private void ApplySquadSpan(bool enabled, int mainIndex, int workspaceIndex)
        {
            spanFallback = null;
            squadSpanMain = mainIndex >= 0 && mainIndex < plannerDisplays.Count ? plannerDisplays[mainIndex] : null;
            squadSpanWorkspace = workspaceIndex >= 0 && workspaceIndex < plannerDisplays.Count ? plannerDisplays[workspaceIndex] : null;
            squadSpanRequested = enabled;
            spanPickerDisplays = null;
            suggestedSpanClient = null;
            plannerUseSpan.Checked = enabled;
            RefreshPlannerSpan(clientSelection.Current);
        }

        private void ResetSquadSpan()
        {
            ApplySquadSpan(false, -1, -1);
        }

        private HashSet<int> PlannerSpanDisplays()
        {
            var reserved = new HashSet<int>();
            if (!PlannerSpanEnabled) return reserved;
            if (plannerAppliedSpan != null) {
                foreach (var screen in plannerAppliedSpan.Screens) {
                    int index = PlannerMonitorIndex(screen, plannerDisplays);
                    if (index >= 0) reserved.Add(index);
                }
            }
            else if (spanSetupPlan != null) reserved.UnionWith(spanSetupPlan.Indices);
            else {
                if (PlannerMainhandMonitor >= 0) reserved.Add(PlannerMainhandMonitor);
                if (PlannerWorkspaceMonitor >= 0) reserved.Add(PlannerWorkspaceMonitor);
            }
            return reserved;
        }

        private bool HasSideSlots(int display)
        {
            return plannerSlots.Exists(slot => !IsSpanSlot(slot) && slot.Monitor == plannerDisplays[display]);
        }

        private int SuggestWorkspace(int main, int preferred)
        {
            // Keep a free Setup workspace. Otherwise prefer the display above
            // the game so the left and right displays can still take clients.
            if (preferred >= 0 && preferred < plannerDisplays.Count && !HasSideSlots(preferred)) return preferred;
            var game = plannerDisplays[main].Bounds;
            int vacant = -1;
            for (int i = 0; i < plannerDisplays.Count; i++) {
                if (i == main || HasSideSlots(i)) continue;
                var area = plannerDisplays[i].Bounds;
                if (area.Bottom == game.Top && area.Right > game.Left && area.Left < game.Right) return i;
                if (vacant < 0) vacant = i;
            }
            return vacant < 0 ? preferred : vacant;
        }

        // A temporary workspace selection can cover a hand-placed window.
        // Re-evaluate each pair from the original layout until the user edits it.
        private void RedirectSpanConflicts()
        {
            if (spanFallback != null) {
                for (int i = 0; i < Math.Min(plannerSlots.Count, spanFallback.Count); i++) {
                    int previous = PlannerMonitorIndex(spanFallback[i].Monitor, plannerDisplays);
                    plannerSlots[i].Monitor = previous < 0 ? null : plannerDisplays[previous];
                    plannerSlots[i].Manual = spanFallback[i].Manual;
                }
                spanFallback = null;
            }
            if (!PlannerSpanEnabled) return;
            var reserved = PlannerSpanDisplays();
            var conflicts = plannerSlots.FindAll(slot => !IsSpanSlot(slot) &&
                reserved.Contains(PlannerMonitorIndex(slot.Monitor, plannerDisplays)));
            if (conflicts.Count == 0) return;

            spanFallback = plannerSlots.ConvertAll(slot => new PlannerSlot { Monitor = slot.Monitor, Manual = slot.Manual });
            int free = -1;
            for (int i = 0; i < plannerDisplays.Count; i++) {
                if (reserved.Contains(i) || HasSideSlots(i)) continue;
                free = i;
                break;
            }
            if (free < 0) free = MainDisplayIndex(PlannerAreas());
            foreach (var slot in conflicts) AssignPlannerMonitor(slot, free);
        }

        private Control CreatePlannerSpanPanel()
        {
            var panel = PlannerTable();
            panel.BackColor = PlannerNavy;
            panel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            panel.Padding = new Padding(8, 4, 8, 4);
            plannerUseSpan = new CheckBox { Text = "Use Offhand span", AccessibleName = "Use Offhand span",
                ForeColor = PlannerGold, AutoSize = true, Margin = new Padding(0, 3, 0, 3) };
            uiToolTips.SetToolTip(plannerUseSpan, "Reserve the main client for the game view and the Offhand workspace.");
            PlannerAdd(panel, plannerUseSpan);

            plannerSpanPicker = PlannerCombo("Offhand client");
            plannerMainPicker = PlannerCombo("Offhand main display");
            plannerWorkspacePicker = PlannerCombo("Offhand workspace display");
            CompanionUi.StyleCombo(plannerSpanPicker, null, () => LaunchLabelColor(PlannerOffhandIndex));
            plannerSpanPicker.DropDown += (sender, args) => FitCharacterDropDown(plannerSpanPicker);
            plannerSpanPicker.SelectionChangeCommitted += (sender, args) => {
                if (LaunchOrderActive || squadLoading) return;
                var choice = plannerSpanPicker.SelectedItem as WoWClientWindow;
                plannerSpanPicker.DroppedDown = false;
                suggestedSpanClient = null;
                SelectClient(choice);
                RefreshPlannerSpan(clientSelection.Current);
            };
            plannerMainPicker.SelectedIndexChanged += (sender, args) => PlannerSpanDisplayChanged(plannerMainPicker);
            plannerWorkspacePicker.SelectedIndexChanged += (sender, args) => PlannerSpanDisplayChanged(plannerWorkspacePicker);

            plannerSpanAction = CreateButton("Span Offhand", 0, 0, 115, 30, cBtnPrimaryBg, PlannerGold, PlannerGold);
            plannerSpanAction.AccessibleName = "Span WoW Now with Offhand";
            plannerSpanAction.Click += (sender, args) => ApplyPlannerSpan(false);
            plannerRestoreAction = CreateButton("Restore Offhand", 0, 0, 125, 30, PlannerField, PlannerText, PlannerLine);
            plannerRestoreAction.AccessibleName = "Restore Offhand window";
            plannerRestoreAction.Click += (sender, args) => ApplyPlannerSpan(true);
            var actions = DashboardButtonRow(new Control[] { plannerSpanAction, plannerRestoreAction }, 30);
            actions.BackColor = PlannerNavy;
            actions.Anchor = AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Bottom;
            actions.Dock = DockStyle.None;

            var roles = PlannerTable();
            roles.ColumnCount = 3;
            roles.RowCount = 2;
            roles.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            roles.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            plannerSpanCaption = PlannerLabel("Offhand client", false);
            var captions = new[] { plannerSpanCaption, PlannerLabel("Mainhand · Game", false), PlannerLabel("Offhand · Workspace", false) };
            var pickers = new[] { plannerSpanPicker, plannerMainPicker, plannerWorkspacePicker };
            for (int i = 0; i < pickers.Length; ++i) {
                roles.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, i == 0 ? 38 : 31));
                roles.Controls.Add(captions[i], i, 0);
                roles.Controls.Add(pickers[i], i, 1);
            }
            plannerSpanDetails = PlannerTable();
            plannerSpanDetails.ColumnCount = 2;
            plannerSpanDetails.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            plannerSpanDetails.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 0));
            plannerSpanDetails.RowCount = 2;
            plannerSpanDetails.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            plannerSpanDetails.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            plannerSpanDetails.Controls.Add(roles, 0, 0);
            plannerSpanDetails.Controls.Add(actions, 0, 1);
            plannerSpanDetails.SizeChanged += (sender, args) => {
                float scale = btnSpanNow.Height / (float)DashboardActionHeight;
                bool wide = plannerSpanDetails.ClientSize.Width >= 780 * scale;
                if (wide == (plannerSpanDetails.GetColumn(actions) == 1)) return;
                plannerSpanDetails.SuspendLayout();
                plannerSpanDetails.ColumnStyles[1].Width = wide ? (int)Math.Ceiling(272 * scale) : 0;
                plannerSpanDetails.SetCellPosition(actions, wide ? new TableLayoutPanelCellPosition(1, 0)
                    : new TableLayoutPanelCellPosition(0, 1));
                plannerSpanDetails.ResumeLayout(true);
            };
            PlannerAdd(panel, plannerSpanDetails);
            plannerSpanStatus = PlannerLabel("", false);
            plannerSpanStatus.AccessibleName = "Offhand span status";
            PlannerAdd(panel, plannerSpanStatus);
            plannerSpanDetails.Visible = plannerSpanStatus.Visible = false;
            plannerUseSpan.CheckedChanged += (sender, args) => {
                if (syncingPlannerSpan || squadLoading) return;
                MarkSquadEdited();
                if (SquadActive) squadSpanRequested = PlannerSpanEnabled;
                // A manual draft can suggest its main slot before a client is selected in Setup.
                // It becomes an Offhand selection only on an explicit Span action.
                suggestedSpanClient = !LaunchOrderActive && PlannerSpanEnabled && clientSelection.Current == null
                    ? SquadSpanClient : null;
                SyncPlannerSpan(clientSelection.Current, true);
            };
            return panel;
        }

        private void PlannerSpanDisplayChanged(ComboBox picker)
        {
            if (syncingPlannerSpan || squadLoading || !PlannerSpanEnabled) return;
            MarkSquadEdited();
            if (SquadActive) {
                int index = picker.SelectedIndex - 1;
                var display = index < 0 ? null : plannerDisplays[index];
                if (picker == plannerMainPicker) squadSpanMain = display;
                else squadSpanWorkspace = display;
            }
            UpdatePlannerSpanActions();
            OnPlannerSpanChanged();
        }

        private void RefreshPlannerSpan(WoWClientWindow selected)
        {
            SyncPlannerSpan(selected, false);
        }

        private void SyncPlannerSpan(WoWClientWindow selected, bool toggled)
        {
            if (syncingPlannerSpan || plannerUseSpan == null) return;
            var prior = PlannerSpanClient;
            var before = PlannerSpanDisplays();
            bool wasEnabled = PlannerSpanEnabled;
            syncingPlannerSpan = true;
            try {
                bool active = selected != null && spannedPids.Contains(selected.Pid);
                AppliedTopology applied;
                if (!active || !appliedTopologies.TryGetValue(selected.Pid, out applied) || applied.Handle != selected.Handle)
                    applied = null;
                bool activeChanged = active != plannerSpanActive || applied != plannerAppliedSpan;
                plannerSpanActive = active;
                plannerAppliedSpan = applied;
                if (plannerSpanActive) plannerUseSpan.Checked = true;
                else if (SquadActive && activeChanged) plannerUseSpan.Checked = squadSpanRequested;
                plannerUseSpan.Enabled = !plannerSpanActive && !spanInProgress && spanVerificationTimer == null;
                plannerSpanDetails.Visible = plannerSpanStatus.Visible = PlannerSpanEnabled;
                if (selected != null || (suggestedSpanClient != null && !plannerClients.Exists(suggestedSpanClient.SameWindow)))
                    suggestedSpanClient = null;
                var owner = LaunchOrderActive && !plannerSpanActive ? SquadSpanClient : selected ?? suggestedSpanClient;
                plannerSpanOwner = owner == null ? null : plannerClients.Find(owner.SameWindow);
                plannerSpanCaption.Text = "Slot " + PlannerOffhandNumber + " · Offhand client";
                if (LaunchOrderActive) {
                    spanPickerClients = null;
                    string label = SquadLabel(PlannerOffhandIndex) + (SquadSpanClient == null ? " · waiting" : " · running");
                    if (plannerSpanPicker.Items.Count != 1 || !label.Equals(plannerSpanPicker.Items[0])) {
                        plannerSpanPicker.Items.Clear();
                        plannerSpanPicker.Items.Add(label);
                        plannerSpanPicker.SelectedIndex = 0;
                    }
                }
                else if (!plannerSpanPicker.DroppedDown) {
                    if (spanPickerClients != plannerClients) {
                        spanPickerClients = plannerClients;
                        plannerSpanPicker.Items.Clear();
                        plannerSpanPicker.Items.Add("Choose a client");
                        foreach (var client in plannerClients) plannerSpanPicker.Items.Add(client);
                    }
                    plannerSpanPicker.SelectedIndex = plannerClients.IndexOf(plannerSpanOwner) + 1;
                }
                var checkedIndices = CheckedDisplayIndices();
                string setup = displaySelectionGeneration + "/" + cmbMainhand.SelectedIndex + "/" +
                    string.Join(",", checkedIndices) + "/" + chkSingleSplit.Checked + "/" + IsCustomSelection();
                bool suggest = toggled && PlannerSpanEnabled && !active && !IsCustomSelection() && !chkSingleSplit.Checked &&
                    (!SquadActive || (squadSpanMain == null && squadSpanWorkspace == null));
                if (suggest || activeChanged || !MonitorSelection.SameDisplays(spanPickerDisplays, plannerDisplays, false) || spanSetupSelection != setup) {
                    spanSetupSelection = setup;
                    PopulatePlannerSpanDisplays(checkedIndices, suggest);
                }
                UpdatePlannerSpanActions();
            }
            finally { syncingPlannerSpan = false; }

            if (!squadLoading && (toggled || wasEnabled != PlannerSpanEnabled || !before.SetEquals(PlannerSpanDisplays()) ||
                (!LaunchOrderActive && (prior == null ? PlannerSpanClient != null : !prior.SameWindow(PlannerSpanClient)))))
                OnPlannerSpanChanged();
        }

        private void PopulatePlannerSpanDisplays(List<int> checkedIndices, bool suggest)
        {
            spanPickerDisplays = plannerDisplays;
            foreach (var picker in new[] { plannerMainPicker, plannerWorkspacePicker }) {
                picker.Items.Clear();
                picker.Items.Add("Choose display");
                for (int i = 0; i < plannerDisplays.Count; i++)
                    picker.Items.Add(FormatMainhandDropDownLabel(plannerDisplays[i], i));
            }

            spanSetupPlan = null;
            // Setup may contain a new draft while the current game still occupies its old displays.
            if (plannerAppliedSpan != null) {
                plannerMainPicker.SelectedIndex = PlannerMonitorIndex(plannerAppliedSpan.Mainhand, plannerDisplays) + 1;
                plannerWorkspacePicker.SelectedIndex = PlannerMonitorIndex(plannerAppliedSpan.Workspace, plannerDisplays) + 1;
                return;
            }
            if (SquadActive && !suggest) {
                // Keep missing devices unassigned, even if a different primary is available.
                plannerMainPicker.SelectedIndex = PlannerMonitorIndex(squadSpanMain, plannerDisplays) + 1;
                plannerWorkspacePicker.SelectedIndex = PlannerMonitorIndex(squadSpanWorkspace, plannerDisplays) + 1;
                return;
            }
            // Reuse complete custom workspaces and single-display splits from Setup.
            if (IsCustomSelection() || chkSingleSplit.Checked) {
                try { spanSetupPlan = MonitorSelection.CreatePlan(appSettings, plannerDisplays); }
                catch (InvalidOperationException) { }
            }
            int main = suggest ? plannerCenter.SelectedIndex : cmbMainhand.SelectedIndex;
            if (main < 0 || main >= plannerDisplays.Count) main = plannerDisplays.FindIndex(display => display.Primary);
            int other = -1;
            if (spanSetupPlan != null) {
                main = spanSetupPlan.MainhandIndex;
                other = spanSetupPlan.WorkspaceIndex;
            }
            else if (checkedIndices.Count == 2 && checkedIndices.Contains(main)) {
                other = checkedIndices[0] == main ? checkedIndices[1] : checkedIndices[0];
            }
            if (suggest && main >= 0) other = SuggestWorkspace(main, other);
            if (other < 0 && main >= 0 && !appSettings.ContainsKey("MonitorIdentities") && !appSettings.ContainsKey("MonitorDevices")) {
                // Prefer a display touching the left edge of the game for a new plan.
                Rectangle game = plannerDisplays[main].Bounds;
                other = plannerDisplays.FindIndex(display => display.Bounds.Right == game.Left &&
                    display.Bounds.Bottom > game.Top && display.Bounds.Top < game.Bottom);
                if (other < 0) other = plannerDisplays.FindIndex(display => display != plannerDisplays[main]);
            }
            plannerMainPicker.SelectedIndex = main + 1;
            plannerWorkspacePicker.SelectedIndex = other >= plannerDisplays.Count ? 0 : other + 1;
            if (suggest && SquadActive) {
                squadSpanMain = main < 0 ? null : plannerDisplays[main];
                squadSpanWorkspace = PlannerWorkspaceMonitor < 0 ? null : plannerDisplays[PlannerWorkspaceMonitor];
            }
        }

        private void UpdatePlannerSpanActions()
        {
            bool reuseSetup = IsCustomSelection() || chkSingleSplit.Checked;
            bool available = remoteState == RemoteDesktop.State.Local && !spanInProgress;
            bool editable = available && !plannerSpanActive && spanVerificationTimer == null;
            bool valid = reuseSetup ? spanSetupPlan != null : PlannerSpanDisplays().Count == 2;
            plannerMainPicker.Enabled = plannerWorkspacePicker.Enabled = editable && !reuseSetup;
            plannerSpanPicker.Enabled = editable && !LaunchOrderActive;
            plannerSpanAction.Enabled = editable && valid && PlannerSpanClient != null;
            plannerRestoreAction.Enabled = available && plannerSpanActive;
            plannerSpanStatus.Text = PlannerSquadSpanMismatch
                ? "The active Offhand span differs from this plan. Restore Offhand before applying the layout."
                : plannerSpanActive ? "Offhand is active. Restore Offhand to change its client or displays."
                : reuseSetup && SquadActive ? "Switch Setup to a standard two-display layout to span this squad."
                : reuseSetup ? (valid ? "Using your saved Setup layout. Edit it under Setup or Advanced."
                    : "Review the saved display layout in Setup or Advanced.")
                : !valid ? "Choose two different displays for Offhand."
                : LaunchOrderActive && PlannerSpanClient == null ? "Waiting for slot " + PlannerOffhandNumber + ". Start WoW in launch order."
                : "Span Offhand applies slot " + PlannerOffhandNumber + ". Apply layout places the other clients.";
            if (!PlannerSquadSpanMismatch && PlannerSpanClient != null && layoutNoticeProcessId == PlannerSpanClient.Pid
                && (layoutNoticeIsFailure || lblLayoutNotice.Text == CheckingSpan || lblLayoutNotice.Text == ReloadLayoutInstruction))
                plannerSpanStatus.Text = lblLayoutNotice.Text;
        }

        private void ApplyPlannerSpan(bool restore)
        {
            var client = PlannerSpanClient;
            if (client == null || squadLoading || (!restore && !plannerSpanAction.Enabled)) return;
            if (!restore && (LaunchOrderActive || client.SameWindow(suggestedSpanClient))) SelectClient(client);
            // SelectClient rescans live windows. Launch order may have changed during that scan.
            if (!client.SameWindow(clientSelection.Current) ||
                (!restore && LaunchOrderActive && (!client.SameWindow(SquadSpanClient) || !plannerSpanAction.Enabled))) {
                SetMultiboxResult("The selected Offhand window changed. Choose a running client again.");
                return;
            }
            if (!restore && spanSetupPlan == null) {
                int main = PlannerMainhandMonitor;
                int workspace = PlannerWorkspaceMonitor;
                if (main < 0 || workspace < 0 || main == workspace || IsCustomSelection() || chkSingleSplit.Checked) return;
                if (!MonitorSelection.SameDisplays(uiDisplays, plannerDisplays) ||
                    !MonitorSelection.SameDisplays(plannerDisplays, TryReadRestoreDisplays())) {
                    SetMultiboxResult("Windows displays changed. Review the Offhand displays and try again.");
                    return;
                }
                // Stage all three controls as one edit. The original Span action handles
                // physical display confirmation, persistence, client checks and rollback.
                refreshingDisplayControls = true;
                try {
                    for (int i = 0; i < clbMonitors.Items.Count; i++)
                        clbMonitors.SetItemChecked(i, i == main || i == workspace);
                    cmbMainhand.SelectedIndex = main;
                    displaySelectionEdited = true;
                    displaySelectionGeneration++;
                }
                finally { refreshingDisplayControls = false; }
            }
            bool applied = restore ? InvokeRestoreWindow(true) : InvokeSpanWindow(true);
            // The upstream stability check publishes the reload notice only after confirmation.
            if (applied && restore) SetMultiboxResult("Offhand window restored.");
            else if (applied) plannerLastAction = null;
            MultiboxClients();
        }
    }
}
