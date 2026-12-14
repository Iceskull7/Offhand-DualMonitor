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
        private Label plannerSpanStatus;
        private bool syncingPlannerSpan, plannerSpanActive;
        private WoWClientWindow plannerSpanOwner, suggestedSpanClient;
        private List<MonitorSelection.Display> spanPickerDisplays;
        private List<WoWClientWindow> spanPickerClients;
        private string spanSetupSelection;
        private MonitorSelection.Plan spanSetupPlan;
        private AppliedTopology plannerAppliedSpan;

        private bool PlannerSpanEnabled { get { return plannerUseSpan != null && plannerUseSpan.Checked; } }
        private WoWClientWindow PlannerSpanClient { get { return PlannerSpanEnabled ? plannerSpanOwner : null; } }
        private int PlannerMainhandMonitor { get { return PlannerSpanEnabled ? plannerMainPicker.SelectedIndex - 1 : -1; } }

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
                if (plannerWorkspacePicker.SelectedIndex > 0) reserved.Add(plannerWorkspacePicker.SelectedIndex - 1);
            }
            return reserved;
        }

        private Control CreatePlannerSpanPanel()
        {
            var panel = PlannerTable();
            panel.BackColor = PlannerNavy;
            panel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            panel.Padding = new Padding(8, 4, 8, 4);
            plannerUseSpan = new CheckBox { Text = "Use Offhand span", AccessibleName = "Use Offhand span",
                ForeColor = PlannerGold, AutoSize = true, Margin = new Padding(0, 3, 0, 3) };
            uiToolTips.SetToolTip(plannerUseSpan, "Reserve slot 1 for the game view and the Offhand workspace.");
            PlannerAdd(panel, plannerUseSpan);

            plannerSpanPicker = PlannerCombo("Offhand client");
            plannerMainPicker = PlannerCombo("Offhand main display");
            plannerWorkspacePicker = PlannerCombo("Offhand workspace display");
            CompanionUi.StyleCombo(plannerSpanPicker);
            plannerSpanPicker.DropDown += (sender, args) => FitCharacterDropDown(plannerSpanPicker);
            plannerSpanPicker.SelectionChangeCommitted += (sender, args) => {
                var choice = plannerSpanPicker.SelectedItem as WoWClientWindow;
                plannerSpanPicker.DroppedDown = false;
                suggestedSpanClient = null;
                SelectClient(choice);
                RefreshPlannerSpan(clientSelection.Current);
            };
            plannerMainPicker.SelectedIndexChanged += (sender, args) => PlannerSpanDisplayChanged();
            plannerWorkspacePicker.SelectedIndexChanged += (sender, args) => PlannerSpanDisplayChanged();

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
            var captions = new[] { "Slot 1 · Offhand client", "Mainhand · Game", "Offhand · Workspace" };
            var pickers = new[] { plannerSpanPicker, plannerMainPicker, plannerWorkspacePicker };
            for (int i = 0; i < pickers.Length; ++i) {
                roles.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, i == 0 ? 38 : 31));
                roles.Controls.Add(PlannerLabel(captions[i], false), i, 0);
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
                if (syncingPlannerSpan) return;
                // A planner draft can use slot 1 before a main client is selected in Setup.
                // It becomes an Offhand selection only on an explicit Span action.
                suggestedSpanClient = PlannerSpanEnabled && clientSelection.Current == null && plannerSlots.Count != 0
                    ? plannerSlots[0].Client : null;
                SyncPlannerSpan(clientSelection.Current, true);
            };
            return panel;
        }

        private void PlannerSpanDisplayChanged()
        {
            if (syncingPlannerSpan || !PlannerSpanEnabled) return;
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
                plannerUseSpan.Enabled = !plannerSpanActive && !spanInProgress;
                plannerSpanDetails.Visible = plannerSpanStatus.Visible = PlannerSpanEnabled;
                if (selected != null || (suggestedSpanClient != null && !plannerClients.Exists(suggestedSpanClient.SameWindow)))
                    suggestedSpanClient = null;
                var owner = selected ?? suggestedSpanClient;
                plannerSpanOwner = owner == null ? null : plannerClients.Find(owner.SameWindow);
                if (!plannerSpanPicker.DroppedDown) {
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
                if (activeChanged || !MonitorSelection.SameDisplays(spanPickerDisplays, plannerDisplays) || spanSetupSelection != setup) {
                    spanSetupSelection = setup;
                    PopulatePlannerSpanDisplays(checkedIndices);
                }
                UpdatePlannerSpanActions();
            }
            finally { syncingPlannerSpan = false; }

            if (toggled || wasEnabled != PlannerSpanEnabled || !before.SetEquals(PlannerSpanDisplays()) ||
                (prior == null ? PlannerSpanClient != null : !prior.SameWindow(PlannerSpanClient)))
                OnPlannerSpanChanged();
        }

        private void PopulatePlannerSpanDisplays(List<int> checkedIndices)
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
            // Reuse complete custom workspaces and single-display splits from Setup.
            if (IsCustomSelection() || chkSingleSplit.Checked) {
                try { spanSetupPlan = MonitorSelection.CreatePlan(appSettings, plannerDisplays); }
                catch (InvalidOperationException) { }
            }
            int main = cmbMainhand.SelectedIndex;
            if (main < 0 || main >= plannerDisplays.Count) main = plannerDisplays.FindIndex(display => display.Primary);
            int other = -1;
            if (spanSetupPlan != null) {
                main = spanSetupPlan.MainhandIndex;
                other = spanSetupPlan.WorkspaceIndex;
            }
            else if (checkedIndices.Count == 2 && checkedIndices.Contains(main)) {
                other = checkedIndices[0] == main ? checkedIndices[1] : checkedIndices[0];
            }
            else if (main >= 0 && !appSettings.ContainsKey("MonitorIdentities") && !appSettings.ContainsKey("MonitorDevices")) {
                // Prefer a display touching the left edge of the game for a new plan.
                Rectangle game = plannerDisplays[main].Bounds;
                other = plannerDisplays.FindIndex(display => display.Bounds.Right == game.Left &&
                    display.Bounds.Bottom > game.Top && display.Bounds.Top < game.Bottom);
                if (other < 0) other = plannerDisplays.FindIndex(display => display != plannerDisplays[main]);
            }
            plannerMainPicker.SelectedIndex = main + 1;
            plannerWorkspacePicker.SelectedIndex = other >= plannerDisplays.Count ? 0 : other + 1;
        }

        private void UpdatePlannerSpanActions()
        {
            bool reuseSetup = IsCustomSelection() || chkSingleSplit.Checked;
            bool available = remoteState == RemoteDesktop.State.Local && !spanInProgress;
            bool editable = available && !plannerSpanActive;
            bool valid = reuseSetup ? spanSetupPlan != null : PlannerSpanDisplays().Count == 2;
            plannerMainPicker.Enabled = plannerWorkspacePicker.Enabled = editable && !reuseSetup;
            plannerSpanPicker.Enabled = editable;
            plannerSpanAction.Enabled = editable && valid && PlannerSpanClient != null && standardRespanTimer == null;
            plannerRestoreAction.Enabled = available && plannerSpanActive;
            plannerSpanStatus.Text = plannerSpanActive
                ? "Offhand is active. Restore Offhand to change slot 1 or its displays."
                : reuseSetup ? (valid ? "Using your saved Setup layout. Edit it under Setup or Advanced."
                    : "Review the saved display layout in Setup or Advanced.")
                : !valid ? "Choose two different displays for Offhand."
                : "Span Offhand applies slot 1. Apply layout places the other clients.";
            if (PlannerSpanClient != null && layoutNoticeProcessId == PlannerSpanClient.Pid && layoutNoticeIsFailure)
                plannerSpanStatus.Text = lblLayoutNotice.Text;
        }

        private void ApplyPlannerSpan(bool restore)
        {
            var client = PlannerSpanClient;
            if (client == null) return;
            if (!restore && client.SameWindow(suggestedSpanClient)) SelectClient(client);
            if (!client.SameWindow(clientSelection.Current)) {
                SetMultiboxResult("The selected Offhand window changed. Choose a running client again.");
                return;
            }
            if (!restore && spanSetupPlan == null) {
                int main = PlannerMainhandMonitor;
                int workspace = plannerWorkspacePicker.SelectedIndex - 1;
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
            if (applied) SetMultiboxResult(restore ? "Offhand window restored." : ReloadLayoutInstruction);
            MultiboxClients();
        }
    }
}
