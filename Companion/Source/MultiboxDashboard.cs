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
            internal MonitorSelection.Display Monitor;
            internal Button Badge;
            internal ComboBox ClientPicker, MonitorPicker;
        }

        private readonly MultiboxWindows multiboxWindows = new MultiboxWindows();
        private readonly List<PlannerSlot> plannerSlots = new List<PlannerSlot>();
        private List<WoWClientWindow> plannerClients = new List<WoWClientWindow>();
        private List<MonitorSelection.Display> plannerDisplays = new List<MonitorSelection.Display>();
        private bool plannerSyncing, plannerInitialized;
        private int plannerSelected;
        private MultiboxLayout plannerLayout = MultiboxLayout.Grid;
        private readonly Button[] countButtons = new Button[10];
        private readonly List<PlannerPresetButton> presetButtons = new List<PlannerPresetButton>();
        private TableLayoutPanel squadRows;
        private MultiboxMonitorMap monitorMap;
        private CheckBox multiboxTitles, multiboxHover, multiboxFullMonitor;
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
            int width = Math.Min(work.Width, Math.Max(Width, (int)Math.Round(1280 * scale)));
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
            internal MultiboxLayout LayoutMode;
            internal bool Chosen;

            internal PlannerPresetButton(MultiboxLayout mode)
            {
                LayoutMode = mode;
                AccessibleName = mode + " layout";
                AccessibleRole = AccessibleRole.RadioButton;
                FlatStyle = FlatStyle.Flat;
                Dock = DockStyle.Fill;
                BackColor = PlannerField;
                Cursor = Cursors.Hand;
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                base.OnPaint(e);
                int labelHeight = Font.Height + 4;
                int scale = Math.Max(1, Height / 52);
                var shape = new Rectangle(Width / 4, 6 * scale, Width / 2, Math.Max(4, Height - labelHeight - 12 * scale));
                int cols = LayoutMode == MultiboxLayout.Rows ? 1 : 2;
                int rows = LayoutMode == MultiboxLayout.Columns ? 1 : 2;
                using (var fill = new SolidBrush(Chosen ? PlannerGold : PlannerMuted)) {
                    for (int r = 0; r < rows; r++)
                        for (int c = 0; c < cols; c++) {
                            int x = shape.Width * c / cols, y = shape.Height * r / rows;
                            e.Graphics.FillRectangle(fill, shape.Left + x, shape.Top + y,
                                Math.Max(1, shape.Width * (c + 1) / cols - x - 2 * scale),
                                Math.Max(1, shape.Height * (r + 1) / rows - y - 2 * scale));
                        }
                }
                TextRenderer.DrawText(e.Graphics, LayoutMode.ToString(), Font, new Rectangle(0, Height - labelHeight - 2, Width, labelHeight),
                    Chosen ? PlannerGold : PlannerText, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            }
        }

        private TableLayoutPanel CreateMultiboxPanel()
        {
            var panel = PlannerTable();
            panel.AccessibleName = "Multibox window layouts";
            var settings = PlannerCard("How many clients?");
            var counts = PlannerTable();
            counts.ColumnCount = 5;
            counts.RowCount = 2;
            for (int i = 0; i < 5; i++) counts.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 20));
            for (int i = 0; i < 2; i++) counts.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            for (int i = 0; i < countButtons.Length; i++) {
                int count = i + 1;
                var button = CreateButton(count.ToString(), 0, 0, 32, 30, PlannerField, PlannerText, PlannerLine);
                button.Dock = DockStyle.Top;
                button.Margin = new Padding(1);
                button.AccessibleName = "Slot count " + count;
                button.Click += (sender, args) => SetPlannerCount(count);
                countButtons[i] = button;
                counts.Controls.Add(button, i % 5, i / 5);
            }
            PlannerAdd(settings, counts);
            var presetHeading = PlannerLabel("Pick a layout", true);
            presetHeading.Margin = new Padding(0, 15, 0, 8);
            PlannerAdd(settings, presetHeading);
            var presets = new TableLayoutPanel { ColumnCount = 3, RowCount = 1, Dock = DockStyle.Top, Height = 54, Margin = Padding.Empty };
            foreach (MultiboxLayout mode in Enum.GetValues(typeof(MultiboxLayout))) {
                var button = new PlannerPresetButton(mode);
                button.Margin = new Padding(1);
                presets.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f / 3));
                button.Click += (sender, args) => { plannerLayout = button.LayoutMode; UpdatePlannerView(); };
                presets.Controls.Add(button, presetButtons.Count, 0);
                presetButtons.Add(button);
            }
            PlannerAdd(settings, presets);

            var screens = PlannerCard("Your screens");
            monitorMap = new MultiboxMonitorMap { Dock = DockStyle.Top, Height = 215, Margin = Padding.Empty };
            monitorMap.SlotSelected += number => {
                if (number >= 1 && number <= plannerSlots.Count) { plannerSelected = number - 1; UpdatePlannerView(); }
            };
            monitorMap.MonitorSelected += monitor => {
                if (plannerSelected >= plannerSlots.Count || monitor < 0 || monitor >= plannerDisplays.Count) return;
                plannerSlots[plannerSelected].MonitorPicker.SelectedIndex = monitor + 1;
            };
            PlannerAdd(screens, monitorMap);
            PlannerAdd(screens, PlannerLabel("Select a numbered slot, then click a monitor heading to move it.", false));
            string savedFullMonitor;
            appSettings.TryGetValue(FullMonitorKey, out savedFullMonitor);
            multiboxFullMonitor = new CheckBox { Text = "Use full monitor (cover taskbar)", AutoSize = true,
                Checked = !string.Equals(savedFullMonitor, bool.FalseString, StringComparison.OrdinalIgnoreCase),
                ForeColor = PlannerText, Margin = new Padding(0, 7, 0, 2) };
            multiboxFullMonitor.AccessibleDescription = "Clear to reserve the taskbar area on each monitor.";
            multiboxFullMonitor.CheckedChanged += (sender, args) => {
                appSettings[FullMonitorKey] = multiboxFullMonitor.Checked.ToString();
                SaveConfig();
                UpdatePlannerView();
            };
            PlannerAdd(screens, multiboxFullMonitor);
            PlannerAdd(screens, PlannerLabel("A single borderless window can cover the taskbar. Framed and tiled windows use the selected area.", false));
            plannerSlotSize = PlannerLabel("", false);
            plannerSlotSize.AccessibleName = "Selected slot size";
            plannerSlotSize.ForeColor = PlannerText;
            PlannerAdd(screens, plannerSlotSize);

            var squad = PlannerCard("Your squad");
            squadRows = PlannerTable();
            squadRows.ColumnCount = 3;
            squadRows.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 31));
            squadRows.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 57));
            squadRows.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 43));
            PlannerAdd(squad, squadRows);
            var names = CreateCharacterNamesButton(() => plannerSelected < plannerSlots.Count ? plannerSlots[plannerSelected].Client : null);
            names.Margin = new Padding(0, 4, 0, 4);
            PlannerAdd(squad, names);
            AddHoverControls(squad);
            multiboxTitles = new CheckBox { Text = "Remove Title Bars", AutoSize = true, ForeColor = PlannerText, Margin = new Padding(0, 3, 0, 8) };
            multiboxTitles.CheckedChanged += (sender, args) => UpdatePlannerView();
            PlannerAdd(squad, multiboxTitles);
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
            PlannerAdd(squad, keepLayout);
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
            PlannerAdd(squad, actions);
            multiboxResult = PlannerLabel("Assign a running client to a slot to apply this plan.", false);
            multiboxResult.AccessibleName = "Window layout result";
            multiboxResult.ForeColor = PlannerGold;
            PlannerAdd(squad, multiboxResult);

            var cards = new[] { settings, screens, squad };
            bool? horizontal = null;
            Action arrange = () => {
                float scale = btnSpanNow.Height / (float)DashboardActionHeight;
                bool wide = panel.ClientSize.Width >= 985 * scale;
                if (horizontal == wide) return;
                horizontal = wide;
                panel.SuspendLayout();
                try {
                    panel.Controls.Clear();
                    panel.ColumnStyles.Clear();
                    panel.RowStyles.Clear();
                    panel.RowCount = wide ? 1 : 3;
                    panel.ColumnCount = wide ? 3 : 1;
                    foreach (float width in wide ? new float[] { 22, 44, 34 } : new float[] { 100 })
                        panel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, width));
                    for (int i = 0; i < panel.RowCount; i++) panel.RowStyles.Add(new RowStyle(SizeType.AutoSize));
                    for (int i = 0; i < cards.Length; i++) {
                        cards[i].Dock = wide ? DockStyle.Fill : DockStyle.Top;
                        cards[i].Margin = new Padding(0, 0, wide && i < 2 ? (int)(8 * scale) : 0, wide ? 0 : (int)(6 * scale));
                        panel.Controls.Add(cards[i], wide ? i : 0, wide ? 0 : i);
                    }
                }
                finally { panel.ResumeLayout(true); }
            };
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
            Activated += (sender, args) => { if (dashboardPage == DashboardPage.Multibox) ReadMultiboxHover(); };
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

        private void RefreshMultiboxRows(List<WoWClientWindow> clients, WoWClientWindow unused)
        {
            var displays = uiDisplays ?? new List<MonitorSelection.Display>();
            bool changed = !MonitorSelection.SameDisplays(plannerDisplays, displays) || plannerClients.Count != clients.Count;
            for (int i = 0; !changed && i < clients.Count; ++i)
                changed = !clients[i].SameWindow(plannerClients[i]) || clients[i].DisplayName != plannerClients[i].DisplayName;
            if (changed || !plannerInitialized) {
                plannerDisplays = new List<MonitorSelection.Display>(displays);
                plannerClients = new List<WoWClientWindow>(clients);
                foreach (var slot in plannerSlots) {
                    int mapped = PlannerMonitorIndex(slot.Monitor, plannerDisplays);
                    slot.Monitor = mapped < 0 ? null : plannerDisplays[mapped];
                    if (slot.Client != null) slot.Client = clients.Find(slot.Client.SameWindow);
                }
                if (!plannerInitialized) {
                    plannerInitialized = true;
                    SetPlannerCount(Math.Min(10, Math.Max(1, clients.Count)));
                }
                else FillPlannerChoices();
            }
            UpdatePlannerView();
        }

        private void SetPlannerCount(int count)
        {
            while (plannerSlots.Count > count) plannerSlots.RemoveAt(plannerSlots.Count - 1);
            while (plannerSlots.Count < count) {
                int i = plannerSlots.Count;
                plannerSlots.Add(new PlannerSlot { Monitor = plannerDisplays.Count == 0 ? null : plannerDisplays[i % plannerDisplays.Count] });
            }
            plannerSelected = Math.Min(plannerSelected, count - 1);
            RebuildPlannerRows();
            FillPlannerChoices();
            UpdatePlannerView();
            QueueDashboardFit(true);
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
                    CompanionUi.StyleCombo(slot.ClientPicker);
                    slot.ClientPicker.DropDown += (sender, args) => FitCharacterDropDown(slot.ClientPicker);
                    CompanionUi.StyleCombo(slot.MonitorPicker);
                    slot.ClientPicker.SelectedIndexChanged += (sender, args) => {
                        if (plannerSyncing) return;
                        slot.Client = slot.ClientPicker.SelectedItem as WoWClientWindow;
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
                        slot.Monitor = monitor < 0 ? null : plannerDisplays[monitor];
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
                foreach (var slot in plannerSlots) {
                    slot.ClientPicker.BeginUpdate();
                    slot.MonitorPicker.BeginUpdate();
                    try {
                        slot.ClientPicker.Items.Clear();
                        slot.ClientPicker.Items.Add(plannerClients.Count == 0 ? "No clients running" : "Choose client");
                        foreach (var client in plannerClients) slot.ClientPicker.Items.Add(client);
                        slot.ClientPicker.SelectedIndex = slot.Client == null ? 0 : plannerClients.FindIndex(slot.Client.SameWindow) + 1;
                        slot.MonitorPicker.Items.Clear();
                        slot.MonitorPicker.Items.Add("Unassigned");
                        for (int i = 0; i < plannerDisplays.Count; i++)
                            slot.MonitorPicker.Items.Add("Display " + (i + 1) + (string.IsNullOrWhiteSpace(plannerDisplays[i].FriendlyName)
                                ? "" : " · " + plannerDisplays[i].FriendlyName));
                        slot.MonitorPicker.SelectedIndex = PlannerMonitorIndex(slot.Monitor, plannerDisplays) + 1;
                    }
                    finally { slot.ClientPicker.EndUpdate(); slot.MonitorPicker.EndUpdate(); }
                }
            }
            finally { plannerSyncing = false; }
        }

        private List<MultiboxMonitorMap.Slot> PlannedRectangles()
        {
            var result = new List<MultiboxMonitorMap.Slot>();
            for (int i = 0; i < plannerDisplays.Count; ++i) {
                var assigned = plannerSlots.FindAll(slot => slot.Monitor == plannerDisplays[i]);
                if (assigned.Count == 0) continue;
                Rectangle area = multiboxFullMonitor.Checked ? plannerDisplays[i].Bounds : plannerDisplays[i].WorkArea;
                if (area.Width < assigned.Count || area.Height < assigned.Count) continue;
                var bounds = MultiboxWindows.Slots(area, assigned.Count, plannerLayout);
                for (int n = 0; n < assigned.Count; n++) {
                    var slot = assigned[n];
                    int number = plannerSlots.IndexOf(slot) + 1;
                    string caption = slot.Client == null ? "Slot " + number : slot.Client.DisplayName;
                    result.Add(new MultiboxMonitorMap.Slot { Number = number, MonitorIndex = i, Bounds = bounds[n], Label = caption });
                }
            }
            return result;
        }

        private void UpdatePlannerView()
        {
            for (int i = 0; i < countButtons.Length; i++) {
                bool chosen = plannerSlots.Count == i + 1;
                countButtons[i].BackColor = chosen ? PlannerGold : PlannerField;
                countButtons[i].ForeColor = chosen ? PlannerNavy : PlannerText;
                countButtons[i].FlatAppearance.BorderColor = chosen ? PlannerGold : PlannerLine;
            }
            foreach (var preset in presetButtons) {
                preset.Chosen = preset.LayoutMode == plannerLayout;
                preset.FlatAppearance.BorderColor = preset.Chosen ? PlannerGold : PlannerLine;
                preset.AccessibleDescription = preset.Chosen ? "Selected layout" : "Select this layout";
                preset.Invalidate();
            }
            for (int i = 0; i < plannerSlots.Count; ++i) {
                var row = plannerSlots[i];
                row.Badge.FlatAppearance.BorderColor = i == plannerSelected ? MultiboxMonitorMap.SlotColor(i + 1) : PlannerLine;
            }
            var rectangles = PlannedRectangles();
            var selected = rectangles.Find(rect => rect.Number == plannerSelected + 1);
            plannerSlotSize.Text = selected == null ? "" : string.Format("Slot {0} · {1} × {2} px ({3})",
                selected.Number, selected.Bounds.Width, selected.Bounds.Height,
                multiboxTitles.Checked ? "borderless game area" : "outer window");
            monitorMap.SetScene(plannerDisplays, rectangles, plannerSelected + 1, -1);
            var active = plannerSlots.FindAll(slot => slot.Client != null);
            string reason = remoteState != RemoteDesktop.State.Local ? "Window placement requires a local Windows session."
                : active.Count == 0 ? "Assign a running client to a slot to apply this plan."
                : active.Exists(slot => slot.Monitor == null) ? "Choose a monitor for each assigned client."
                : active.Exists(slot => !CanArrangeMultiboxClient(slot.Client)) ? "Restore the client in Setup before arranging it here."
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
            var bound = plannerSlots.FindAll(slot => slot.Client != null);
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
                for (int i = 0; i < bound.Count; i++) {
                    int number = plannerSlots.IndexOf(bound[i]) + 1;
                    if (!clients[i].SameWindow(bound[i].Client) || !CanArrangeMultiboxClient(clients[i]))
                        throw new InvalidOperationException("Client " + number + " closed or is being managed by Offhand.");
                    if (!rectangles.Exists(rect => rect.Number == number))
                        throw new InvalidOperationException("Select a connected monitor for slot " + number + ".");
                }
                for (int i = 0; i < bound.Count; i++) {
                    var rect = rectangles.Find(r => r.Number == plannerSlots.IndexOf(bound[i]) + 1);
                    Rectangle? fullscreenDisplay = multiboxFullMonitor.Checked ? displays[rect.MonitorIndex].Bounds : (Rectangle?)null;
                    string warning = multiboxWindows.Apply(clients[i], rect.Bounds, multiboxTitles.Checked, fullscreenDisplay);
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
