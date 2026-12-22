using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace Offhand.Companion
{
    public partial class CompanionForm
    {
        private static readonly Color PlannerNavy = Color.FromArgb(18, 30, 48);
        private static readonly Color PlannerField = Color.FromArgb(26, 42, 63);
        private static readonly Color PlannerLine = Color.FromArgb(61, 77, 95);
        private static readonly Color PlannerGold = Color.FromArgb(240, 191, 83);
        private static readonly Color PlannerText = Color.FromArgb(234, 239, 247);
        private static readonly Color PlannerMuted = Color.FromArgb(169, 185, 204);

        private sealed class PlannerSlot
        {
            internal WoWClientWindow Client;
            internal int Order;
            internal Rectangle? Manual;
            internal MonitorSelection.Display Monitor;
            internal Button Badge;
            internal ComboBox ClientPicker, MonitorPicker;
        }

        private readonly MultiboxWindows multiboxWindows = new MultiboxWindows();
        private readonly List<PlannerSlot> plannerSlots = new List<PlannerSlot>();
        private List<WoWClientWindow> plannerClients = new List<WoWClientWindow>();
        private List<MonitorSelection.Display> plannerDisplays = new List<MonitorSelection.Display>();
        private bool plannerSyncing, plannerInitialized, plannerCountPinned;
        private int plannerSelected;
        private PlannerPreset? plannerPreset;
        private MonitorSelection.Display plannerMain;
        private ComboBox plannerCenter, plannerRatio;
        private bool ratioChosen, plannerCustom;
        private MultiboxLayout plannerLayout = MultiboxLayout.Grid;
        private readonly Button[] countButtons = new Button[10];
        private readonly List<PlannerPresetButton> presetButtons = new List<PlannerPresetButton>();
        private TableLayoutPanel squadRows;
        private MultiboxMonitorMap monitorMap;
        private CheckBox multiboxTitles, multiboxHover, multiboxFullMonitor, taskbarAutoHide;
        private Label multiboxResult, plannerDelayText, plannerSlotSize;
        private string plannerLastAction;
        private TrackBar plannerDelay;
        private CheckBox hoverBringToFront;
        private Button hoverResetDelay, hoverRestoreOriginal;
        private TableLayoutPanel hoverDetails;
        private Timer hoverDelayTimer;
        private bool readingHover, hoverDelayPending;
        private string hoverReadError;
        private const string OriginalHoverKey = "MultiboxOriginalHover";
        private const string FullMonitorKey = "MultiboxUseFullMonitor";
        private Button multiboxApply, multiboxRestore;

        private void ResizeForMultiboxPage(DashboardPage page)
        {
            if (page == dashboardPage) return;
            if (page != DashboardPage.Multibox) {
                if (prePlannerBounds.HasValue && WindowState == FormWindowState.Normal) Bounds = prePlannerBounds.Value;
                prePlannerBounds = null;
                return;
            }
            if (!Visible || WindowState != FormWindowState.Normal) return;
            prePlannerBounds = Bounds;
            Rectangle work = Screen.FromControl(this).WorkingArea;
            float scale = btnSpanNow.Height / (float)DashboardActionHeight;
            int width = Math.Min(work.Width, Math.Max(Width, (int)Math.Round(1480 * scale)));
            int left = Math.Max(work.Left, Math.Min(work.Right - width, Left + (Width - width) / 2));
            SetBounds(left, Top, width, Height);
        }

        private static TableLayoutPanel PlannerTable()
        {
            return new TableLayoutPanel { ColumnCount = 1, Dock = DockStyle.Top, AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink, Margin = Padding.Empty, Padding = Padding.Empty };
        }

        private static void PlannerAdd(TableLayoutPanel table, Control child)
        {
            int row = table.RowCount++;
            table.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            table.Controls.Add(child, 0, row);
        }

        private static Label PlannerLabel(string text, bool heading)
        {
            return new Label { Text = text, AutoSize = true, Dock = DockStyle.Fill, UseMnemonic = false,
                ForeColor = heading ? PlannerGold : PlannerMuted, BackColor = Color.Transparent,
                Font = new Font("Segoe UI", heading ? 10f : 8.5f, heading ? FontStyle.Bold : FontStyle.Regular),
                Margin = new Padding(0, heading ? 2 : 1, 0, heading ? 8 : 5) };
        }

        private static TableLayoutPanel PlannerCard(string heading)
        {
            var card = PlannerTable();
            card.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            card.BackColor = PlannerNavy;
            card.ForeColor = PlannerText;
            card.Padding = new Padding(12);
            PlannerAdd(card, PlannerLabel(heading, true));
            return card;
        }

        private sealed class PlannerPresetButton : Button
        {
            internal readonly string Mode;
            internal bool Chosen;
            private readonly string caption;

            internal PlannerPresetButton(string mode, string caption)
            {
                Mode = mode;
                this.caption = caption;
                AccessibleName = mode + " layout";
                AccessibleRole = AccessibleRole.RadioButton;
                FlatStyle = FlatStyle.Flat;
                Dock = DockStyle.Fill;
                BackColor = PlannerField;
                Cursor = Cursors.Hand;
                Margin = new Padding(2);
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                base.OnPaint(e);
                int labelHeight = Font.Height + 4;
                int height = Math.Max(4, Height - labelHeight - 10);
                int width = Math.Min(Width - 10, height * 3);
                if (width <= 0) return;
                int left = (Width - width) / 2;
                using (var fill = new SolidBrush(Chosen ? PlannerGold : PlannerMuted)) {
                    Action<int, int, int, int> tile = (x, y, w, h) =>
                        e.Graphics.FillRectangle(fill, left + x, y + 5, Math.Max(1, w - 2), Math.Max(1, h - 2));
                    if (Mode == "CenterSides") {
                        tile(width / 4, 0, width / 2, height);
                        for (int i = 0; i < 2; i++) {
                            tile(0, i * height / 2, width / 4, height / 2);
                            tile(width * 3 / 4, i * height / 2, width / 4, height / 2);
                        }
                    } else if (Mode == "MainStrip") {
                        tile(0, 0, width, height * 2 / 3);
                        for (int i = 0; i < 4; i++) tile(width * i / 4, height * 2 / 3, width / 4, height / 3);
                    } else {
                        int columns = Mode == "Rows" ? 1 : 2;
                        int rows = Mode == "Columns" ? 1 : 2;
                        for (int r = 0; r < rows; r++)
                            for (int c = 0; c < columns; c++)
                                tile(width * c / columns, height * r / rows, width / columns, height / rows);
                    }
                }
                TextRenderer.DrawText(e.Graphics, caption, Font, new Rectangle(0, Height - labelHeight - 2, Width, labelHeight),
                    Chosen ? PlannerGold : PlannerText, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter |
                    TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
            }
        }

        private static TableLayoutPanel PlannerColumns(params float[] widths)
        {
            var row = PlannerTable();
            row.ColumnCount = widths.Length;
            foreach (float width in widths) row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, width));
            if (widths.Length > 1) {
                row.RowCount = 1;
                row.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            }
            return row;
        }

        private TableLayoutPanel CreateMultiboxPanel()
        {
            var panel = PlannerColumns(100);
            panel.AccessibleName = "Multibox window layouts";
            PlannerAdd(panel, CreateSquadBar());
            var settings = PlannerColumns(43, 30, 27);
            settings.BackColor = PlannerNavy;
            settings.Padding = new Padding(10, 5, 10, 4);
            var counts = PlannerColumns(10,10,10,10,10,10,10,10,10,10);
            for (int i = 0; i < countButtons.Length; i++) {
                int count = i + 1;
                var button = CreateButton(count.ToString(), 0, 0, 32, 27, PlannerField, PlannerText, PlannerLine);
                button.Dock = DockStyle.Top;
                button.Margin = new Padding(1);
                button.AccessibleName = "Slot count " + count;
                button.Click += (sender, args) => {
                    plannerCountPinned = true;
                    SetPlannerCount(count);
                };
                countButtons[i] = button;
                counts.Controls.Add(button, i, 0);
            }
            var countField = PlannerColumns(100);
            var monitorField = PlannerColumns(100);
            var ratioField = PlannerColumns(100);
            countField.Margin = monitorField.Margin = new Padding(0, 0, 10, 0);
            PlannerAdd(countField, PlannerLabel("Clients", true));
            PlannerAdd(countField, counts);
            plannerCenter = PlannerCombo("Main monitor");
            plannerRatio = PlannerCombo("Window ratio");
            CompanionUi.StyleCombo(plannerCenter);
            CompanionUi.StyleCombo(plannerRatio);
            plannerRatio.Items.AddRange(new[] { "Fill available space", "16:9  ·  Widescreen", "4:3  ·  Classic" });
            plannerRatio.SelectedIndex = 0;
            plannerCenter.SelectedIndexChanged += (sender, args) => {
                if (plannerSyncing || squadLoading || plannerCenter.SelectedIndex < 0) return;
                plannerMain = plannerDisplays[plannerCenter.SelectedIndex];
                SelectPlannerLayout(plannerPreset.HasValue ? plannerPreset.ToString() : "CenterSides");
            };
            plannerRatio.SelectedIndexChanged += (sender, args) => {
                if (plannerSyncing || squadLoading) return;
                MarkSquadEdited();
                ratioChosen = true;
                RefreshPresetPositions();
                UpdatePlannerView();
            };
            PlannerAdd(monitorField, PlannerLabel("Main monitor", true));
            PlannerAdd(monitorField, plannerCenter);
            PlannerAdd(ratioField, PlannerLabel("Window ratio", true));
            PlannerAdd(ratioField, plannerRatio);
            settings.Controls.Add(countField, 0, 0);
            settings.Controls.Add(monitorField, 1, 0);
            settings.Controls.Add(ratioField, 2, 0);
            PlannerAdd(panel, settings);

            var presets = PlannerColumns(24, 24, 18, 17, 17);
            presets.AutoSize = false;
            presets.Height = 54;
            presets.Padding = new Padding(9, 0, 9, 0);
            presets.BackColor = PlannerNavy;
            presets.RowStyles[0] = new RowStyle(SizeType.Percent, 100);
            foreach (var button in new[] {
                new PlannerPresetButton("CenterSides", "Center + sides"),
                new PlannerPresetButton("MainStrip", "Main + strip"),
                new PlannerPresetButton("Grid", "Grid"),
                new PlannerPresetButton("Rows", "Rows"),
                new PlannerPresetButton("Columns", "Columns") }) {
                var choice = button;
                button.Click += (sender, args) => SelectPlannerLayout(choice.Mode);
                presets.Controls.Add(button, presetButtons.Count, 0);
                presetButtons.Add(button);
            }
            PlannerAdd(panel, presets);

            monitorMap = new MultiboxMonitorMap { Dock = DockStyle.Top, Height = 300, Margin = Padding.Empty };
            monitorMap.SlotSelected += number => {
                if (number >= 1 && number <= plannerSlots.Count) { plannerSelected = number - 1; UpdatePlannerView(); }
            };
            monitorMap.MonitorSelected += monitor => {
                if (plannerSelected >= plannerSlots.Count || monitor < 0 || monitor >= plannerDisplays.Count ||
                    PlannerSpanDisplays().Contains(monitor) || IsSpanSlot(plannerSlots[plannerSelected])) return;
                plannerSlots[plannerSelected].MonitorPicker.SelectedIndex = monitor + 1;
            };
            monitorMap.SlotsSwapped += SwapPlannerSlots;
            monitorMap.SlotMoved += MovePlannerSlot;
            PlannerAdd(panel, monitorMap);
            var mapBar = PlannerColumns(62, 38);
            mapBar.Padding = new Padding(10, 4, 10, 3);
            mapBar.BackColor = PlannerNavy;
            mapBar.Controls.Add(PlannerLabel("Drag to move · Drop in the center to swap · Drag corners to resize", false), 0, 0);
            plannerSlotSize = PlannerLabel("", false);
            plannerSlotSize.AccessibleName = "Selected slot size";
            plannerSlotSize.TextAlign = ContentAlignment.MiddleRight;
            plannerSlotSize.ForeColor = PlannerText;
            mapBar.Controls.Add(plannerSlotSize, 1, 0);
            PlannerAdd(panel, mapBar);
            PlannerAdd(panel, CreatePlannerSpanPanel());

            var squad = PlannerCard("Clients & monitors");
            squadRows = PlannerTable();
            squadRows.ColumnCount = 3;
            squadRows.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 31));
            squadRows.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 57));
            squadRows.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 43));
            PlannerAdd(squad, squadRows);
            manualNames = CreateCharacterNamesButton(() => plannerSelected < plannerSlots.Count ? plannerSlots[plannerSelected].Client : null);
            manualNames.Margin = new Padding(0, 4, 0, 4);
            PlannerAdd(squad, manualNames);

            var options = PlannerCard("Window settings");
            string savedFullMonitor;
            appSettings.TryGetValue(FullMonitorKey, out savedFullMonitor);
            multiboxFullMonitor = new CheckBox { Text = "Use full monitor (cover taskbar)", AutoSize = true,
                Checked = !string.Equals(savedFullMonitor, bool.FalseString, StringComparison.OrdinalIgnoreCase),
                ForeColor = PlannerText, Margin = new Padding(0, 0, 0, 2) };
            multiboxFullMonitor.AccessibleDescription = "Clear to reserve the taskbar area on each monitor.";
            multiboxFullMonitor.CheckedChanged += (sender, args) => {
                if (squadLoading) return;
                if (SquadActive) MarkSquadEdited();
                else {
                    appSettings[FullMonitorKey] = multiboxFullMonitor.Checked.ToString();
                    SaveConfig();
                }
                RefreshPresetPositions();
                UpdatePlannerView();
            };
            PlannerAdd(options, multiboxFullMonitor);
            taskbarAutoHide = new CheckBox { Text = "Auto-hide all Windows taskbars", AutoSize = true,
                AutoCheck = false, ForeColor = PlannerText, Margin = new Padding(0, 3, 0, 1) };
            const string taskbarHelp = "Windows setting for all apps and monitors. Move the pointer to the screen edge to reveal the taskbar. Clear this option to turn auto-hide off.";
            taskbarAutoHide.AccessibleDescription = taskbarHelp;
            uiToolTips.SetToolTip(taskbarAutoHide, taskbarHelp);
            // Reading the current setting or switching squads can never change Windows.
            taskbarAutoHide.Click += (sender, args) => {
                try {
                    MultiboxTaskbar.SetAutoHide(!taskbarAutoHide.Checked);
                    RefreshDisplayControls(ReadDisplays());
                    MultiboxClients();
                }
                catch (Exception ex) { SetMultiboxResult("Taskbar setting unavailable. " + ex.Message); }
                finally { ReadTaskbarOption(); }
            };
            PlannerAdd(options, taskbarAutoHide);
            PlannerAdd(options, PlannerLabel("Affects all apps, even after exit", false));
            multiboxTitles = new CheckBox { Text = "Remove Title Bars", AutoSize = true, ForeColor = PlannerText, Margin = new Padding(0, 3, 0, 6) };
            multiboxTitles.CheckedChanged += (sender, args) => {
                if (squadLoading) return;
                MarkSquadEdited();
                UpdatePlannerView();
            };
            PlannerAdd(options, multiboxTitles);
            var keepLayout = new CheckBox { Text = "Keep layout after Exit Companion", AutoSize = true,
                Checked = KeepMultiboxLayoutOnExit, ForeColor = PlannerText, Margin = new Padding(0, 0, 0, 4) };
            const string keepHelp = "Keep arranged windows in place on exit. Reopen Multibox and choose Restore windows while the same WoW clients are still running.";
            keepLayout.AccessibleDescription = keepHelp;
            uiToolTips.SetToolTip(keepLayout, keepHelp);
            keepLayout.CheckedChanged += (sender, args) => {
                if (keepLayout.Checked == KeepMultiboxLayoutOnExit) return;
                try { SetKeepMultiboxLayoutOnExit(keepLayout.Checked); }
                catch (Exception ex) {
                    keepLayout.Checked = KeepMultiboxLayoutOnExit;
                    SetMultiboxResult("Could not save the exit preference. Check write access to the Companion settings folder and try again. " + ex.Message);
                }
            };

            PlannerAdd(options, keepLayout);
            multiboxApply = CreateButton("Apply layout", 0, 0, 125, 34, cBtnPrimaryBg, PlannerGold, PlannerGold);
            multiboxRestore = CreateButton("Restore windows", 0, 0, 125, 34, PlannerField, PlannerText, PlannerLine);
            multiboxApply.Click += (sender, args) => ApplyMultiboxLayout();
            multiboxRestore.Click += (sender, args) => {
                try { RestoreMultiboxSession(); SetMultiboxResult("Restored arranged windows."); }
                catch (Exception ex) { SetMultiboxResult("Could not finish the restore. " + ex.Message); }
                MultiboxClients();
            };
            var actions = DashboardButtonRow(new Control[] { multiboxApply, multiboxRestore }, 34);
            actions.BackColor = PlannerNavy;
            PlannerAdd(options, actions);
            multiboxResult = PlannerLabel("Assign a running client to a slot to apply this plan.", false);
            multiboxResult.AccessibleName = "Window layout result";
            multiboxResult.ForeColor = PlannerGold;
            PlannerAdd(options, multiboxResult);


            var hover = PlannerCard("Mouse focus");
            AddHoverControls(hover);
            var details = PlannerColumns(100);
            var cards = new[] { squad, options, hover };
            bool? horizontal = null;
            Action arrange = () => {
                if (btnSpanNow == null || btnSpanNow.Height == 0) return;
                float scale = btnSpanNow.Height / (float)DashboardActionHeight;
                bool wide = panel.ClientSize.Width >= 935 * scale;
                int height = (int)Math.Round(Math.Min(420 * scale, Math.Max(220 * scale, panel.ClientSize.Width * 0.29)));
                if (monitorMap.Height != height) monitorMap.Height = height;
                if (horizontal == wide) return;
                horizontal = wide;
                details.SuspendLayout();
                settings.SuspendLayout();
                try {
                    // Compact screens put client counts above the two sizing fields.
                    settings.Controls.Clear();
                    settings.ColumnStyles.Clear();
                    settings.RowStyles.Clear();
                    settings.ColumnCount = wide ? 3 : 2;
                    settings.RowCount = wide ? 1 : 2;
                    foreach (float width in wide ? new float[] { 43, 30, 27 } : new float[] { 50, 50 })
                        settings.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, width));
                    for (int i = 0; i < settings.RowCount; i++) settings.RowStyles.Add(new RowStyle(SizeType.AutoSize));
                    settings.Controls.Add(countField, 0, 0);
                    settings.SetColumnSpan(countField, wide ? 1 : 2);
                    settings.Controls.Add(monitorField, wide ? 1 : 0, wide ? 0 : 1);
                    settings.Controls.Add(ratioField, wide ? 2 : 1, wide ? 0 : 1);
                    details.Controls.Clear();
                    details.ColumnStyles.Clear();
                    details.RowStyles.Clear();
                    details.RowCount = wide ? 1 : 3;
                    details.ColumnCount = wide ? 3 : 1;
                    foreach (float width in wide ? new float[] { 41, 27, 32 } : new float[] { 100 })
                        details.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, width));
                    for (int i = 0; i < details.RowCount; i++) details.RowStyles.Add(new RowStyle(SizeType.AutoSize));
                    for (int i = 0; i < cards.Length; i++) {
                        cards[i].Dock = wide ? DockStyle.Fill : DockStyle.Top;
                        cards[i].Margin = new Padding(0, 0, wide && i < 2 ? (int)(6 * scale) : 0, wide ? 0 : (int)(6 * scale));
                        details.Controls.Add(cards[i], wide ? i : 0, wide ? 0 : i);
                    }
                }
                finally { settings.ResumeLayout(true); details.ResumeLayout(true); }
            };
            PlannerAdd(panel, details);
            panel.SizeChanged += (sender, args) => arrange();
            arrange();
            return panel;
        }
        private void SetMultiboxResult(string message)
        {
            plannerLastAction = message;
            multiboxResult.Text = message;
            AddLog(message);
        }

        private void ReadTaskbarOption()
        {
            try {
                taskbarAutoHide.Checked = MultiboxTaskbar.ReadAutoHide();
                taskbarAutoHide.Enabled = true;
            }
            catch (Exception ex) {
                taskbarAutoHide.Enabled = false;
                uiToolTips.SetToolTip(taskbarAutoHide, "Taskbar settings unavailable. " + ex.Message);
            }
        }

        private void AddHoverControls(TableLayoutPanel squad)
        {
            multiboxHover = new CheckBox { Text = "Hover to activate windows", AutoSize = true,
                Margin = new Padding(0, 14, 0, 2), ForeColor = PlannerText };
            multiboxHover.AccessibleDescription = "Activate the window under the mouse after a short delay. Applies to all Windows apps.";
            multiboxHover.CheckedChanged += (sender, args) => {
                if (!readingHover) ChangeHover(now => now.WithEnabled(multiboxHover.Checked));
            };
            PlannerAdd(squad, multiboxHover);
            hoverDetails = PlannerTable();
            hoverDetails.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            hoverDetails.Margin = new Padding(12, 0, 0, 2);
            plannerDelayText = PlannerLabel("Hover delay · 30 ms (default)", false);
            PlannerAdd(hoverDetails, plannerDelayText);
            plannerDelay = new TrackBar { Dock = DockStyle.Top, Minimum = 0, Maximum = MultiboxWindows.MaxHoverDelayMs,
                Value = MultiboxWindows.DefaultHoverDelayMs, SmallChange = 5, LargeChange = 50, TickStyle = TickStyle.None,
                AutoSize = false, Height = 25, AccessibleName = "Hover delay", BackColor = PlannerNavy, Margin = Padding.Empty };
            hoverDelayTimer = new Timer { Interval = 500 };
            hoverDelayTimer.Tick += (sender, args) => CommitHoverDelay();
            plannerDelay.ValueChanged += (sender, args) => {
                if (readingHover || !multiboxHover.Checked) return;
                hoverDelayPending = true;
                hoverDelayTimer.Stop();
                int ms = RoundedHoverDelay();
                plannerDelayText.Text = HoverDelayCaption((uint)ms);
                hoverResetDelay.Enabled = ms != MultiboxWindows.DefaultHoverDelayMs;
                // Screen readers and keyboard automation may change the control without a release event.
                if ((Control.MouseButtons & MouseButtons.Left) == 0) hoverDelayTimer.Start();
            };
            plannerDelay.MouseUp += (sender, args) => CommitHoverDelay();
            plannerDelay.MouseCaptureChanged += (sender, args) => { if (!plannerDelay.Capture) CommitHoverDelay(); };
            plannerDelay.KeyUp += (sender, args) => CommitHoverDelay();
            PlannerAdd(hoverDetails, plannerDelay);
            hoverResetDelay = CreateButton("Reset to default", 0, 0, 132, 26, PlannerField, PlannerText, PlannerLine);
            hoverResetDelay.Anchor = AnchorStyles.Left;
            hoverResetDelay.Click += (sender, args) => ChangeHover(now => now.WithDelay(MultiboxWindows.DefaultHoverDelayMs));
            PlannerAdd(hoverDetails, hoverResetDelay);
            hoverBringToFront = new CheckBox { Text = "Bring window to front when activated", AutoSize = true,
                ForeColor = PlannerText, Margin = new Padding(0, 5, 0, 3) };
            hoverBringToFront.AccessibleDescription = "Raise the newly activated window above overlapping windows.";
            hoverBringToFront.CheckedChanged += (sender, args) => {
                if (!readingHover) ChangeHover(now => now.WithBringToFront(hoverBringToFront.Checked));
            };
            PlannerAdd(hoverDetails, hoverBringToFront);
            PlannerAdd(squad, hoverDetails);
            PlannerAdd(squad, PlannerLabel("Hover activation applies to all Windows apps.", false));
            hoverRestoreOriginal = CreateButton("Restore original hover settings", 0, 0, 214, 27, PlannerField, PlannerText, PlannerLine);
            hoverRestoreOriginal.Anchor = AnchorStyles.Left;
            hoverRestoreOriginal.Click += (sender, args) => {
                HoverSettings original;
                if (TryReadOriginalHover(out original)) ChangeHover(now => original);
            };
            var hoverActions = new FlowLayoutPanel { Dock = DockStyle.Fill, Margin = Padding.Empty,
                AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = true };
            hoverActions.Controls.Add(hoverRestoreOriginal);
            var focusCheck = CreateButton("Check hover focus", 0, 0, 143, 27, PlannerField, PlannerText, PlannerLine);
            focusCheck.AccessibleDescription = "Check which WoW window is under the pointer and which window is active after five seconds.";
            hoverActions.Controls.Add(focusCheck);
            PlannerAdd(squad, hoverActions);
            var focusTimer = new Timer { Interval = 5000 };
            focusCheck.Click += (sender, args) => {
                if (focusTimer.Enabled) return;
                focusCheck.Enabled = false;
                SetMultiboxResult("Move the pointer over the affected WoW client and leave it there without clicking. Focus will be checked once in 5 seconds.");
                focusTimer.Start();
            };
            focusTimer.Tick += (sender, args) => {
                focusTimer.Stop();
                try { ReportHoverFocus(); }
                catch (Exception ex) { SetMultiboxResult("Hover focus check failed: " + ex.Message); }
                finally { focusCheck.Enabled = true; }
            };

            // Windows settings may be changed by Accessibility settings or another app while Offhand is open.
            var poll = new Timer { Interval = 1000 };
            poll.Tick += (sender, args) => ReadMultiboxHover();
            squad.VisibleChanged += (sender, args) => {
                poll.Enabled = squad.Visible && dashboardPage == DashboardPage.Multibox;
            };
            Activated += (sender, args) => {
                if (dashboardPage != DashboardPage.Multibox) return;
                ReadMultiboxHover();
                ReadTaskbarOption();
            };
            squad.Disposed += (sender, args) => { focusTimer.Dispose(); poll.Dispose(); hoverDelayTimer.Dispose(); };
        }

        private string DescribeFocusClient(WoWClientWindow client)
        {
            if (client == null) return "outside detected WoW clients";
            int index = plannerSlots.FindIndex(slot => client.SameWindow(slot.Client));
            return "WoW PID " + client.Pid + (index < 0 ? " (unassigned)" : " (slot " + (index + 1) + ")");
        }

        private void ReportHoverFocus()
        {
            int processCount;
            var focus = MultiboxWindows.ReadHoverFocus(DiscoverClients(out processCount));
            string summary = focus.UnderPointer == null ? "Pointer outside detected WoW clients."
                : focus.SameTopLevelWindow ? "The WoW client under the pointer is in the foreground."
                : "A different window is in the foreground.";
            string settings;
            try {
                var hover = MultiboxWindows.ReadHoverSettings();
                settings = string.Format("{0}, delay {1} ms, bring to front {2}.",
                    hover.Enabled ? "on" : "off", hover.DelayMs, hover.BringToFront ? "on" : "off");
            }
            catch (Exception ex) { settings = "unavailable (" + ex.Message + ")."; }
            SetMultiboxResult("Hover focus check: " + summary + Environment.NewLine +
                "Under the pointer: " + DescribeFocusClient(focus.UnderPointer) + Environment.NewLine +
                "Foreground: " + DescribeFocusClient(focus.Foreground) + Environment.NewLine + "Windows hover: " + settings);
        }

        private int RoundedHoverDelay()
        {
            return (int)Math.Round(plannerDelay.Value / 5.0) * 5;
        }

        private static string HoverDelayCaption(uint ms)
        {
            return "Hover delay · " + ms + " ms" + (ms == MultiboxWindows.DefaultHoverDelayMs ? " (default)" : "");
        }

        private void CommitHoverDelay()
        {
            hoverDelayTimer.Stop();
            if (!hoverDelayPending || readingHover) return;
            hoverDelayPending = false;
            int ms = RoundedHoverDelay();
            ChangeHover(now => now.Enabled ? now.WithDelay(ms) : now);
        }

        private static bool TryReadOriginalHover(out HoverSettings original)
        {
            string saved;
            appSettings.TryGetValue(OriginalHoverKey, out saved);
            return HoverSettings.TryParse(saved, out original);
        }

        private void ChangeHover(Func<HoverSettings, HoverSettings> change)
        {
            hoverDelayPending = false;
            hoverDelayTimer.Stop();
            try {
                var current = MultiboxWindows.ReadHoverSettings();
                var desired = change(current);
                if (!desired.Equals(current)) {
                    HoverSettings original;
                    if (!TryReadOriginalHover(out original)) {
                        var settings = new Dictionary<string, string>(appSettings);
                        settings[OriginalHoverKey] = current.ToString();
                        PreferenceFile.Write(configPath, settings);
                        appSettings = settings;
                    }
                    MultiboxWindows.WriteHoverSettings(desired);
                }
            }
            catch (Exception ex) { SetMultiboxResult("Hover settings could not be changed: " + ex.Message); }
            ReadMultiboxHover();
        }

        private void ReadMultiboxHover()
        {
            if (readingHover || IsDisposed || Disposing) return;
            readingHover = true;
            try {
                var current = MultiboxWindows.ReadHoverSettings();
                hoverReadError = null;
                multiboxHover.Enabled = true;
                multiboxHover.Checked = current.Enabled;
                hoverDetails.Visible = current.Enabled;
                hoverBringToFront.Checked = current.BringToFront;
                if (!current.Enabled) { hoverDelayPending = false; hoverDelayTimer.Stop(); }
                if (!hoverDelayPending) {
                    plannerDelay.Value = (int)Math.Min(current.DelayMs, (uint)plannerDelay.Maximum);
                    plannerDelayText.Text = HoverDelayCaption(current.DelayMs);
                    hoverResetDelay.Enabled = current.DelayMs != MultiboxWindows.DefaultHoverDelayMs;
                }
                HoverSettings original;
                hoverRestoreOriginal.Enabled = TryReadOriginalHover(out original) && !current.Equals(original);
            }
            catch (Exception ex) {
                multiboxHover.Enabled = hoverDetails.Visible = hoverRestoreOriginal.Enabled = false;
                if (hoverReadError != ex.Message) {
                    hoverReadError = ex.Message;
                    SetMultiboxResult("Windows hover settings unavailable: " + ex.Message);
                }
            }
            finally { readingHover = false; }
        }

        private static int PlannerMonitorIndex(MonitorSelection.Display wanted, List<MonitorSelection.Display> available)
        {
            if (wanted == null) return -1;
            int byName = available.FindIndex(d => string.Equals(d.DeviceName, wanted.DeviceName, StringComparison.OrdinalIgnoreCase)
                && string.Equals(d.StableId, wanted.StableId, StringComparison.OrdinalIgnoreCase));
            if (byName >= 0 || string.IsNullOrEmpty(wanted.StableId)) return byName;
            var matching = available.FindAll(d => string.Equals(d.StableId, wanted.StableId, StringComparison.OrdinalIgnoreCase));
            return matching.Count == 1 ? available.IndexOf(matching[0]) : -1;
        }

        private void RefreshMultiboxRows(List<WoWClientWindow> clients, WoWClientWindow selected)
        {
            var displays = uiDisplays ?? new List<MonitorSelection.Display>();
            bool displaysChanged = !MonitorSelection.SameDisplays(plannerDisplays, displays);
            bool workAreaOnly = displaysChanged && MonitorSelection.SameDisplays(plannerDisplays, displays, false);
            bool changed = displaysChanged || plannerClients.Count != clients.Count;
            for (int i = 0; !changed && i < clients.Count; ++i)
                changed = !clients[i].SameWindow(plannerClients[i]) || clients[i].DisplayName != plannerClients[i].DisplayName;
            if (changed || !plannerInitialized) {
                plannerDisplays = new List<MonitorSelection.Display>(displays);
                plannerClients = new List<WoWClientWindow>(clients);
                foreach (var slot in plannerSlots) {
                    int mapped = PlannerMonitorIndex(slot.Monitor, plannerDisplays);
                    slot.Monitor = mapped < 0 ? null : plannerDisplays[mapped];
                    if (!LaunchOrderActive && slot.Client != null) slot.Client = clients.Find(slot.Client.SameWindow);
                }
                if (displaysChanged && !workAreaOnly && !SquadActive) {
                    // A removed display requires an explicit reassignment before Apply.
                    ResetManualPositions();
                    plannerMain = plannerDisplays.Find(display => display.Primary);
                }
                if (!plannerInitialized) {
                    plannerInitialized = true;
                    InitializeSquads();
                }
                else if (displaysChanged && (!workAreaOnly || !multiboxFullMonitor.Checked) &&
                    SquadActive && !squadDirty && !ChangingSquadBlocked()) ActivateSquad(squadKey);
                else if (AutomaticPlan && !plannerCountPinned &&
                    plannerSlots.Count < Math.Min(countButtons.Length, clients.Count)) {
                    // Grow only an unpinned plan. A late launch must never shrink a
                    // five-slot layout to the number of windows already discovered.
                    SetPlannerCount(Math.Min(countButtons.Length, clients.Count), true);
                }
                else {
                    if (LaunchOrderActive) BindSquadClients();
                    if (workAreaOnly && !multiboxFullMonitor.Checked) RefreshPresetPositions();
                    FillPlannerChoices();
                }
            }
            RefreshPlannerSpan(selected);
            UpdatePlannerView();
        }

        private void SetPlannerCount(int count, bool growing = false)
        {
            bool resized = count != plannerSlots.Count;
            // An unpinned plan can grow past five. Use the new size's preset
            // only if the player hasn't rearranged its tiles.
            bool followPreset = growing && plannerPreset.HasValue;
            for (int i = 0; followPreset && i < plannerSlots.Count; i++)
                followPreset = plannerSlots[i].Order == DefaultPlacementOrder(i);
            while (plannerSlots.Count > count) plannerSlots.RemoveAt(plannerSlots.Count - 1);
            while (plannerSlots.Count < count) {
                int i = plannerSlots.Count;
                var areas = PlannerAreas();
                var available = plannerDisplays.FindAll(d => !areas[plannerDisplays.IndexOf(d)].IsEmpty);
                var monitor = available.Count == 0 ? null : available[i % available.Count];
                if (growing && plannerCustom)
                    monitor = available.Find(d => !plannerSlots.Exists(slot => slot.Monitor == d));
                plannerSlots.Add(new PlannerSlot { Order = i, Monitor = monitor });
            }
            plannerSelected = Math.Min(plannerSelected, count - 1);
            if (LaunchOrderActive && resized) {
                squadLaunches.Resize(count);
                BindSquadClients();
            }
            RebuildPlannerRows();
            if (LaunchOrderActive && resized) RefreshPlannerSpan(clientSelection.Current);
            if (growing && !followPreset) {
                // Preserve swaps, custom geometry and the chosen aspect mode.
                RefreshPresetPositions();
            }
            else {
                string mode = plannerPreset.HasValue ? plannerPreset.ToString() : plannerLayout.ToString();
                if (count == 5 && !PlannerSpanEnabled && !plannerPreset.HasValue) mode = "CenterSides";
                SelectPlannerLayout(mode);
            }
            FillPlannerChoices();
            QueueDashboardFit();
        }

        private void RebuildPlannerRows()
        {
            plannerSyncing = true;
            squadRows.SuspendLayout();
            try {
                while (squadRows.Controls.Count > 0) squadRows.Controls[0].Dispose();
                squadRows.RowStyles.Clear();
                squadRows.RowCount = 1;
                squadRows.RowStyles.Add(new RowStyle(SizeType.AutoSize));
                squadRows.Controls.Add(PlannerLabel("Client", false), 1, 0);
                squadRows.Controls.Add(PlannerLabel("Monitor", false), 2, 0);
                for (int i = 0; i < plannerSlots.Count; i++) {
                    int index = i, number = i + 1;
                    var slot = plannerSlots[i];
                    Color accent = MultiboxMonitorMap.SlotColor(number);
                    slot.Badge = CreateButton(number.ToString(), 0, 0, 27, 24, PlannerField, accent, PlannerLine);
                    slot.Badge.Margin = new Padding(0, 2, 3, 2);
                    slot.Badge.Dock = DockStyle.Fill;
                    slot.Badge.AccessibleName = "Select slot " + number;
                    slot.Badge.Click += (sender, args) => { plannerSelected = index; UpdatePlannerView(); };
                    slot.ClientPicker = PlannerCombo("Client for slot " + number);
                    slot.MonitorPicker = PlannerCombo("Monitor for slot " + number);
                    CompanionUi.StyleCombo(slot.ClientPicker, null, () => LaunchLabelColor(index));
                    slot.ClientPicker.DropDown += (sender, args) => FitCharacterDropDown(slot.ClientPicker);
                    CompanionUi.StyleCombo(slot.MonitorPicker);
                    slot.ClientPicker.SelectedIndexChanged += (sender, args) => {
                        if (plannerSyncing || LaunchOrderActive) return;
                        var choice = slot.ClientPicker.SelectedItem as WoWClientWindow;
                        if (IsSpanSlot(slot) || (choice != null && choice.SameWindow(PlannerSpanClient))) {
                            FillPlannerChoices();
                            return;
                        }
                        slot.Client = choice;
                        plannerSelected = index;
                        if (slot.Client != null) {
                            plannerSyncing = true;
                            try {
                                foreach (var other in plannerSlots) {
                                    if (other == slot || !slot.Client.SameWindow(other.Client)) continue;
                                    other.Client = null;
                                    other.ClientPicker.SelectedIndex = 0;
                                }
                            }
                            finally { plannerSyncing = false; }
                        }
                        UpdatePlannerView();
                    };
                    slot.MonitorPicker.SelectedIndexChanged += (sender, args) => {
                        if (plannerSyncing) return;
                        int monitor = slot.MonitorPicker.SelectedIndex - 1;
                        if (IsSpanSlot(slot) || PlannerSpanDisplays().Contains(monitor)) {
                            FillPlannerChoices();
                            return;
                        }
                        spanFallback = null;
                        if (plannerPreset.HasValue) {
                            plannerPreset = null;
                            plannerCustom = true;
                        }
                        AssignPlannerMonitor(slot, monitor);
                        MarkSquadEdited();
                        plannerLastAction = null;
                        plannerSelected = index;
                        UpdatePlannerView();
                    };
                    squadRows.RowCount++;
                    squadRows.RowStyles.Add(new RowStyle(SizeType.AutoSize));
                    squadRows.Controls.Add(slot.Badge, 0, number);
                    squadRows.Controls.Add(slot.ClientPicker, 1, number);
                    squadRows.Controls.Add(slot.MonitorPicker, 2, number);
                }
            }
            finally { squadRows.ResumeLayout(true); plannerSyncing = false; }
        }

        private static ComboBox PlannerCombo(string name)
        {
            return new ComboBox { AccessibleName = name, DropDownStyle = ComboBoxStyle.DropDownList, Dock = DockStyle.Top,
                MaxDropDownItems = 12, DropDownWidth = 300, Margin = new Padding(1, 2, 1, 2) };
        }

        private void FillPlannerChoices()
        {
            plannerSyncing = true;
            try {
                var areas = PlannerAreas();
                plannerCenter.Items.Clear();
                for (int i = 0; i < plannerDisplays.Count; i++) {
                    var display = plannerDisplays[i];
                    string role = i == PlannerMainhandMonitor ? "Mainhand" : areas[i].IsEmpty ? "Offhand" :
                        display.Bounds.Width + "×" + display.Bounds.Height;
                    plannerCenter.Items.Add("Display " + (i + 1) + (display.Primary ? " · Primary" : "") + " · " + role);
                }
                plannerCenter.SelectedIndex = PlannerMainhandMonitor >= 0 ? PlannerMainhandMonitor : MainDisplayIndex(areas);
                plannerCenter.Enabled = !PlannerSpanEnabled && plannerCenter.SelectedIndex >= 0;
                for (int n = 0; n < plannerSlots.Count; n++) {
                    var slot = plannerSlots[n];
                    slot.ClientPicker.Enabled = !LaunchOrderActive && !IsSpanSlot(slot);
                    slot.MonitorPicker.Enabled = !IsSpanSlot(slot);
                    slot.ClientPicker.BeginUpdate();
                    slot.MonitorPicker.BeginUpdate();
                    try {
                        slot.ClientPicker.Items.Clear();
                        if (LaunchOrderActive) {
                            string state = slot.Client == null ? " · Waiting" : SquadActive ? "" : " · Running";
                            slot.ClientPicker.Items.Add(SquadLabel(n) + state);
                            slot.ClientPicker.SelectedIndex = 0;
                        }
                        else {
                            slot.ClientPicker.Items.Add(plannerClients.Count == 0 ? "No clients running" : "Choose client");
                            foreach (var client in plannerClients) slot.ClientPicker.Items.Add(client);
                            slot.ClientPicker.SelectedIndex = slot.Client == null ? 0 : plannerClients.FindIndex(slot.Client.SameWindow) + 1;
                        }
                        slot.MonitorPicker.Items.Clear();
                        slot.MonitorPicker.Items.Add(IsSpanSlot(slot) ? "Offhand span" : "Unassigned");
                        for (int i = 0; i < plannerDisplays.Count; i++)
                            slot.MonitorPicker.Items.Add("Display " + (i + 1) + (string.IsNullOrWhiteSpace(plannerDisplays[i].FriendlyName)
                                ? "" : " · " + plannerDisplays[i].FriendlyName));
                        slot.MonitorPicker.SelectedIndex = IsSpanSlot(slot) ? 0 : PlannerMonitorIndex(slot.Monitor, plannerDisplays) + 1;
                    }
                    finally { slot.ClientPicker.EndUpdate(); slot.MonitorPicker.EndUpdate(); }
                }
            }
            finally { plannerSyncing = false; }
        }

        private bool IsSpanSlot(PlannerSlot slot)
        {
            return PlannerSpanEnabled && plannerSlots.Count > 0 && slot == plannerSlots[PlannerOffhandIndex];
        }

        private PlannerFit WindowFit { get { return (PlannerFit)Math.Max(0, plannerRatio.SelectedIndex); } }

        private List<Rectangle> PlannerAreas()
        {
            var reserved = PlannerSpanDisplays();
            var areas = new List<Rectangle>();
            for (int i = 0; i < plannerDisplays.Count; i++) {
                var display = plannerDisplays[i];
                areas.Add(reserved.Contains(i) ? Rectangle.Empty :
                    multiboxFullMonitor.Checked ? display.Bounds : display.WorkArea);
            }
            return areas;
        }

        private int MainDisplayIndex(List<Rectangle> areas)
        {
            int index = PlannerMonitorIndex(plannerMain, plannerDisplays);
            if (index >= 0 && !areas[index].IsEmpty) return index;
            for (int i = 0; i < plannerDisplays.Count; i++)
                if (plannerDisplays[i].Primary && !areas[i].IsEmpty) return i;
            return areas.FindIndex(area => !area.IsEmpty);
        }

        // The layout engine visits the main tile, then each stack from top
        // to bottom. Keep launch numbers stable when placing 3/4 and 1/5.
        private static readonly int[] AutomaticFiveOrder = { 3, 0, 1, 2, 4 };

        private int DefaultPlacementOrder(int index)
        {
            if (AutomaticPlan && plannerPreset == PlannerPreset.CenterSides && plannerSlots.Count == AutomaticFiveOrder.Length)
                return AutomaticFiveOrder[index];
            int main = plannerPreset.HasValue ? PlannerOffhandIndex : 0;
            return index == main ? 0 : index < main ? index + 1 : index;
        }

        private void SelectPlannerLayout(string mode)
        {
            spanFallback = null;
            MarkSquadEdited();
            PlannerPreset special;
            plannerPreset = Enum.TryParse(mode, out special) ? special : (PlannerPreset?)null;
            if (!plannerPreset.HasValue) plannerLayout = (MultiboxLayout)Enum.Parse(typeof(MultiboxLayout), mode);
            plannerCustom = false;
            plannerLastAction = null;
            for (int i = 0; i < plannerSlots.Count; i++) {
                plannerSlots[i].Order = DefaultPlacementOrder(i);
                plannerSlots[i].Manual = null;
            }
            if (!ratioChosen) {
                plannerSyncing = true;
                try {
                    plannerRatio.SelectedIndex = plannerPreset == PlannerPreset.CenterSides && !AutomaticPlan ? (int)PlannerFit.Wide
                        : plannerPreset == PlannerPreset.MainStrip ? (int)PlannerFit.Classic : (int)PlannerFit.Fill;
                }
                finally { plannerSyncing = false; }
            }
            RefreshPresetPositions();
            UpdatePlannerView();
        }

        private void RefreshPresetPositions()
        {
            if (!plannerPreset.HasValue || plannerSlots.Count == 0) return;
            var areas = PlannerAreas();
            int center = MainDisplayIndex(areas);
            if (center < 0) return;
            var slots = plannerSlots.FindAll(slot => !IsSpanSlot(slot));
            slots.Sort((a, b) => a.Order.CompareTo(b.Order));
            Rectangle? spannedMain = null;
            if (PlannerMainhandMonitor >= 0) {
                var game = plannerDisplays[PlannerMainhandMonitor];
                spannedMain = multiboxFullMonitor.Checked ? game.Bounds : game.WorkArea;
            }
            var bounds = MultiboxGeometry.Preset(areas, center, slots.Count, plannerPreset.Value, WindowFit, spannedMain);
            for (int i = 0; i < slots.Count; i++) {
                int index = areas.FindIndex(area => area.Contains(bounds[i]));
                slots[i].Monitor = index < 0 ? null : plannerDisplays[index];
                slots[i].Manual = bounds[i];
            }
            FillPlannerChoices();
        }

        private void SwapPlannerSlots(int first, int second)
        {
            if (first < 1 || first > plannerSlots.Count || second < 1 || second > plannerSlots.Count || first == second) return;
            var a = plannerSlots[first - 1];
            var b = plannerSlots[second - 1];
            if (IsSpanSlot(a) || IsSpanSlot(b)) return;
            spanFallback = null;
            MarkSquadEdited();
            var monitor = a.Monitor;
            var manual = a.Manual;
            int order = a.Order;
            a.Monitor = b.Monitor;
            a.Manual = b.Manual;
            a.Order = b.Order;
            b.Monitor = monitor;
            b.Manual = manual;
            b.Order = order;
            plannerSelected = first - 1;
            plannerLastAction = null;
            FillPlannerChoices();
            UpdatePlannerView();
        }

        private void MovePlannerSlot(int number, int display, Rectangle bounds)
        {
            if (number < 1 || number > plannerSlots.Count || display < 0 || display >= plannerDisplays.Count
                || bounds.Width < 1 || bounds.Height < 1 || !PlannerAreas()[display].Contains(bounds)) return;
            var slot = plannerSlots[number - 1];
            if (IsSpanSlot(slot)) return;
            spanFallback = null;
            MarkSquadEdited();
            // Keep every neighboring tile exactly where it was when the user began editing.
            foreach (var tile in PlannedRectangles())
                if (tile.Number > 0) plannerSlots[tile.Number - 1].Manual = tile.Bounds;
            plannerCustom = true;
            plannerPreset = null;
            slot.Monitor = plannerDisplays[display];
            slot.Manual = bounds;
            plannerLastAction = null;
            plannerSelected = number - 1;
            FillPlannerChoices();
            UpdatePlannerView();
        }

        private void AssignPlannerMonitor(PlannerSlot slot, int monitor)
        {
            slot.Monitor = monitor < 0 ? null : plannerDisplays[monitor];
            slot.Manual = null;
            // A picker assignment has no drop coordinates. Retile its destination
            // to make room, keeping hand-placed windows on other displays intact.
            if (slot.Monitor != null)
                foreach (var other in plannerSlots)
                    if (!IsSpanSlot(other) && other.Monitor == slot.Monitor) other.Manual = null;
        }

        private void OnPlannerSpanChanged()
        {
            if (squadLoading || plannerSlots.Count == 0) return;
            var main = PlannerSpanClient;
            if (PlannerSpanEnabled && !LaunchOrderActive) {
                var first = plannerSlots[PlannerOffhandIndex];
                if (main != null) {
                    var existing = plannerSlots.Find(row => main.SameWindow(row.Client));
                    if (existing != null && existing != first) existing.Client = first.Client;
                }
                first.Client = main;
            }
            if (plannerPreset.HasValue) RefreshPresetPositions();
            else RedirectSpanConflicts();
            FillPlannerChoices();
            UpdatePlannerView();
            QueueDashboardFit();
        }

        private void ResetManualPositions()
        {
            spanFallback = null;
            plannerPreset = null;
            plannerCustom = false;
            foreach (var row in plannerSlots) row.Manual = null;
        }

        private List<MultiboxMonitorMap.Slot> PlannedRectangles()
        {
            var result = new List<MultiboxMonitorMap.Slot>();
            var areas = PlannerAreas();
            var reserved = PlannerSpanDisplays();
            for (int i = 0; i < plannerDisplays.Count; ++i) {
                if (reserved.Contains(i)) {
                    string role = i == PlannerMainhandMonitor ? "Mainhand" : "Offhand";
                    var owner = PlannerSpanClient;
                    string character = LaunchOrderActive && !PlannerSquadSpanMismatch ? SquadLabel(PlannerOffhandIndex) :
                        owner == null ? "" : owner.DisplayName;
                    result.Add(new MultiboxMonitorMap.Slot { Number = 0, MonitorIndex = i, IsOffhand = true,
                        ClassColor = PlannerSquadSpanMismatch ? Color.Empty : SquadAccent(PlannerOffhandIndex),
                        Label = character.Length == 0 ? role : role + " · " + character, Bounds = plannerDisplays[i].Bounds });
                    continue;
                }
                var assigned = plannerSlots.FindAll(slot => !IsSpanSlot(slot) && slot.Monitor == plannerDisplays[i]);
                if (assigned.Count == 0) continue;
                var area = areas[i];
                if (area.Width < assigned.Count || area.Height < assigned.Count) continue;
                assigned.Sort((a, b) => a.Order.CompareTo(b.Order));
                var bounds = MultiboxWindows.Slots(area, assigned.Count, plannerLayout);
                for (int n = 0; n < assigned.Count; n++) {
                    var slot = assigned[n];
                    int number = plannerSlots.IndexOf(slot) + 1;
                    string caption = LaunchOrderActive
                        ? (!SquadActive && slot.Client == null ? "Waiting" : SquadLabel(number - 1))
                        : slot.Client == null ? "Slot " + number : slot.Client.DisplayName;
                    Rectangle target = slot.Manual.HasValue
                        ? MultiboxGeometry.Move(slot.Manual.Value, area, new Rectangle[0], 0, WindowFit)
                        : MultiboxGeometry.Fit(bounds[n], WindowFit);
                    result.Add(new MultiboxMonitorMap.Slot { Number = number, MonitorIndex = i, Bounds = target,
                        Label = caption, ClassColor = SquadAccent(number - 1) });
                }
            }
            return result;
        }

        private void UpdatePlannerView()
        {
            if (squadLoading) return;
            UpdateSquadStatus();
            for (int i = 0; i < countButtons.Length; i++) {
                bool chosen = plannerSlots.Count == i + 1;
                countButtons[i].Enabled = (!plannerSpanActive && spanVerificationTimer == null) ||
                    OffhandIndexFor(i + 1) == PlannerOffhandIndex;
                countButtons[i].BackColor = chosen ? PlannerGold : PlannerField;
                countButtons[i].ForeColor = chosen ? PlannerNavy : PlannerText;
                countButtons[i].FlatAppearance.BorderColor = chosen ? PlannerGold : PlannerLine;
            }
            foreach (var preset in presetButtons) {
                string mode = plannerPreset.HasValue ? plannerPreset.ToString() : plannerLayout.ToString();
                preset.Chosen = !plannerCustom && preset.Mode == mode;
                preset.FlatAppearance.BorderColor = preset.Chosen ? PlannerGold : PlannerLine;
                preset.AccessibleDescription = preset.Chosen ? "Selected layout" : "Select this layout";
                preset.Invalidate();
            }
            for (int i = 0; i < plannerSlots.Count; ++i) {
                var row = plannerSlots[i];
                Color accent = SquadAccent(i);
                row.Badge.ForeColor = accent.IsEmpty ? MultiboxMonitorMap.SlotColor(i + 1) : accent;
                row.Badge.FlatAppearance.BorderColor = i == plannerSelected ? row.Badge.ForeColor : PlannerLine;
            }
            var rectangles = PlannedRectangles();
            var selected = rectangles.Find(rect => rect.Number == plannerSelected + 1);
            plannerSlotSize.Text = selected == null ? "" : string.Format("Slot {0} · {1} × {2} px ({3})",
                selected.Number, selected.Bounds.Width, selected.Bounds.Height,
                multiboxTitles.Checked ? "borderless game area" : "outer window");
            if (PlannerSpanEnabled && plannerSelected == PlannerOffhandIndex)
                plannerSlotSize.Text = "Slot " + PlannerOffhandNumber + "  ·  Offhand span";
            monitorMap.CoverTaskbar = multiboxFullMonitor.Checked;
            monitorMap.FitMode = WindowFit;
            monitorMap.SetScene(plannerDisplays, rectangles, plannerSelected + 1, plannerCenter.SelectedIndex);
            var active = plannerSlots.FindAll(slot => !IsSpanSlot(slot) && slot.Client != null);
            string reason = remoteState != RemoteDesktop.State.Local ? "Window placement requires a local Windows session."
                : PlannerSquadSpanMismatch ? "Restore Offhand before applying this layout."
                : SquadActive && plannerSlots.Exists(slot => !IsSpanSlot(slot) && slot.Monitor == null)
                    ? "A saved monitor is missing. Reassign it or choose a layout."
                : LaunchOrderActive && active.Count == 0 ? (PlannerSpanEnabled && PlannerSpanClient != null
                    ? (plannerSpanActive ? "Offhand controls slot " : "Use Span Offhand for slot ") + PlannerOffhandNumber + "."
                    : "Start WoW in launch order. Apply layout when the windows are ready.")
                : active.Count == 0 ? "Assign a running client to a slot to apply this plan."
                : active.Exists(slot => !rectangles.Exists(tile => tile.Number == plannerSlots.IndexOf(slot) + 1)) ? "Choose a monitor for each assigned client."
                : active.Exists(slot => !CanArrangeMultiboxClient(slot.Client) || slot.Client.SameWindow(PlannerSpanClient)) ? "Restore the client in Setup before arranging it here."
                : null;
            multiboxApply.Enabled = reason == null;
            uiToolTips.SetToolTip(multiboxApply, reason ?? "Place the assigned windows in the numbered slots.");
            multiboxRestore.Enabled = MultiboxRestorePending || plannerClients.Exists(multiboxWindows.HasChanges);
            if (multiboxRestore.Enabled && active.Count == 0)
                reason = "Choose Restore windows to return the arranged clients to their original positions and frames.";
            multiboxResult.Text = reason == null ? plannerLastAction ?? ("Ready to place " + active.Count + (active.Count == 1 ? " window." : " windows."))
                : string.IsNullOrEmpty(plannerLastAction) ? reason : reason + Environment.NewLine + plannerLastAction;
        }

        private void ApplyMultiboxLayout()
        {
            var bound = plannerSlots.FindAll(slot => !IsSpanSlot(slot) && slot.Client != null);
            var clients = bound.ConvertAll(slot => slot.Client);
            var displays = plannerDisplays;
            var rectangles = PlannedRectangles();
            int placed = 0;
            var warnings = new List<string>();
            string result;
            try {
                if (bound.Count == 0) return;
                if (RemoteDesktop.Read() != RemoteDesktop.State.Local)
                    throw new InvalidOperationException("Window placement requires a local Windows session.");
                if (!MonitorSelection.SameDisplays(displays, ReadDisplays()))
                    throw new InvalidOperationException("The displays changed. Review the monitor assignments.");
                MultiboxClients();
                if (PlannerSquadSpanMismatch)
                    throw new InvalidOperationException("The active Offhand window changed. Review the layout.");
                var currentPlan = PlannedRectangles();
                for (int i = 0; i < bound.Count; i++) {
                    int number = plannerSlots.IndexOf(bound[i]) + 1;
                    if (IsSpanSlot(bound[i]) || clients[i].SameWindow(PlannerSpanClient) || !clients[i].SameWindow(bound[i].Client) || !CanArrangeMultiboxClient(clients[i]))
                        throw new InvalidOperationException("Client " + number + " closed or is being managed by Offhand.");
                    var target = rectangles.Find(rect => rect.Number == number);
                    if (target == null || !currentPlan.Exists(rect => rect.Number == number &&
                        rect.Bounds == target.Bounds && rect.MonitorIndex == target.MonitorIndex))
                        throw new InvalidOperationException("Select a connected monitor for slot " + number + ".");
                }
                for (int i = 0; i < bound.Count; i++) {
                    var rect = rectangles.Find(r => r.Number == plannerSlots.IndexOf(bound[i]) + 1);
                    var display = displays[rect.MonitorIndex];
                    Rectangle? fullscreenDisplay = multiboxFullMonitor.Checked ? display.Bounds : (Rectangle?)null;
                    string warning = multiboxWindows.Apply(clients[i], rect.Bounds, multiboxTitles.Checked,
                        fullscreenDisplay, display.WorkArea);
                    if (!string.IsNullOrEmpty(warning) && !warnings.Contains(warning)) warnings.Add(warning);
                    placed++;
                }
                result = "Arranged " + placed + (placed == 1 ? " window." : " windows.");
            }
            catch (Exception ex) { result = "Layout stopped after " + placed + " window(s): " + ex.Message; }
            try { SaveRetainedMultiboxChanges(); }
            catch (Exception ex) {
                warnings.Add("Could not save the original window settings. Keep Companion open and choose Restore windows, or check write access to the settings folder and apply the layout again. " + ex.Message);
            }
            if (warnings.Count > 0) result += Environment.NewLine + string.Join(Environment.NewLine, warnings);
            SetMultiboxResult(result);
            UpdatePlannerView();
        }
    }
}
