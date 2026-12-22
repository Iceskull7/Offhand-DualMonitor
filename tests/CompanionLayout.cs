using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace Offhand.Companion
{
    internal static class LayoutTest
    {
        private static IEnumerable<Control> Descendants(Control parent)
        {
            foreach (Control child in parent.Controls)
            {
                yield return child;
                foreach (Control nested in Descendants(child)) yield return nested;
            }
        }

        private static Rectangle BoundsInside(Control control, Control ancestor)
        {
            int x = control.Left;
            int y = control.Top;
            Control parent = control.Parent;
            while (parent != null && parent != ancestor)
            {
                x += parent.Left;
                y += parent.Top;
                parent = parent.Parent;
            }
            if (parent != ancestor) throw new Exception("Control is not inside the expected card.");
            return new Rectangle(x, y, control.Width, control.Height);
        }

        private static T One<T>(Control root, Func<T, bool> predicate) where T : Control
        {
            return Descendants(root).OfType<T>().Single(predicate);
        }

        private static void LayoutAll(Control parent)
        {
            foreach (Control child in parent.Controls) LayoutAll(child);
            parent.PerformLayout();
        }

        private static void RenderChildren(Control parent, Bitmap target, Point origin)
        {
            foreach (Control child in parent.Controls)
            {
                if (child.Width <= 0 || child.Height <= 0) continue;
                var table = parent as TableLayoutPanel;
                if (table != null && table.GetRowHeights()[table.GetRow(child)] == 0) continue;
                var toggle = parent.Controls.OfType<Button>().FirstOrDefault(button => button.Text == "Show" || button.Text == "Hide");
                if (toggle != null && ((toggle.Text == "Show" && child != toggle && child != parent.Controls[0]
                        && child.AccessibleName != "System status summary") ||
                    (toggle.Text == "Hide" && child.AccessibleName == "System status summary"))) continue;
                Point location = new Point(origin.X + child.Left, origin.Y + child.Top);
                using (var bitmap = new Bitmap(child.Width, child.Height))
                {
                    child.DrawToBitmap(bitmap, new Rectangle(Point.Empty, bitmap.Size));
                    RenderChildren(child, bitmap, Point.Empty);
                    using (var graphics = Graphics.FromImage(target)) graphics.DrawImageUnscaled(bitmap, location);
                }
            }
        }

        private static void CheckDisplayListHeight(CompanionForm form, Panel config)
        {
            var list = One<CheckedListBox>(config, control => true);
            var identify = One<Button>(config, button => button.Text == "Identify Displays");
            var flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
            var refresh = typeof(CompanionForm).GetMethod("RefreshDisplayControls", flags);
            var original = typeof(CompanionForm).GetField("uiDisplays", flags).GetValue(form);
            var viewport = form.Controls.OfType<Panel>().Single(panel => panel.AutoScroll);
            var stack = viewport.Controls.OfType<TableLayoutPanel>().Single();
            int compactCard = 0;
            foreach (int count in new[] { 1, 2, 4, 7, 1 })
            {
                var displays = Enumerable.Range(0, count).Select(i => new MonitorSelection.Display {
                    Index = i, Primary = i == 0, DeviceName = "DISPLAY" + i, StableId = "TEST" + i,
                    Bounds = new Rectangle(i * 2496, 0, 2496, 1664)
                }).ToList();
                refresh.Invoke(form, new object[] { displays, true });
                if (form.Visible) Application.DoEvents(); // Allow the queued topology refit to run.
                else form.ResizeDashboardToWorkingArea(new Rectangle(0, 0, 2496, 1600));
                int expected = list.ItemHeight * Math.Min(4, count);
                if (list.ClientSize.Height != expected || identify.Top != list.Bottom + list.Margin.Bottom)
                    throw new Exception("Display picker reserved excess space for " + count + " display(s): "
                        + list.ClientSize.Height + "px, expected " + expected + "px.");
                if (compactCard == 0) compactCard = config.Height;
                else if ((count == 1 && config.Height != compactCard) || (count >= 4 && config.Height <= compactCard))
                    throw new Exception("Configuration height did not follow the connected display count.");
                if (form.Visible && viewport.ClientSize.Height > stack.Height + viewport.Padding.Vertical + 1)
                    throw new Exception("Display change left unused height between Setup and the footer.");
                if (form.Visible && count == 1)
                    Console.WriteLine("Single-display Setup: list " + list.Height + "px, one native row "
                        + list.ItemHeight + "px, dashboard " + form.Width + "x" + form.Height + "px.");
            }
            refresh.Invoke(form, new object[] { original, true });
        }

        private static void CheckScale(float factor, bool enlargedChildren = false)
        {
            // Synthetic work areas still obey WinForms' host MaxWindowTrackSize.
            // Verify scrolling at that native limit and full fit when space exists.
            using (var form = new CompanionForm())
            {
                form.CreateControl();
                form.Scale(new SizeF(factor, factor));
                LayoutAll(form);
                CheckHelpLayout(form, factor);

                Panel config = Descendants(form).OfType<Panel>().Single(panel =>
                    panel.Controls.OfType<Label>().Any(label => label.Text == "CONFIGURATION"));
                Panel advanced = Descendants(form).OfType<Panel>().Single(panel =>
                    panel.Controls.OfType<Label>().Any(label => label.Text == "WORKSPACE AND STARTUP"));
                if (!One<Button>(form, button => button.AccessibleName == "Setup tab").AccessibleDescription.StartsWith("Selected."))
                    throw new Exception("Setup must open first.");
                var delay = One<NumericUpDown>(advanced, control => true);
                var auto = One<CheckBox>(advanced, control => control.Text == "Auto-span WoW on launch");
                if (auto.Checked || Descendants(config).OfType<NumericUpDown>().Any()
                    || Descendants(config).OfType<Button>().Any(button => button.Text.StartsWith("Workspace")))
                    throw new Exception("Basic configuration exposes advanced controls or auto-span starts enabled.");
                form.SelectDashboardPage(true);
                LayoutAll(form);
                var displays = One<CheckedListBox>(config, control => true);
                var combos = Descendants(config).OfType<ComboBox>().ToArray();
                if (combos.Length != 2) throw new Exception("Expected Mainhand and game-side selectors.");
                ComboBox mainhand = combos.Single(control => control.AccessibleName == "Mainhand game display");
                ComboBox gameSide = combos.Single(control => control.AccessibleName == "Game side on single display");
                Button identify = One<Button>(config, control => control.Text == "Identify Displays");
                Button testSpan = One<Button>(config, control => control.Text == "Test WoW Span");
                CheckBox controllerAim = One<CheckBox>(config, control => control.Text == "Align Gamepad Aim");
                controllerAim.Visible = true;
                LayoutAll(form);
                if (!testSpan.TabStop || !testSpan.AccessibleDescription.Contains("20 seconds"))
                    throw new Exception("Test WoW Span must expose its timing to keyboard and screen reader users.");
                if (enlargedChildren)
                {
                    form.Font = new Font("Segoe UI", 9f * factor);
                    displays.Scale(new SizeF(factor, factor));
                    delay.Parent.Controls[0].Scale(new SizeF(factor, factor));
                    LayoutAll(form);
                }

                Button custom = One<Button>(advanced, control => control.Text.StartsWith("Workspace layout ("));
                Button profiles = One<Button>(advanced, control => control.Text == "Workspace profiles...");
                foreach (Control control in new Control[] { delay, displays, mainhand, gameSide, identify, testSpan, controllerAim, custom, profiles })
                {
                    Panel owner = advanced.Contains(control) ? advanced : config;
                    Rectangle bounds = BoundsInside(control, owner);
                    if (bounds.Left < 0 || bounds.Top < 24 || bounds.Right > owner.ClientSize.Width
                        || bounds.Bottom > owner.ClientSize.Height)
                        throw new Exception(control.GetType().Name + " escaped the configuration card at " + factor + "x: " + bounds);
                    if (bounds.Width <= 0 || bounds.Height <= 0)
                        throw new Exception(control.GetType().Name + " collapsed at " + factor + "x.");
                    for (Control parent = control.Parent; parent != owner; parent = parent.Parent)
                    {
                        Rectangle inside = BoundsInside(control, parent);
                        if (!parent.ClientRectangle.Contains(inside))
                            throw new Exception(control.GetType().Name + " clipped by " + parent.GetType().Name
                                + " at " + factor + "x: " + inside);
                    }
                }

                Rectangle displayBounds = BoundsInside(displays, config);
                Rectangle mainhandBounds = BoundsInside(mainhand, config);
                Rectangle identifyBounds = BoundsInside(identify, config);
                if (displayBounds.Right >= mainhandBounds.Left || identifyBounds.Top < displayBounds.Bottom)
                    throw new Exception("Display list, Identify and Mainhand overlap at " + factor + "x.");
                var windowsSettings = BoundsInside(One<Button>(config, b => b.Text == "Windows Display Settings"), config);
                var testBounds = BoundsInside(testSpan, config);
                var aimBounds = BoundsInside(controllerAim, config);
                if (testBounds.Left != windowsSettings.Left || testBounds.Width != windowsSettings.Width
                    || testBounds.Top < windowsSettings.Bottom || aimBounds.Left != mainhandBounds.Left
                    || aimBounds.Top < BoundsInside(gameSide, config).Bottom)
                    throw new Exception("Setup actions and gamepad setting left their columns at " + factor + "x.");
                var customBounds = BoundsInside(custom, advanced);
                var profileBounds = BoundsInside(profiles, advanced);
                if (customBounds.Top != profileBounds.Top || customBounds.Height != profileBounds.Height
                    || customBounds.Right >= profileBounds.Left)
                    throw new Exception("Advanced layout/profile buttons are misaligned at " + factor + "x.");
                if (BoundsInside(gameSide, config).Top < mainhandBounds.Bottom)
                    throw new Exception("Game side overlaps Mainhand at " + factor + "x.");
                form.SelectDashboardPage(false);
                LayoutAll(form);
                CheckDisplayListHeight(form, config);
                foreach (Control field in new Control[] { delay, gameSide, mainhand })
                    if (!field.Parent.ClientRectangle.Contains(field.Bounds))
                        throw new Exception(field.AccessibleName + " is clipped by its own row at " + factor + "x.");

                Panel status = Descendants(form).OfType<Panel>().Single(panel =>
                    panel.Controls.OfType<Label>().Any(label => label.Text == "SYSTEM STATUS"));
                var summary = One<Label>(status, label => label.AccessibleName == "System status summary");
                if (!status.Controls.OfType<Button>().Any(button => button.Text == "Show") ||
                    !config.Controls.OfType<Button>().Any(button => button.Text == "Hide"))
                    throw new Exception("Fresh dashboard must collapse System Status and expand Configuration.");
                foreach (string heading in new[] { "DISPLAY DIAGNOSTICS", "ACTIVITY LOG" })
                {
                    Panel card = Descendants(form).OfType<Panel>().Single(panel =>
                        panel.Controls.OfType<Label>().Any(label => label.Text == heading));
                    if (!card.Controls.OfType<Button>().Any(button => button.Text == "Show"))
                        throw new Exception("Supporting panels must start collapsed.");
                }
                var span = One<Button>(form, button => button.Text == "Span WoW Now");
                var restore = One<Button>(form, button => button.Text == "Restore Window");
                if (span.Parent != restore.Parent || Math.Abs(span.Width-restore.Width)>1 ||
                    BoundsInside(span, form).Top >= BoundsInside(status, form).Top ||
                    span.Height < 44 * factor - 1 || Descendants(form).OfType<Button>().Any(button => button.Text == "Pause Monitor"))
                    throw new Exception("Primary actions must be prominent and precede System Status.");
                var expectation = One<Label>(form, label => label.AccessibleName == "Span guidance instructions");
                if (!expectation.Parent.Controls.OfType<Button>().Any(button => button.Text == "Hide") ||
                    !expectation.Text.Contains("Restore Window, set WoW graphics to Windowed, then click Span WoW Now"))
                    throw new Exception("The dashboard must show how to recover a blurry span beside the span controls.");
                Rectangle note = BoundsInside(expectation, form);
                if (note.Top < BoundsInside(span, form).Bottom || note.Bottom > BoundsInside(status, form).Top ||
                    expectation.GetPreferredSize(new Size(expectation.Width, 0)).Height > expectation.Height)
                    throw new Exception("The spanned-screen explanation must fit beneath the primary actions at " + factor + "x.");
                CheckActionGuidance(form);
                CheckLayoutReminder(form, span);
                form.UpdateClientStatus(null, false);
                if (!summary.Text.Contains("WoW not running")) throw new Exception("Collapsed status lost stopped-client text.");
                form.FitDashboardToWorkingArea(Screen.PrimaryScreen.WorkingArea);
                LayoutAll(form);
                var headingLabel = status.Controls.OfType<Label>().Single(label => label.Text == "SYSTEM STATUS");
                var showButton = status.Controls.OfType<Button>().Single(button => button.Text == "Show");
                if (!status.ClientRectangle.Contains(summary.Bounds) || summary.Left <= headingLabel.Right || summary.Right >= showButton.Left ||
                    TextRenderer.MeasureText(summary.Text, summary.Font).Width > summary.Width)
                    throw new Exception("Collapsed status summary must fit between its title and Show button at " + factor + "x.");
                string defaultPreview = Environment.GetEnvironmentVariable("OFFHAND_LAYOUT_PREVIEW");
                if (factor == 1f && !string.IsNullOrEmpty(defaultPreview))
                    using (var bitmap = new Bitmap(form.ClientSize.Width, form.ClientSize.Height))
                    {
                        using (var graphics = Graphics.FromImage(bitmap)) graphics.Clear(form.BackColor);
                        RenderChildren(form, bitmap, Point.Empty);
                        bitmap.Save(defaultPreview + ".default.png", System.Drawing.Imaging.ImageFormat.Png);
                    }
                form.UpdateClientStatus(new AddonStatus { Installed = false, SetupHint = "Install Offhand." }, true);
                if (!summary.Text.Contains("Check add-on")) throw new Exception("Collapsed status hid an addon problem.");
                Color attentionColor = summary.ForeColor;
                form.UpdateClientStatus(new AddonStatus { Installed = true }, true);
                if (!summary.Text.Contains("WoW running")) throw new Exception("Collapsed status lost running-client text.");
                var layoutLine = status.Controls.OfType<Label>().Single(label => label.Text.StartsWith("Display layout"));
                Color layoutColor = layoutLine.ForeColor;
                layoutLine.ForeColor = attentionColor;
                if (!summary.Text.Contains("Check display layout")) throw new Exception("Collapsed status hid a layout problem.");
                layoutLine.ForeColor = layoutColor;
                var tray = (NotifyIcon)typeof(CompanionForm).GetField("trayIcon",
                    System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).GetValue(form);
                var monitorItem = tray.ContextMenuStrip.Items.OfType<ToolStripMenuItem>().Single(item => item.Text == "Pause background monitoring");
                monitorItem.PerformClick();
                if (!summary.Text.Contains("Monitoring paused")) throw new Exception("Tray pause must remain visible on dashboard.");
                if (monitorItem.Text != "Resume background monitoring") throw new Exception("Tray menu must allow resuming.");
                monitorItem.PerformClick();
                if (monitorItem.Text != "Pause background monitoring" || !summary.Text.Contains("WoW running"))
                    throw new Exception("Tray resume must restore launch monitoring and the client summary.");
                CompanionUi.PrimeScrollbars(form);
                var viewportBeforeToggles = form.Controls.OfType<Panel>().Single(panel => panel.AutoScroll);
                var stackBeforeToggles = viewportBeforeToggles.Controls.OfType<TableLayoutPanel>().Single();
                int stableContentWidth = stackBeforeToggles.Width;
                int transientResizes = 0, contentWidthChanges = 0, logHandleCreations = 0;
                var logControl = One<RichTextBox>(form, item => true);
                if (!logControl.IsHandleCreated) throw new Exception("Hidden Activity Log must be themed before its first Show.");
                EventHandler onOuterChange = (sender, args) => { transientResizes++; };
                EventHandler onContentChange = (sender, args) => { if (stackBeforeToggles.Width != stableContentWidth) contentWidthChanges++; };
                EventHandler onLogHandle = (sender, args) => { logHandleCreations++; };
                form.SizeChanged += onOuterChange;
                form.LocationChanged += onOuterChange;
                stackBeforeToggles.SizeChanged += onContentChange;
                logControl.HandleCreated += onLogHandle;
                for (int change = 0; change < 6; change++) {
                    form.SelectDashboardPage(change % 2 == 0);
                    LayoutAll(form);
                }
                foreach (Panel section in new[] { status,
                    Descendants(form).OfType<Panel>().Single(panel => panel.Controls.OfType<Label>().Any(label => label.Text == "DISPLAY DIAGNOSTICS")),
                    Descendants(form).OfType<Panel>().Single(panel => panel.Controls.OfType<Label>().Any(label => label.Text == "ACTIVITY LOG")) })
                {
                    bool expanded = section.Controls.OfType<Button>().Any(button => button.Text == "Hide");
                    Rectangle stableBounds = form.Bounds;
                    form.SetDashboardSectionExpanded(section, !expanded, true);
                    LayoutAll(form);
                    if (form.Bounds != stableBounds) throw new Exception("Toggling a panel resized or moved the dashboard.");
                    form.SetDashboardSectionExpanded(section, expanded, true);
                    LayoutAll(form);
                    if (form.Bounds != stableBounds) throw new Exception("Restoring a panel resized or moved the dashboard.");
                }
                form.SizeChanged -= onOuterChange;
                form.LocationChanged -= onOuterChange;
                stackBeforeToggles.SizeChanged -= onContentChange;
                logControl.HandleCreated -= onLogHandle;
                if (transientResizes != 0 || contentWidthChanges != 0 || logHandleCreations != 0)
                    throw new Exception("Show/Hide caused transient outer/content resizing or late log creation: "
                        + transientResizes + "/" + contentWidthChanges + "/" + logHandleCreations);
                form.SetDashboardSectionExpanded(status, true, false);
                var layoutStatus = status.Controls.OfType<Label>().Single(label => label.Text.StartsWith("Display layout"));
                var roomyDesktop = new Rectangle(0, 0, 2560, 2300);
                form.FitDashboardToWorkingArea(roomyDesktop);
                // Leave room for growth even when the runner caps native window height.
                form.Height = form.MinimumSize.Height;
                Rectangle startupBounds = form.Bounds;
                var legacy = new Dictionary<string, string> { { "DisplayIdentityVersion", "1" } };
                string review = CompanionForm.DisplaySelectionPrompt(legacy, true, true);
                if (!review.StartsWith("Confirm your saved displays\r\n") || !review.Contains("With WoW open") ||
                    !review.Contains("click Span WoW Now") || !review.Contains("when you click OK") ||
                    !review.Contains("\r\nTo change the layout, open Advanced > Workspace layout.") ||
                    CompanionForm.DisplaySelectionPrompt(legacy, false, true).Contains("Workspace layout"))
                    throw new Exception("Saved display review must explain when to open the confirmation and how to accept it.");
                layoutStatus.Text = review + string.Concat(Enumerable.Repeat("\r\nCheck your selected displays before applying the saved layout.", 12));
                form.UpdateClientStatus(null, false);
                Panel scrollPanel = form.Controls.OfType<Panel>().Single(panel => panel.AutoScroll);
                var cards = scrollPanel.Controls.OfType<TableLayoutPanel>().Single();
                if (cards.Height + scrollPanel.Padding.Vertical <= scrollPanel.ClientSize.Height)
                    throw new Exception("Fixture did not reproduce the initial status refresh outgrowing the startup window.");
                form.ResizeDashboardToWorkingArea(roomyDesktop);
                LayoutAll(form);
                bool contentOverflows = cards.Bottom > scrollPanel.ClientSize.Height - scrollPanel.Padding.Bottom;
                if (form.Width != startupBounds.Width || form.Left != startupBounds.Left
                    || form.Height <= startupBounds.Height || !roomyDesktop.Contains(form.Bounds)
                    || contentOverflows != scrollPanel.VerticalScroll.Visible)
                    throw new Exception("Status refresh must grow the Setup window within the work area at " + factor
                        + "x. Startup=" + startupBounds + ", current=" + form.Bounds
                        + ", viewport=" + scrollPanel.ClientSize + ", cardsBottom=" + cards.Bottom
                        + ", padding=" + scrollPanel.Padding + ", scrollbar=" + scrollPanel.VerticalScroll.Visible
                        + ", maximum=" + form.MaximumSize + ", host=" + SystemInformation.VirtualScreen);

                layoutStatus.Text = "Standard layout: full monitors\r\nSelected display layout\r\nGame 2560 × 1440  •  Workspace 1418 × 1440";
                form.UpdateClientStatus(null, false);
                if (!status.Controls.OfType<Label>().Any(label => label.Text == "WoW: Not running"))
                    throw new Exception("System Status omitted the stopped client state.");
                form.UpdateClientStatus(new AddonStatus {
                    WowDir = @"C:\Game\_forever_", Reason = @"Detailed diagnostic at C:\Game\_forever_\Interface\AddOns\Offhand",
                    SetupHint = "Install Offhand for the running WoW client."
                }, true);
                if (!status.Controls.OfType<Label>().Any(label => label.Text == "Install Offhand for the running WoW client.") ||
                    status.Controls.OfType<Label>().Any(label => label.Text.Contains(@"C:\Game")))
                    throw new Exception("System Status needs a next step without an installation path.");
                form.UpdateClientStatus(new AddonStatus {
                    Installed = true, WowDir = @"C:\Game\_forever_", ReleaseTag = "beta.26"
                }, true);
                if (!status.Controls.OfType<Label>().Any(label => label.Text == "WoW: Forever running") ||
                    !status.Controls.OfType<Label>().Any(label => label.Text == "Offhand addon: Installed (beta.26)"))
                    throw new Exception("System Status omitted the client or addon release.");
                // Reproduce the reported outer-scrollbar regression with the
                // complete dashboard, not only controls inside one card.
                foreach (Rectangle workArea in new[] { new Rectangle(0, 0, 2560, 1400),
                    new Rectangle(0, 0, 1920, 1000), new Rectangle(-1440, -1114, 1440, 2520) })
                {
                    form.FitDashboardToWorkingArea(workArea);
                    LayoutAll(form);
                    if (!workArea.Contains(form.Bounds))
                        throw new Exception("Dashboard escaped work area at " + factor + "x: " + form.Bounds);
                    Panel viewport = form.Controls.OfType<Panel>().Single(panel => panel.AutoScroll);
                    var stack = viewport.Controls.OfType<TableLayoutPanel>().Single();
                    var footer = form.Controls.OfType<TableLayoutPanel>().Single();
                    if (viewport.Bottom > footer.Top || footer.Bottom > form.ClientSize.Height)
                        throw new Exception("Scrolling dashboard overlaps pinned footer");
                    foreach (Control button in footer.Controls)
                        if (button.Bottom > footer.Height || button.Right > footer.Width || button.Height <= 0)
                            throw new Exception("Pinned footer control is clipped");
                    var help = One<Button>(form, button => button.Text == "?");
                    if (help.Left < 0 || help.Right > help.Parent.ClientSize.Width)
                        throw new Exception("Header help button escaped responsive layout");
                    var language = One<Button>(help.Parent, button => button.Name == "Language");
                    if (help.Bounds.IntersectsWith(language.Bounds) || !help.Parent.ClientRectangle.Contains(language.Bounds)
                        || Descendants(help.Parent).Any(control => control is LinkLabel || (control is Button && control != help && control != language)))
                        throw new Exception("The header must fit the Help and Language buttons without external links.");
                    if (stack.Right > viewport.ClientSize.Width - viewport.Padding.Right || viewport.HorizontalScroll.Visible || form.HorizontalScroll.Visible)
                        throw new Exception("Dashboard needs horizontal scrolling at " + factor + "x: stack=" + stack.Bounds + ", viewport=" + viewport.ClientSize);
                    var statusRows = status.Controls.OfType<Label>().Where(label => label != summary).OrderBy(label => label.Top).ToArray();
                    for (int i = 1; i < statusRows.Length; i++)
                        if (statusRows[i].Left != statusRows[0].Left ||
                            statusRows[i].Top < statusRows[i - 1].Bottom ||
                            !status.ClientRectangle.Contains(statusRows[i].Bounds))
                            throw new Exception("System Status rows overlap or escape the card at " + factor + "x.");
                    if (factor == 1f && workArea.Height >= 1400)
                    {
                        bool overflow = stack.Bottom > viewport.ClientSize.Height - viewport.Padding.Bottom;
                        bool atNativeLimit = form.Height >= SystemInformation.MaxWindowTrackSize.Height;
                        if (overflow ? !atNativeLimit || !viewport.VerticalScroll.Visible : viewport.VerticalScroll.Visible)
                            throw new Exception("Full dashboard should fit this work area without scrolling.");
                        string preview = Environment.GetEnvironmentVariable("OFFHAND_LAYOUT_PREVIEW");
                        if (!string.IsNullOrEmpty(preview) && workArea.Left == 0)
                        {
                            using (var bitmap = new Bitmap(form.ClientSize.Width, form.ClientSize.Height))
                            {
                                using (var graphics = Graphics.FromImage(bitmap)) graphics.Clear(form.BackColor);
                                RenderChildren(form, bitmap, Point.Empty);
                                bitmap.Save(preview, System.Drawing.Imaging.ImageFormat.Png);
                            }
                        }
                    }
                }
                form.SelectDashboardPage(true);
                foreach (Panel section in new[] { Descendants(form).OfType<Panel>().Single(panel =>
                    panel.Controls.OfType<Label>().Any(label => label.Text == "DISPLAY DIAGNOSTICS")) })
                {
                    form.SetDashboardSectionExpanded(section, true, false);
                    int expandedHeight = section.Height;
                    form.SetDashboardSectionExpanded(section, false, false);
                    if (section.Height >= expandedHeight) throw new Exception("Collapsing a section must release its space");
                    if (!section.Controls.OfType<Button>().Any(button => button.Text == "Show")) throw new Exception("Collapsed section needs keyboard-accessible Show action");
                    form.SetDashboardSectionExpanded(section, true, false);
                    if (section.Height != expandedHeight) throw new Exception("Expanded section failed to restore its layout");
                }
                foreach (int logicalWidth in new[] { 500, 640, 800 })
                {
                    form.ClientSize = new Size((int)(logicalWidth * factor), form.ClientSize.Height);
                    LayoutAll(form);
                    CheckActionGuidance(form);
                    Panel viewport = form.Controls.OfType<Panel>().Single(panel => panel.AutoScroll);
                    var stack = viewport.Controls.OfType<TableLayoutPanel>().Single();
                    foreach (Control section in stack.Controls)
                        if (stack.GetRowHeights()[stack.GetRow(section)] > 0 && Math.Abs(section.Width - stack.ClientSize.Width) > 2)
                            throw new Exception("Section does not use the available dashboard width");
                    if (viewport.HorizontalScroll.Visible || form.HorizontalScroll.Visible)
                        throw new Exception("Resizing introduced a horizontal scrollbar");
                }
                CheckWorkspaceLayoutCaption(form, config, advanced, custom, factor);
                CheckNavigation(form, config, advanced, factor);
                CheckHeaderBranding(form, factor);
                CheckTutorial(form, factor);
            }
        }

        private static void CheckActionGuidance(CompanionForm form)
        {
            var span=One<Button>(form,button=>button.Text=="Span WoW Now");
            var restore=One<Button>(form,button=>button.Text=="Restore Window");
            if(span.Parent!=restore.Parent || Math.Abs(span.Width-restore.Width)>1 || span.Height!=restore.Height)
                throw new Exception("Primary actions must share an equal-width aligned row.");
            var setup=One<Button>(form,button=>button.AccessibleName=="Setup tab");
            var advanced=One<Button>(form,button=>button.AccessibleName=="Advanced tab");
            var multibox=One<Button>(form,button=>button.AccessibleName=="Multibox tab");
            Rectangle left=BoundsInside(setup,form),middle=BoundsInside(advanced,form),right=BoundsInside(multibox,form);
            Rectangle spanBounds=BoundsInside(span,form),restoreBounds=BoundsInside(restore,form);
            if(Math.Abs(left.Width-right.Width)>2 || Math.Abs(left.Width-middle.Width)>2 ||
                left.Left!=spanBounds.Left || right.Right!=restoreBounds.Right || left.Right>=middle.Left || middle.Right>=right.Left ||
                setup.Font.Size!=advanced.Font.Size || setup.Font.Style!=advanced.Font.Style)
                throw new Exception(string.Format("Three evenly spaced navigation tabs must share the action row's outer edges. " +
                    "Setup={0}, Advanced={1}, Multibox={2}, Span={3}, Restore={4}, navigation={5}, action row={6}.",
                    left, middle, right, spanBounds, restoreBounds, setup.Parent.Bounds, span.Parent.Bounds));
            if(!span.Font.Bold || restore.Font.Bold || span.FlatAppearance.BorderColor==restore.FlatAppearance.BorderColor)
                throw new Exception("Span must retain primary styling within the balanced action row.");
            if(Math.Abs(setup.Height-span.Height*32f/44f)>2 || setup.Height!=advanced.Height)
                throw new Exception("Navigation must retain its smaller 32px height relative to 44px actions after scaling.");
            foreach(var tab in new[]{setup,advanced,multibox})
                if(TextRenderer.MeasureText(tab.Text,tab.Font).Height+4>tab.Height)
                    throw new Exception("Reduced tab height clips its unchanged text.");
            if(Descendants(form).OfType<Label>().Any(label=>label.AccessibleName=="Span guidance" || label.AccessibleName=="Restore guidance") ||
                Descendants(form).OfType<Panel>().Any(panel=>panel.AccessibleName=="Apply your layout guide"))
                throw new Exception("Persistent captions/guidance must be replaced by the replayable tutorial.");
        }

        private static void CheckLayoutReminder(CompanionForm form, Button span)
        {
            var notice = One<Panel>(form, panel => panel.AccessibleName == "Layout reminder");
            var guidance = (Panel)notice.Parent;
            var stack = (TableLayoutPanel)guidance.Parent;
            var windowBounds = form.Bounds;
            int defaultWidth = stack.Width;
            int defaultHeight = guidance.Height;
            if (notice.Visible)
                throw new Exception("The layout reminder must take no space before a layout action.");

            string[] messages = {
                "Standard layout saved. WoW still has its previous layout. " + CompanionForm.StandardLayoutNextStep(1),
                "Standard layout saved. WoW still has its previous layout. " + CompanionForm.StandardLayoutNextStep(2),
                CompanionForm.ReloadLayoutInstruction
            };
            for (int i = 0; i < messages.Length; i++)
            {
                form.SetLayoutNotice(123, messages[i]);
                form.SelectDashboardPage(i % 2 == 0);
                LayoutAll(form);
                var message = One<Label>(notice, label => label.AccessibleName == "Layout notice instructions");
                var dismiss = One<Button>(notice, button => button.AccessibleName == "Dismiss layout reminder");
                int textHeight = TextRenderer.MeasureText(message.Text, message.Font,
                    new Size(message.Width, int.MaxValue), TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix).Height;
                if (message.Text != messages[i] || !message.Text.Contains("/reload") ||
                    message.Height < textHeight || message.Right >= dismiss.Left ||
                    !notice.ClientRectangle.Contains(message.Bounds) || !notice.ClientRectangle.Contains(dismiss.Bounds) ||
                    guidance.Top < span.Parent.Bottom || guidance.Height <= defaultHeight ||
                    form.Bounds != windowBounds || stack.Width != defaultWidth)
                    throw new Exception("Layout reminder is clipped, hidden or changes the window geometry.");
            }
            form.SetDashboardSectionExpanded(guidance, false, false);
            int collapsedHeight = guidance.Height;
            form.SetLayoutNotice(123, "Latest span failure", spanFailed: true);
            if (notice.Visible || guidance.Height >= defaultHeight || guidance.Height != collapsedHeight)
                throw new Exception("Hidden guidance must stay collapsed when a new message arrives.");
            form.SetDashboardSectionExpanded(guidance, true, false);
            if (guidance.Height <= defaultHeight || !notice.Controls.OfType<Label>().Any(label => label.Text == "Latest span failure"))
                throw new Exception("Reopening guidance must show the latest notice.");
            form.SetLayoutNotice(0, "");
            form.SelectDashboardPage(false);
            LayoutAll(form);
            if (notice.Visible || guidance.Height != defaultHeight || form.Bounds != windowBounds)
                throw new Exception("Clearing the layout reminder left a gap or resized the window.");
        }

        private static void CheckNavigation(CompanionForm form, Panel config, Panel advanced, float factor)
        {
            const System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static;
            var field = typeof(CompanionForm).GetField("appSettings", flags);
            var settings = (Dictionary<string,string>)field.GetValue(null);
            var before = new Dictionary<string,string>(settings);
            var viewport = form.Controls.OfType<Panel>().Single(panel => panel.AutoScroll);
            var stack = viewport.Controls.OfType<TableLayoutPanel>().Single();
            var setup = One<Button>(form, button => button.AccessibleName == "Setup tab");
            var multibox = One<Button>(form, button => button.AccessibleName == "Multibox tab");
            var advancedTab = One<Button>(form, button => button.AccessibleName == "Advanced tab");
            if (setup.FlatAppearance.BorderSize != 1 || advancedTab.FlatAppearance.BorderSize != 1 ||
                setup.FlatAppearance.BorderColor != Color.FromArgb(43,43,49) ||
                advancedTab.FlatAppearance.BorderColor != setup.FlatAppearance.BorderColor || setup.BackColor != advancedTab.BackColor)
                throw new Exception("Navigation must remain visually separate from primary action buttons.");
            Rectangle outer = form.Bounds;
            int width = stack.Width;
            foreach (bool selectAdvanced in new[] { false, true, false, true, false }) {
                form.SelectDashboardPage(selectAdvanced);
                LayoutAll(form);
                int[] rows = stack.GetRowHeights();
                if ((rows[stack.GetRow(config)] > 0) == selectAdvanced ||
                    (rows[stack.GetRow(advanced)] > 0) != selectAdvanced)
                    throw new Exception("Navigation did not isolate Setup and Advanced content.");
                if (form.Bounds != outer || stack.Width != width ||
                    setup.AccessibleDescription.StartsWith("Selected.") == selectAdvanced ||
                    advancedTab.AccessibleDescription.StartsWith("Selected.") != selectAdvanced)
                    throw new Exception("Tab selection changed outer bounds/content width or lost selected state.");
                foreach (string title in new[] { "DISPLAY DIAGNOSTICS", "ACTIVITY LOG" }) {
                    var card = Descendants(form).OfType<Panel>().Single(panel => panel.Controls.OfType<Label>().Any(label => label.Text == title));
                    if ((rows[stack.GetRow(card)] > 0) != selectAdvanced)
                        throw new Exception("Troubleshooting content escaped the Advanced page.");
                }
                CheckActionGuidance(form);
                foreach (Button tab in new[] { setup, advancedTab, multibox })
                    if (TextRenderer.MeasureText(tab.Text, tab.Font).Width + 8 > tab.Width)
                        throw new Exception("Navigation text is clipped at " + factor + "x.");
            }
            var previewKey = typeof(Control).GetMethod("OnPreviewKeyDown", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            var keyDown = typeof(Control).GetMethod("OnKeyDown", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            foreach (Keys key in new[] { Keys.Right, Keys.Left, Keys.End, Keys.Home }) {
                var keyPreview = new PreviewKeyDownEventArgs(key);
                previewKey.Invoke(setup, new object[] { keyPreview });
                if (!keyPreview.IsInputKey) throw new Exception("Tab navigation key was treated as focus traversal: " + key);
                var input = new KeyEventArgs(key);
                keyDown.Invoke(setup, new object[] { input });
                bool shouldSelectAdvanced = key == Keys.Right;
                if (!input.Handled || !input.SuppressKeyPress ||
                    advancedTab.AccessibleDescription.StartsWith("Selected.") != shouldSelectAdvanced ||
                    multibox.AccessibleDescription.StartsWith("Selected.") != (key == Keys.End))
                    throw new Exception("Navigation keyboard handler lost its page selection: " + key);
                if (key == Keys.End) {
                    var windowPanel = One<TableLayoutPanel>(form, table => table.AccessibleName == "Multibox window layouts");
                    var picker = One<ComboBox>(form, combo => combo.AccessibleName == "WoW client");
                    var delay = One<TrackBar>(windowPanel, bar => bar.AccessibleName == "Hover delay");
                    var hover = One<CheckBox>(windowPanel, box => box.Text == "Hover to activate windows");
                    LayoutAll(form);
                    if (!hover.AutoCheck || delay.Minimum > 30 || delay.Maximum < 30 ||
                        stack.GetRowHeights()[stack.GetRow(picker.Parent)] != 0 ||
                        stack.GetRowHeights()[stack.GetRow(windowPanel)] == 0 ||
                        stack.GetRowHeights()[stack.GetRow(config)] != 0 || stack.GetRowHeights()[stack.GetRow(advanced)] != 0)
                        throw new Exception("The planner must expose its own window controls independently of the Offhand span picker.");
                }
            }
            if (settings.Count != before.Count || before.Any(pair => !settings.ContainsKey(pair.Key) || settings[pair.Key] != pair.Value))
                throw new Exception("Tab navigation changed existing saved preferences.");

        }

        private static void CheckTutorial(CompanionForm form, float factor)
        {
            if (!CompanionForm.TutorialNeeded(new Dictionary<string,string>()) ||
                CompanionForm.TutorialNeeded(new Dictionary<string,string>{{"CompanionTutorialSeen","True"}}) ||
                !CompanionForm.TutorialNeeded(new Dictionary<string,string>{{"CompanionTutorialSeen","invalid"}}))
                throw new Exception("First-run tutorial policy lost its dismissal boundary.");
            const System.Reflection.BindingFlags flags=System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Static;
            var settings=(Dictionary<string,string>)typeof(CompanionForm).GetField("appSettings",flags).GetValue(null);
            var before=new Dictionary<string,string>(settings);

            // WinForms ignores AutoScrollPosition until the control has been created.
            // DrawToBitmap can create a handle for a hidden control without doing that.
            settings["CompanionTutorialSeen"] = "True";
            CompanionForm.RememberCompanionVersion(settings);
            form.Opacity = 0;
            form.ShowInTaskbar = false;
            form.Show();
            settings.Clear();
            foreach (var pair in before) settings[pair.Key] = pair.Value;

            // Force scrolling even on hosts with a tall desktop.
            form.ClientSize = new Size(form.ClientSize.Width, (int)Math.Ceiling(420 * factor));
            form.SelectDashboardPage(false);
            LayoutAll(form);
            var bounds=form.Bounds;
            var viewport=form.Controls.OfType<Panel>().Single(panel=>panel.AutoScroll);
            var previousFocus=One<Button>(form, button=>button.AccessibleName=="Companion Help and Setup Guide");
            if (!previousFocus.Focus()) throw new Exception("The tutorial fixture could not focus Help.");
            // Scrolling with the mouse can leave a focused control above the viewport.
            int pastHelp=BoundsInside(previousFocus,viewport).Bottom-viewport.AutoScrollPosition.Y+1;
            viewport.AutoScrollPosition = new Point(0,pastHelp);
            var savedScroll=viewport.AutoScrollPosition;
            if (savedScroll.Y >= 0 || BoundsInside(previousFocus,viewport).Top >= 0)
                throw new Exception("The tutorial fixture must start with the focused Help button scrolled out of view.");
            var content=new System.Text.StringBuilder();
            form.StartDashboardTutorial();
            const int steps = 13;
            for(int step=0;step<steps;step++) {
                var overlay=One<Panel>(form,panel=>panel.AccessibleName=="Companion tutorial");
                var card=One<Panel>(overlay,panel=>panel.AccessibleName=="Tutorial explanation");
                bool advanced = One<Button>(form,button=>button.AccessibleName=="Advanced tab").AccessibleDescription.StartsWith("Selected.");
                if(advanced != (step >= 8 && step <= 11) || One<DisplayPreview>(form,preview=>true).Visible != (step == 11))
                    throw new Exception("Tutorial did not reveal the expected dashboard section at step "+(step+1));
                var highlight=(Rectangle)overlay.GetType().GetField("Highlight",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic).GetValue(overlay);
                var snapshot=(Bitmap)overlay.GetType().GetField("Snapshot",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic).GetValue(overlay);
                if(snapshot.GetPixel(0,0).ToArgb()!=form.BackColor.ToArgb())
                    throw new Exception("Tutorial snapshot included non-client window borders/title bar.");
                if(highlight.IsEmpty||!overlay.ClientRectangle.Contains(highlight)||highlight.IntersectsWith(card.Bounds))
                    throw new Exception("Tutorial target was not brought into view at step " + step + " at " + factor
                        + "x. Highlight=" + highlight + ", viewport=" + viewport.ClientSize
                        + ", scroll=" + viewport.AutoScrollPosition);
                if(!overlay.ClientRectangle.Contains(card.Bounds) || form.Bounds!=bounds || viewport.Enabled)
                    throw new Exception("Tutorial must fit and block underlying controls at "+factor+"x, step "+step+": "+card.Bounds+" / "+overlay.ClientRectangle);
                foreach(Control item in card.Controls) {
                    if(!card.ClientRectangle.Contains(item.Bounds)) throw new Exception("Tutorial child escaped its card.");
                    var label=item as Label;
                    if(label!=null) {
                        content.Append(label.Text).Append(' ');
                        var text=TextRenderer.MeasureText(label.Text,label.Font,new Size(label.Width,int.MaxValue),TextFormatFlags.WordBreak|TextFormatFlags.NoPrefix);
                        if(text.Height>label.Height) throw new Exception("Tutorial explanation is clipped.");
                    }
                }
                if(settings.Count!=before.Count || before.Any(pair=>!settings.ContainsKey(pair.Key)||settings[pair.Key]!=pair.Value))
                    throw new Exception("Tutorial navigation changed saved settings.");
                var back=One<Button>(card,button=>button.Text=="Back");
                var next=One<Button>(card,button=>button.Text==(step==steps-1?"Finish":"Next"));
                if(next.AccessibleName!=next.Text) throw new Exception("Tutorial final action must expose its visible Finish label.");
                var skip=One<Button>(card,button=>button.Text=="Skip tour");
                if(back.Enabled!=(step>0)||skip.Right>=back.Left||back.Right>=next.Left)
                    throw new Exception("Tutorial navigation buttons overlap or lose Back state.");
                if(step<steps-1) form.MoveDashboardTutorial(1);
            }
            foreach(string text in new[]{"Language","WoW client","Span WoW Now","/reload","Windows Display Settings","Mainhand",
                "/offhand guide","calibration","Test WoW Span","Restore Window","Workspace layout","Workspace profiles",
                "Auto-span WoW on launch","Display Diagnostics","replay the tour"})
                if(!content.ToString().Contains(text)) throw new Exception("Tutorial omitted a required action: "+text);
            form.MoveDashboardTutorial(-1);
            if(!One<DisplayPreview>(form,preview=>true).Visible)
                throw new Exception("Back from Help must reopen Display Diagnostics.");
            form.EndDashboardTutorial(false);
            var changedSettings=before.Keys.Union(settings.Keys).Where(key=>
                !before.ContainsKey(key)||!settings.ContainsKey(key)||before[key]!=settings[key]).ToArray();
            if(!viewport.Enabled||viewport.AutoScrollPosition!=savedScroll||form.Bounds!=bounds||
                form.ActiveControl!=previousFocus||changedSettings.Length!=0)
                throw new Exception(string.Format("Tutorial cancel failed at {0}x: viewport enabled={1}, scroll={2} (expected {3}), " +
                    "bounds={4} (expected {5}), focus={6} (expected {7}), changed settings=[{8}].", factor,viewport.Enabled,
                    viewport.AutoScrollPosition,savedScroll,form.Bounds,bounds,form.ActiveControl==null?"<none>":form.ActiveControl.Text,
                    previousFocus.Text,string.Join(", ",changedSettings)));
            form.StartDashboardTutorial();
            form.EndDashboardTutorial(true);
            if(CompanionForm.TutorialNeeded(settings)) throw new Exception("Skipping/finishing must suppress the next automatic tour.");
            form.SelectDashboardPage(true);
            var storeInfo = One<Label>(form, label => label.AccessibleName == "Store update check status");
            if (storeInfo.Visible) throw new Exception("Standalone dashboard shows Store status behind the workspace heading.");
            var picker = One<ComboBox>(form, combo => combo.AccessibleName == "WoW client");
            if (!picker.Parent.ClientRectangle.Contains(picker.Bounds))
                throw new Exception("Client selector border is clipped at " + factor + "x: " + picker.Bounds);
            form.StartDashboardTutorial();
            if(!Descendants(form).OfType<Panel>().Any(panel=>panel.AccessibleName=="Companion tutorial"))
                throw new Exception("Seen tutorial must remain replayable.");
            form.EndDashboardTutorial(false);
            if(!One<Button>(form,button=>button.AccessibleName=="Advanced tab").AccessibleDescription.StartsWith("Selected."))
                throw new Exception("Replayed tutorial failed to restore the previous Advanced page.");
            form.StartDashboardTutorial();
            for(int step=0;step<steps;step++)form.MoveDashboardTutorial(1);
            if(Descendants(form).OfType<Panel>().Any(panel=>panel.AccessibleName=="Companion tutorial"))
                throw new Exception("Finish did not close the tutorial.");
            form.Hide();
            settings.Clear();foreach(var pair in before)settings[pair.Key]=pair.Value;
        }

        private static void CheckHeaderBranding(CompanionForm form, float factor)
        {
            var version = One<Label>(form, label => label.AccessibleName == "Companion and detected addon versions");
            var tagline = One<Label>(form, label => label.AccessibleName == "Brand tagline");
            var title = One<Label>(tagline.Parent, label => label.Text == "OFFHAND");
            var subtitle = One<Label>(tagline.Parent, label => label.Text == "Multi-Monitor Companion for World of Warcraft");
            var logo = One<PictureBox>(tagline.Parent, picture => true);
            Rectangle stable = form.Bounds;
            foreach (AddonStatus status in new[] {
                new AddonStatus { Installed = true, Version = "2.1.5", ReleaseTag = "beta.28" },
                new AddonStatus { Installed = false },
                new AddonStatus { Installed = true, Version = "2.1.5 Pre-Release Beta 28 compatible development build" },
                null }) {
                form.UpdateClientStatus(status, status != null);
                LayoutAll(form);
                if (!version.Text.EndsWith("| Crafted by: N4UX") || !version.Text.Contains("| Addon: ") ||
                    version.Text != CompanionForm.HeaderVersionText(status, status != null))
                    throw new Exception("Header versions and creator credit did not follow addon detection.");
                if (title.Bottom > tagline.Top || tagline.Bottom > subtitle.Top || subtitle.Bottom > version.Top ||
                    Math.Abs(tagline.Parent.ClientSize.Height - version.Bottom - logo.Left) > 2 ||
                    !tagline.Parent.ClientRectangle.Contains(version.Bounds) || form.Bounds != stable)
                    throw new Exception("Brand header rows overlap or resize the window at " + factor + "x: "
                        + title.Bounds + "/" + tagline.Bounds + "/" + subtitle.Bounds + "/" + version.Bounds
                        + "; header=" + tagline.Parent.ClientRectangle + "; bounds=" + form.Bounds + "; expected=" + stable);
                var measured = TextRenderer.MeasureText(version.Text, version.Font, new Size(version.Width, int.MaxValue),
                    TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
                if (measured.Height > version.Height) throw new Exception("Detected addon version or credit is clipped.");
            }
            if (!version.Text.Contains("waiting for WoW") || version.Text.Contains("Beta 28"))
                throw new Exception("Stopped client retained stale detected addon metadata.");
            if (!CompanionForm.HeaderVersionText(new AddonStatus { Installed = true, Version = "2.1.5", ReleaseTag = "beta.28" }, true)
                .Contains("Addon: 2.1.5 Beta 28")) throw new Exception("Header lost the addon version or beta increment.");
        }

        private static void CheckWorkspaceLayoutCaption(CompanionForm form, Panel config, Panel advanced, Button workspaceLayout, float factor)
        {
            const System.Reflection.BindingFlags privateMembers = System.Reflection.BindingFlags.NonPublic;
            var settingsField = typeof(CompanionForm).GetField("appSettings", privateMembers | System.Reflection.BindingFlags.Static);
            var refresh = typeof(CompanionForm).GetMethod("UpdatePartialControls", privateMembers | System.Reflection.BindingFlags.Instance);
            var original = settingsField.GetValue(null);
            var settings = new Dictionary<string, string>();
            try
            {
                settingsField.SetValue(null, settings);
                form.ClientSize = new Size((int)(500 * factor), form.ClientSize.Height);
                LayoutAll(form);
                var standard = One<Button>(advanced, button => button.Text == "Use standard display layout");
                var savedBounds = form.Bounds;
                int standardHeight = config.Height;
                settings["AutoSpan"]="True";
                settings["WorkspaceProfiles"]= "preserve named plans";
                foreach (bool custom in new[] { false, true, false })
                {
                    settings["WorkspaceRegionsEnabled"] = custom.ToString();
                    refresh.Invoke(form, null);
                    LayoutAll(form);
                    string caption = custom ? "Workspace layout (custom)…" : "Workspace layout (standard)…";
                    var beforeDisclosure=new Dictionary<string,string>(settings);
                    form.SelectDashboardPage(true);
                    LayoutAll(form);
                    var textSize = TextRenderer.MeasureText(caption, workspaceLayout.Font);
                    if (workspaceLayout.Text != caption || workspaceLayout.AccessibleName != caption ||
                        textSize.Width + workspaceLayout.Padding.Horizontal + 8 > workspaceLayout.Width ||
                        textSize.Height + workspaceLayout.Padding.Vertical > workspaceLayout.Height ||
                        config.Height != standardHeight || standard.Enabled != custom
                        || One<Button>(form, button => button.AccessibleName == "Advanced tab").Text.Contains("· Custom") != custom || form.Bounds != savedBounds)
                        throw new Exception("The custom state/reset action is wrong or clipped at " + factor + "x.");
                    form.SelectDashboardPage(false);
                    LayoutAll(form);
                    if (settings.Count!=beforeDisclosure.Count || beforeDisclosure.Any(pair=>!settings.ContainsKey(pair.Key)||settings[pair.Key]!=pair.Value))
                        throw new Exception("Opening/closing Advanced options changed the saved layout or auto-span preference.");
                    var tab = One<Button>(form, button => button.AccessibleName == "Advanced tab");
                    if (TextRenderer.MeasureText(tab.Text, tab.Font).Width + 8 > tab.Width)
                        throw new Exception("Shared custom-layout tab indication is clipped at " + factor + "x.");

                }
            }
            finally { settingsField.SetValue(null, original); }
        }

        private static void CheckHelpLayout(CompanionForm form, float factor)
        {
            foreach (bool troubleshooting in new[] { false, true })
            {
                using (var dialog = form.CreateHelpDialog(troubleshooting))
                {
                    dialog.CreateControl();
                    dialog.Scale(new SizeF(factor, factor));
                    dialog.Size = dialog.MinimumSize;
                    LayoutAll(dialog);
                    var guide = One<RichTextBox>(dialog, control => true);
                    if (!guide.Text.Contains(DisplayScaling.BlurrySpanRecovery) || !guide.Text.Contains("Fullscreen (Windowed)"))
                        throw new Exception("Both help views must explain fullscreen blur and the Windowed recovery steps.");
                    var close = One<Button>(dialog, button => button.Text == "Close");
                    if (!troubleshooting && !Descendants(dialog).OfType<Button>().Any(button=>button.Text=="Start Companion tutorial"))
                        throw new Exception("Help must offer tutorial replay.");
                    if (!troubleshooting && !Descendants(dialog).OfType<Button>().Any(button=>button.Text=="What's new"))
                        throw new Exception("Help must offer update-note replay.");
                    var heading = One<Label>(dialog, label => true);
                    Rectangle bounds = BoundsInside(guide, dialog);
                    if (!guide.ReadOnly || bounds.Top <= heading.Bottom || bounds.Bottom >= BoundsInside(close, dialog).Top ||
                        dialog.AcceptButton != close || dialog.CancelButton != close)
                        throw new Exception("Help text must scroll between its title and the pinned Close button.");
                    string section = troubleshooting ? "Color and HDR" : "First-time setup: use Companion only";
                    if (!guide.Text.StartsWith(section))
                        throw new Exception("Help must start with the relevant section.");
                    guide.Select(0, section.Length);
                    if (!guide.SelectionFont.Bold || guide.SelectionColor.ToArgb() == guide.ForeColor.ToArgb())
                        throw new Exception("Help section headings must stand out from the steps.");
                    guide.Select(section.Length + 1, 1);
                    if (guide.SelectionFont.Bold || guide.SelectionColor.ToArgb() != guide.ForeColor.ToArgb())
                        throw new Exception("Help body text must use the regular guide style.");
                    if (!troubleshooting)
                    {
                        foreach (string sectionText in new[] { "Keep span", "Undo", "Span displays", "Workspace layout",
                            "physical pixels", "Copy Display Diagnostics", "matching earlier Restore Window", "macOS and Linux",
                            "Offhand Discord", "title-bar X hides", "Exit Companion from the tray menu to stop monitoring",
                            "Measure a manually positioned window", "Auto-span can stay off", "/offhand wizard", "/offhand diag",
                            "Display Diagnostics", "Improved display alignment", "If a Forever span shrinks" })
                            if (!guide.Text.Contains(sectionText)) throw new Exception("Missing setup help: " + sectionText);
                        string[] orderedSections = { "First-time setup:", "click Reload UI", "click Confirm and use this layout", "Adjust alignment and scale", "Calibration: finish", "After calibration:", "Optional: custom", "Recovery: choose", "Updates and support" };
                        int previous = -1;
                        foreach (string expected in orderedSections)
                        {
                            int position = guide.Text.IndexOf(expected, StringComparison.Ordinal);
                            if (position <= previous) throw new Exception("Help section missing or out of sequence: " + expected);
                            previous = position;
                        }
                        if (!guide.Text.Contains("Span WoW Now at the top") ||
                            !guide.Text.Contains("Load selected, then Save changes") || !guide.Text.Contains("Installed files do not confirm"))
                            throw new Exception("Help must match dashboard controls, calibration handoff and staged profile saving.");
                    }
                    foreach (Control button in Descendants(dialog).OfType<Button>())
                        if (!button.Parent.ClientRectangle.Contains(button.Bounds))
                            throw new Exception("Help footer button is clipped at " + factor + "x.");
                }
            }
            using (var dialog = form.CreateWhatsNewDialog()) {
                dialog.CreateControl(); dialog.Scale(new SizeF(factor, factor)); dialog.Size=dialog.MinimumSize;
                LayoutAll(dialog);
                var guide=One<RichTextBox>(dialog, control=>true);
                var close=One<Button>(dialog, button=>button.Text=="Got it");
                var heading=One<Label>(dialog, label=>true);
                if (!heading.Text.Contains(CompanionForm.BaseVersion) || !guide.Text.Contains("/offhand guide"))
                    throw new Exception("Update notes must explain how to start spanning.");
                string[] sections = { "WoW Forever", "New features", "Memory warnings", "Language", "Bug fixes",
                    "Automatic layout for five clients", "Taskbars on side monitors", "Save squads in launch order",
                    "Choose and arrange your WoW clients", "Activate windows by hovering", "Keep or restore window positions", "Companion updates" };
                if (guide.Text.Contains("Conquest of Azeroth")) throw new Exception("Release guide must keep the platform test-build notice separate from client support documentation.");
                int previousHeading = -1;
                foreach (string section in sections) {
                    int index = guide.Text.IndexOf(section, StringComparison.Ordinal);
                    if (index <= previousHeading) throw new Exception("Update notes missing section: " + section);
                    guide.Select(index, section.Length);
                    if (!guide.SelectionFont.Bold) throw new Exception("Update notes must distinguish the heading: " + section);
                    previousHeading = index;
                }
                if (!guide.ReadOnly || !guide.TabStop || dialog.ActiveControl != guide || !guide.WordWrap ||
                    guide.ScrollBars != RichTextBoxScrollBars.Vertical || string.IsNullOrEmpty(guide.AccessibleName))
                    throw new Exception("Update notes must allow keyboard reading and vertical scrolling on opening.");
                foreach (string action in new[] { "Don't ask again", "pauses auto-span", "11 languages", "Exit and reopen", "Forever recovery", "backup",
                    "Apply layout", "Remove Title Bars", "Hover to activate windows", "Keep layout after Exit Companion", "Restore windows", "Check for Updates" })
                    if (!guide.Text.Contains(action)) throw new Exception("Update notes missing the player action: " + action);
                if (BoundsInside(guide,dialog).Top<=heading.Bottom || BoundsInside(guide,dialog).Bottom>=BoundsInside(close,dialog).Top
                    || dialog.AcceptButton!=close || dialog.CancelButton!=close)
                    throw new Exception("Update notes must fit between title and pinned dismissal.");
                foreach (Button button in Descendants(dialog).OfType<Button>()) {
                    if (!button.Parent.ClientRectangle.Contains(button.Bounds)
                        || TextRenderer.MeasureText(button.Text,button.Font).Width+8>button.Width)
                        throw new Exception("Update-note buttons clipped at "+factor+"x.");
                }
            }
        }

        private static void CheckHostWorkingArea()
        {
            using (var form = new CompanionForm())
            {
                form.CreateControl();
                Rectangle host = Screen.PrimaryScreen.WorkingArea;
                form.FitDashboardToWorkingArea(host);
                LayoutAll(form);
                if (!host.Contains(form.Bounds))
                    throw new Exception("Native dashboard escaped the actual host work area: " + form.Bounds + ", host=" + host);
                var viewport = form.Controls.OfType<Panel>().Single(panel => panel.AutoScroll);
                var stack = viewport.Controls.OfType<TableLayoutPanel>().Single();
                var footer = form.Controls.OfType<TableLayoutPanel>().Single();
                if (viewport.Bottom > footer.Top || footer.Bottom > form.ClientSize.Height)
                    throw new Exception("Actual-host scrolling overlaps the native footer.");
                foreach (Control button in footer.Controls)
                    if (!footer.ClientRectangle.Contains(button.Bounds))
                        throw new Exception("Actual-host footer action is clipped: " + button.Text);
                if (stack.Bottom > viewport.ClientSize.Height - viewport.Padding.Bottom && !viewport.VerticalScroll.Visible)
                    throw new Exception("Actual-host overflow has no scrollbar.");
            }
        }

        private static void CheckSpanNotice()
        {
            if (!CompanionForm.ReloadLayoutInstruction.Contains("/reload only for a new, changed or unloaded layout"))
                throw new Exception("Span guidance must distinguish layout loading from an unchanged re-span.");
            using (var form = new CompanionForm())
            {
                form.Show();
                LayoutAll(form);
                form.Height = form.MinimumSize.Height;
                var startup = form.Bounds;
                var roomyDesktop = new Rectangle(startup.Left, startup.Top, startup.Width, 1700);
                var status = One<Panel>(form, panel => panel.Controls.OfType<Label>().Any(label => label.Text == "SYSTEM STATUS"));
                var showStatus = One<Button>(status, button => button.Text == "Show");
                showStatus.PerformClick();
                form.UpdateClientStatus(new AddonStatus { Installed = true, Version = "2.1.5", ReleaseTag = "beta.36" }, true);
                form.ResizeDashboardToWorkingArea(roomyDesktop);
                if (form.Width != startup.Width || form.Height <= startup.Height || !roomyDesktop.Contains(form.Bounds))
                    throw new Exception("Setup must grow when the detected client adds status content.");
                var grown = form.Bounds;
                form.UpdateClientStatus(null, false);
                form.ResizeDashboardToWorkingArea(roomyDesktop);
                if (form.Height > grown.Height || form.Width != grown.Width || form.Left != grown.Left)
                    throw new Exception("Setup must refit vertically when WoW closes.");

                form.SelectDashboardPage(true);
                // Setup may already have reached the host's maximum track height.
                // Exercise Advanced growth from its own compact starting size.
                form.Height = form.MinimumSize.Height;
                var advancedStart = form.Bounds;
                form.SetLayoutNotice(123, string.Concat(Enumerable.Repeat("Review the display layout. ", 25)));
                form.ResizeDashboardToWorkingArea(roomyDesktop);
                LayoutAll(form);
                if (form.Height <= advancedStart.Height || !roomyDesktop.Contains(form.Bounds))
                    throw new Exception("Advanced must grow to fit its content within the working area.");
                form.SetLayoutNotice(123, "WoW did not keep the span. Restore Window, then reload and try again.", spanFailed: true);
                form.UpdateClientStatus(null, true);
                form.SelectDashboardPage(false);
                form.SelectDashboardPage(true);
                LayoutAll(form);
                var warning = One<Panel>(form, panel => panel.AccessibleName == "Span failure warning");
                var warningHeading = One<Label>(warning, label => label.AccessibleName == "Span failed");
                var message = One<Label>(warning, label => label.AccessibleName == "Layout notice instructions");
                var dismiss = One<Button>(warning, button => button.AccessibleName == "Dismiss span failure warning");
                if (!warning.Visible || warningHeading.Bottom > message.Top || message.Right >= dismiss.Left
                    || !warning.ClientRectangle.Contains(message.Bounds))
                    throw new Exception("The span failure warning must remain visible and fit across dashboard updates.");
                var guidance = (Panel)warning.Parent;
                var toggle = One<Button>(guidance, button => button.Text == "Hide");
                int expandedHeight = guidance.Height;
                toggle.PerformClick();
                form.SetLayoutNotice(123, CompanionForm.ReloadLayoutInstruction);
                form.SelectDashboardPage(false);
                if (toggle.Text != "Show" || warning.Visible || guidance.Height >= expandedHeight)
                    throw new Exception("A new notice or changing tabs reopened hidden span guidance.");
                using (var reopened = new CompanionForm())
                {
                    var body = One<Label>(reopened, label => label.AccessibleName == "Span guidance instructions");
                    if (!body.Parent.Controls.OfType<Button>().Any(button => button.Text == "Show"))
                        throw new Exception("A reopened dashboard lost its span guidance preference.");
                }
                toggle.PerformClick();
                if (!warning.Visible || toggle.Text != "Hide")
                    throw new Exception("Showing guidance must reveal the current notice.");
                if (warning.AccessibleName != "Layout reminder" || message.Text != CompanionForm.ReloadLayoutInstruction)
                    throw new Exception("A successful span must replace the warning with the normal reminder.");
                form.SetLayoutNotice(0, "");
                form.SelectDashboardPage(false);

                Application.DoEvents();
                form.EndDashboardTutorial(false);
                form.SetDashboardSectionExpanded(status, false, false);
                Application.DoEvents();
                // On short desktops both tabs can reach the same working-area limit.
                // Compare navigation against the fitted height of compact Setup.
                form.ResizeDashboardToWorkingArea(Screen.FromControl(form).WorkingArea);
                int setupHeight = form.Height;
                var activity = One<Panel>(form, panel => panel.Controls.OfType<Label>().Any(label => label.Text.Trim() == "ACTIVITY LOG"));
                form.SelectDashboardPage(true);
                form.SetDashboardSectionExpanded(activity, true, false);
                Application.DoEvents();
                int advancedHeight = form.Height;
                int dashboardWidth = form.Width;
                form.SelectDashboardPage(false);
                Application.DoEvents();
                if (form.Height != setupHeight || form.Width != dashboardWidth || advancedHeight < setupHeight)
                    throw new Exception("Switching from Advanced (" + advancedHeight + ") must fit Setup (" + setupHeight + "), got " + form.Size);
                form.SelectDashboardPage(true);
                Application.DoEvents();
                if (form.Height != advancedHeight)
                    throw new Exception("Returning to expanded Advanced must restore its content height.");
                form.SelectDashboardPage(false);
                form.SetDashboardSectionExpanded(status, false, true);
                form.SetDashboardSectionExpanded(guidance, false, false);
                CheckDisplayListHeight(form, One<Panel>(form, panel =>
                    panel.Controls.OfType<Label>().Any(label => label.Text == "CONFIGURATION")));
                form.Hide();
            }
            Console.WriteLine("PASS: dashboard grows in Setup and Advanced; span failure warning fits and survives status updates");
        }

        private static void CheckIdlePolling()
        {
            using (var form = new CompanionForm())
            {
                var flags = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
                var type = typeof(CompanionForm);
                var timer = (Timer)type.GetField("monitorTimer", flags).GetValue(form);
                timer.Dispose();
                type.GetField("monitorTimer", flags).SetValue(form, null);
                form.ShowInTaskbar = false;
                form.Show();
                var diagnostics = (Panel)type.GetField("diagnosticsPanel", flags).GetValue(form);
                var scale = (Label)type.GetField("lblScaleInfo", flags).GetValue(form);
                var edges = (Label)type.GetField("lblDisplayAlignment", flags).GetValue(form);
                var preview = (Control)type.GetField("displayPreview", flags).GetValue(form);
                var refresh = type.GetMethod("RefreshColorStatus", flags);
                var game = new Rectangle(0, 0, 2560, 1440);
                var work = new Rectangle(-1440, -1114, 1440, 2560);
                var displays = new List<MonitorSelection.Display> {
                    new MonitorSelection.Display { Index = 0, DeviceName = "FixtureGame", Bounds = game, Primary = true },
                    new MonitorSelection.Display { Index = 1, DeviceName = "FixtureWork", Bounds = work }
                };
                var plan = new MonitorSelection.Plan { MainhandIndex = 0, WorkspaceIndex = 1, Indices = new[] {0, 1},
                    Bounds = Rectangle.Union(game, work), MainhandBounds = game, WorkspaceBounds = work };
                var client = new AddonStatus { Installed = true, WowDir = "_forever_", Version = "2.1.5", ReleaseTag = "beta.45" };
                Action poll = () => {
                    refresh.Invoke(form, new object[] { displays, plan, null });
                    form.UpdateClientStatus(client, true);
                    Application.DoEvents();
                };
                int layouts = 0, paints = 0, textChanges = 0, previewInvalidations = 0;
                foreach (Control control in Descendants(form))
                {
                    control.Layout += (s, e) => layouts++;
                    control.Paint += (s, e) => paints++;
                    if (control is Label) control.TextChanged += (s, e) => textChanges++;
                }
                preview.Invalidated += (s, e) => previewInvalidations++;
                bool quiet = true;
                foreach (bool custom in new[] {false,true})
                {
                    if (custom)
                        plan.Workspaces = new[] { new MonitorSelection.WorkspaceRegion { Id = "left", DisplayIndex = 1, Bounds = work } };
                    foreach (bool advanced in new[] {false,true})
                    {
                        form.SelectDashboardPage(advanced);
                        form.SetDashboardSectionExpanded(diagnostics, true, false);
                        poll();
                        Application.DoEvents();
                        layouts = paints = textChanges = previewInvalidations = 0;
                        for (int i = 0; i < 6; i++) poll();
                        Console.WriteLine("Idle {0} {1}: {2} layouts, {3} paints, {4} label changes, {5} preview invalidations in 6 polls.",
                            advanced ? "Advanced" : "Setup", custom ? "multi-region" : "standard",
                            layouts, paints, textChanges, previewInvalidations);
                        quiet &= layouts == 0 && textChanges == 0 && previewInvalidations == 0;
                    }
                }
                if (!quiet) throw new Exception("Unchanged display snapshots caused dashboard updates.");
                string detail = (string)type.GetField("colorDiagnostics", flags).GetValue(form);
                if (edges.Text.Length != 0 || scale.Text.Contains("pixel area")
                    || !detail.Contains("6 px apart") || !detail.Contains("pixel area"))
                    throw new Exception("Minor alignment and pixel details should be available in copied diagnostics only.");
                displays[1].Bounds = new Rectangle(-1440, 240, 1440, 2560);
                plan.Workspaces[0].Bounds = displays[1].Bounds;
                plan.Bounds = Rectangle.Union(game, displays[1].Bounds);
                layouts = paints = textChanges = previewInvalidations = 0;
                poll();
                if (!edges.Text.Contains("Windows Display Settings") || previewInvalidations == 0 || paints == 0)
                    throw new Exception("Changed geometry must refresh the preview and actionable guidance.");
                Console.WriteLine("Changed layout refreshed guidance and preview ({0} layouts, {1} paints).", layouts, paints);
                plan = null;
                client.Installed = false;
                client.SetupHint = "Install the addon for this test client.";
                poll();
                if (scale.Text.Length != 0 || edges.Text.Length != 0 ||
                    !Descendants(form).OfType<Label>().Any(label => label.Text == client.SetupHint))
                    throw new Exception("Losing the plan and addon must clear the display status and refresh client guidance.");
            }
        }

        private static void CheckDashboardTrayMenuDisposal()
        {
            using (var form = new CompanionForm())
            {
                var tray = (NotifyIcon)typeof(CompanionForm).GetField("trayIcon",
                    System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).GetValue(form);
                ContextMenuStrip menu = tray.ContextMenuStrip;
                IntPtr popupWindow = menu.Handle;
                if (popupWindow == IntPtr.Zero) throw new Exception("The tray menu fixture requires a native handle.");
                form.Dispose();
                if (!menu.IsDisposed || menu.IsHandleCreated)
                    throw new Exception("The dashboard left its tray menu or its native window alive after disposal.");
            }
            Console.WriteLine("PASS: disposing the dashboard releases its tray menu and native window");
        }

        private static void CheckDisposedPolling()
        {
            const System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
            using (var form = new CompanionForm())
            {
                var timer = (Timer)typeof(CompanionForm).GetField("monitorTimer", flags).GetValue(form);
                var log = (RichTextBox)typeof(CompanionForm).GetField("logBox", flags).GetValue(form);
                if (!timer.Enabled || log.Handle == IntPtr.Zero) throw new Exception("Expected a running monitor and live log window.");
                form.Dispose();
                if (timer.Enabled || !log.IsDisposed) throw new Exception("Dashboard disposal left its monitor or log active.");
                typeof(CompanionForm).GetMethod("ResumeUiPolling", flags).Invoke(form, null);
                typeof(CompanionForm).GetMethod("OnTimerTick", flags).Invoke(form, null);
                typeof(CompanionForm).GetMethod("AddLog", flags).Invoke(form, new object[]{"late dashboard callback"});
                if (timer.Enabled || log.IsHandleCreated) throw new Exception("Late dashboard work reactivated a disposed control.");
            }
            Console.WriteLine("PASS: disposing an active dashboard stops polling and ignores late ticks, resume requests and Activity Log updates");
        }

        private static MonitorSelection.Display PlannerDisplay(int number, string name, int left, int width)
        {
            return new MonitorSelection.Display {
                Index = number - 1, DeviceName = @"\\.\DISPLAY" + number, StableId = "fixture-display-" + number,
                FriendlyName = name, Primary = number == 1, Bounds = new Rectangle(left, 0, width, 1080),
                WorkArea = new Rectangle(left, 0, width, 1040)
            };
        }

        // A WinForms timer commits slider edits and refreshes changes made outside the app.
        private static void WaitForHover(Func<bool> matches, string expectation)
        {
            var elapsed = System.Diagnostics.Stopwatch.StartNew();
            while (!matches()) {
                if (elapsed.ElapsedMilliseconds > 7000)
                    throw new Exception(expectation + " Windows reports " + MultiboxWindows.ReadHoverSettings());
                Application.DoEvents();
                System.Threading.Thread.Sleep(15);
            }
        }

        private static void CheckDelayedHoverFocus(Control planner)
        {
            var check = One<Button>(planner, b => b.Text == "Check hover focus");
            var result = One<Label>(planner, label => label.AccessibleName == "Window layout result");
            var settings = MultiboxWindows.ReadHoverSettings();
            check.PerformClick();
            if (check.Enabled || !result.Text.Contains("Move the pointer"))
                throw new Exception("Starting a focus check must immediately show the sampling instructions.");

            using (var other = new Form { Text = "Focus check fixture", ShowInTaskbar = false }) {
                other.Show();
                other.Activate();
                bool responsive = false;
                other.BeginInvoke(new Action(() => responsive = !check.Enabled));
                WaitForHover(() => responsive && Form.ActiveForm == other,
                    "The second test window could not receive focus and process messages during the check.");
                var foreground = NativeMethods.GetForegroundWindow();
                WaitForHover(() => check.Enabled, "The delayed focus observation did not finish.");
                if (Form.ActiveForm != other || NativeMethods.GetForegroundWindow() != foreground)
                    throw new Exception("Reporting the focus check changed the foreground window.");
                foreach (string field in new[] { "Hover focus check", "Under the pointer", "Foreground", "Windows hover",
                    settings.DelayMs + " ms", "bring to front" })
                    if (result.Text.IndexOf(field, StringComparison.OrdinalIgnoreCase) < 0)
                        throw new Exception("Missing '" + field + "' in focus result: " + result.Text);
                if (!settings.Equals(MultiboxWindows.ReadHoverSettings()))
                    throw new Exception("The focus check must only observe the current hover settings.");
            }
        }

        private static void CheckPlannerHover(Control planner)
        {
            var enabled = One<CheckBox>(planner, box => box.Text == "Hover to activate windows");
            var raise = One<CheckBox>(planner, box => box.Text == "Bring window to front when activated");
            var delay = One<TrackBar>(planner, bar => bar.AccessibleName == "Hover delay");
            var reset = One<Button>(planner, button => button.Text == "Reset to default");
            var restore = One<Button>(planner, button => button.Text == "Restore original hover settings");
            var prior = MultiboxWindows.ReadHoverSettings();
            // The test executable already uses a temporary preferences file. This raw Windows
            // value is deliberately outside the slider range to check that restoring is lossless.
            var baseline = new HoverSettings(false, 730, false);
            var active = new HoverSettings(true, 30, false);
            try {
                MultiboxWindows.WriteHoverSettings(baseline);
                WaitForHover(() => !enabled.Checked && !delay.Visible && delay.Value == delay.Maximum,
                    "The visible planner did not observe the external desktop setting.");
                if (restore.Enabled || !baseline.Equals(MultiboxWindows.ReadHoverSettings()))
                    throw new Exception("Refreshing an external setting must not save or change it.");

                enabled.AccessibilityObject.DoDefaultAction();
                WaitForHover(() => active.Equals(MultiboxWindows.ReadHoverSettings()) && raise.Visible && delay.Value == 30,
                    "Enabling hover must apply 30 ms and preserve the window stacking preference.");
                if (reset.Enabled || !restore.Enabled || delay.SmallChange != 5 || delay.LargeChange != 50)
                    throw new Exception("Unexpected hover step sizes or reset/restore button state.");

                raise.AccessibilityObject.DoDefaultAction();
                active = active.WithBringToFront(true);
                WaitForHover(() => raise.Checked && active.Equals(MultiboxWindows.ReadHoverSettings()),
                    "Enabling raise-on-hover did not update Windows.");
                delay.Value = 172;
                WaitForHover(() => active.WithDelay(170).Equals(MultiboxWindows.ReadHoverSettings()) && delay.Value == 170,
                    "The settled slider value must commit in 5 ms increments.");
                reset.PerformClick();
                WaitForHover(() => active.Equals(MultiboxWindows.ReadHoverSettings()) && delay.Value == 30,
                    "Resetting the delay must preserve tracking and stacking.");

                var external = new HoverSettings(true, 213, false);
                MultiboxWindows.WriteHoverSettings(external);
                WaitForHover(() => !raise.Checked && delay.Value == 213,
                    "External foreground and delay changes were not reflected while the tab was open.");
                if (!external.Equals(MultiboxWindows.ReadHoverSettings()))
                    throw new Exception("Displaying an external delay must not round it in Windows.");
                enabled.AccessibilityObject.DoDefaultAction();
                WaitForHover(() => external.WithEnabled(false).Equals(MultiboxWindows.ReadHoverSettings()) && !delay.Visible,
                    "Disabling tracking must leave the external delay and stacking preference intact.");
                enabled.AccessibilityObject.DoDefaultAction();
                WaitForHover(() => new HoverSettings(true, 30, false).Equals(MultiboxWindows.ReadHoverSettings()),
                    "Re-enabling hover must reset the previous delay.");
                restore.PerformClick();
                WaitForHover(() => baseline.Equals(MultiboxWindows.ReadHoverSettings()) && !restore.Enabled,
                    "Restore original must recover all three settings as they were before the first user change.");
                CheckDelayedHoverFocus(planner);
            }
            finally {
                MultiboxWindows.WriteHoverSettings(prior);
            }
            Console.WriteLine("PASS: native hover controls, 30 ms activation, stacking, settled slider, external refresh and exact restore.");
        }

        private static void OpenAndCloseNameEditor(Form owner, Button entry)
        {
            bool opened = false;
            owner.BeginInvoke(new Action(() => {
                var editor = Application.OpenForms.OfType<CharacterNamesDialog>().SingleOrDefault();
                if (editor != null) {
                    opened = editor.Modal && editor.Owner == owner;
                    One<Button>(editor, button => button.Text == "Close").PerformClick();
                }
            }));
            entry.PerformClick();
            if (!opened) throw new Exception("The dashboard action did not open the character name editor.");
        }

        private static void CheckCharacterNamesDialog()
        {
            using (var first = new Form { Text = "World of Warcraft", ShowInTaskbar = false })
            using (var second = new Form { Text = "World of Warcraft", ShowInTaskbar = false })
            using (var process = System.Diagnostics.Process.GetCurrentProcess()) {
                first.Show();
                second.Show();
                long started = process.StartTime.ToUniversalTime().Ticks;
                var names = new Dictionary<string, string>();
                Func<List<WoWClientWindow>> scan = () => {
                    var clients = new List<WoWClientWindow> {
                        new WoWClientWindow(process.Id, started, first.Handle, "World of Warcraft", "Wow"),
                        new WoWClientWindow(process.Id, started, second.Handle, "WoW - Aria", "Wow")
                    };
                    CharacterNames.Apply(clients, names);
                    return clients;
                };
                var initial = scan();
                using (var dialog = new CharacterNamesDialog(scan,
                    w => new List<string> { w.SameWindow(initial[0]) ? "Orion-Realm" : "Lyra-Realm" },
                    (w, name) => CharacterNames.Assign(w, name, names), initial[0])) {
                    dialog.Show();
                    var windows = One<ComboBox>(dialog, box => box.AccessibleName == "Running WoW client");
                    var editor = One<ComboBox>(dialog, box => box.AccessibleName == "Character name and realm");
                    var pick = One<Button>(dialog, button => button.Text == "Pick in WoW");
                    var save = One<Button>(dialog, button => button.Text == "Save name");
                    var clear = One<Button>(dialog, button => button.Text == "Use window title");
                    if (!initial[0].SameWindow(windows.SelectedItem as WoWClientWindow) || editor.Text != "" ||
                        editor.Items.Count != 1 || save.Enabled || clear.Enabled)
                        throw new Exception("The name editor must start on the requested window without guessing a character.");

                    pick.PerformClick();
                    second.Activate();
                    WaitForHover(() => pick.Enabled, "Picking the active character window did not finish.");
                    if (!initial[1].SameWindow(windows.SelectedItem as WoWClientWindow) || Form.ActiveForm != second ||
                        editor.Text != "Aria" || !editor.Items.Contains("Lyra-Realm") || editor.Items.Contains("Orion-Realm"))
                        throw new Exception("Foreground picking must select the exact HWND and load its suggestions without stealing focus. " +
                            One<Label>(dialog, label => label.AccessibleName == "Character name status").Text +
                            "; selected=" + windows.SelectedIndex + ", name=" + editor.Text + ", focused=" + (Form.ActiveForm == second) +
                            ", wanted=" + second.Handle + ", foreground=" + NativeMethods.GetForegroundWindow());
                    dialog.Activate();
                    editor.SelectedItem = "Lyra-Realm";
                    save.PerformClick();
                    if (scan()[1].DisplayName != "Lyra-Realm" || !clear.Enabled)
                        throw new Exception("Selecting a roster suggestion must name the selected live window.");
                    editor.Text = "Mythra-Silvermoon";
                    save.PerformClick();
                    if (scan()[1].DisplayName != "Mythra-Silvermoon" || scan()[0].AssignedCharacterName != "")
                        throw new Exception("Typing a name must update only the selected live window.");
                    clear.PerformClick();
                    if (scan()[1].DisplayName != "Aria" || editor.Text != "Aria" || clear.Enabled)
                        throw new Exception("Use window title must clear the override and redisplay the current title.");
                }
            }
            Console.WriteLine("PASS: character name picker, typed names, installation suggestions and reset to window title.");
        }

        private static void CheckKeepLayoutPreference(Control planner)
        {
            const string caption = "Keep layout after Exit Companion";
            var keep = One<CheckBox>(planner, box => box.Text == caption);
            var restore = One<Button>(planner, button => button.Text == "Restore windows");
            var hover = One<CheckBox>(planner, box => box.Text == "Hover to activate windows");
            var windowsHover = MultiboxWindows.ReadHoverSettings();
            if (!keep.Visible || !keep.Enabled || keep.Checked || restore.Enabled)
                throw new Exception("A fresh planner must offer an unchecked Keep layout option and have no windows to restore.");

            foreach (bool expected in new[] { true, false }) {
                keep.AccessibilityObject.DoDefaultAction();
                if (keep.Checked != expected || restore.Enabled || hover.Checked != windowsHover.Enabled ||
                    !windowsHover.Equals(MultiboxWindows.ReadHoverSettings()))
                    throw new Exception("Changing Keep layout changed window or hover state.");
                using (var reopened = new CompanionForm())
                    if (One<CheckBox>(reopened, box => box.Text == caption).Checked != expected)
                        throw new Exception("The Keep layout preference did not survive reopening the Companion.");
            }

            var pathField = typeof(CompanionForm).GetField("configPath",
                System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
            string path = (string)pathField.GetValue(null);
            try {
                // The isolated INI already exists. It cannot also be a settings directory.
                pathField.SetValue(null, System.IO.Path.Combine(path, "unwritable.ini"));
                keep.AccessibilityObject.DoDefaultAction();
                string message = One<Label>(planner, label => label.AccessibleName == "Window layout result").Text;
                if (keep.Checked || message.IndexOf("Could not save the exit preference", StringComparison.OrdinalIgnoreCase) < 0)
                    throw new Exception("A failed preference write must restore the checkbox and explain the failure: " + message);
            }
            finally { pathField.SetValue(null, path); }
            Console.WriteLine("PASS: optional keep-on-exit preference, persistence, independent hover settings and failed-write feedback.");
        }

        private static void CheckRestoreWithEmptySlots()
        {
            const System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
            using (var form = new CompanionForm()) {
                var type = typeof(CompanionForm);
                type.GetField("startupIntroductionScheduled", flags).SetValue(form, true);
                form.Show();
                var timer = (Timer)type.GetField("monitorTimer", flags).GetValue(form);
                if (timer != null) timer.Stop();
                One<Button>(form, button => button.AccessibleName == "Multibox tab").PerformClick();
                UseManualSelection(form);
                var apply = One<Button>(form, button => button.Text == "Apply layout");
                var restore = One<Button>(form, button => button.Text == "Restore windows");
                var status = One<Label>(form, label => label.AccessibleName == "Window layout result");

                // Simulate discovery before and after the saved game window becomes visible.
                // This deliberately nonexistent PID lets the next real scan exercise closing before Restore.
                var client = new WoWClientWindow(int.MaxValue, 1, new IntPtr(23), "WoW - Aria", "Wow");
                var clients = new List<WoWClientWindow> { client };
                var session = (MultiboxSession)type.GetProperty("RetainedMultibox", flags).GetValue(form, null);
                var manager = (MultiboxWindows)type.GetField("multiboxWindows", flags).GetValue(form);
                var settings = (Dictionary<string, string>)type.GetField("appSettings",
                    System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static).GetValue(null);
                var scope = MultiboxSession.CurrentScope((int)type.GetField("currentSessionId", flags).GetValue(form));
                string originalKey = MultiboxWindows.OriginalKey(client);
                settings[originalKey] = scope + "|v1|0|1|-1|-1|-1|-1|10|20|810|620|0|0|800|600|1|0";
                foreach (var scan in new[] { new List<WoWClientWindow>(), clients }) {
                    session.Read(settings, scan, new HashSet<int> { client.Pid });
                    type.GetField("knownClients", flags).SetValue(form, scan);
                    type.GetMethod("RefreshMultiboxRows", flags).Invoke(form, new object[] { scan, null });
                    if (!restore.Enabled || apply.Enabled || manager.HasChanges(client) != (scan.Count != 0))
                        throw new Exception("Restore must be available while the saved client is pending and after its exact window is recognized.");
                }
                var slot = One<ComboBox>(form, box => box.AccessibleName == "Client for slot 1");
                if (slot.SelectedIndex != 0 || apply.Enabled || !restore.Enabled || !restore.Visible ||
                    status.Text.IndexOf("Choose Restore windows", StringComparison.OrdinalIgnoreCase) < 0)
                    throw new Exception("An imported baseline must offer Restore without assigning the client to a slot: " + status.Text);
                var hover = MultiboxWindows.ReadHoverSettings();
                restore.PerformClick();
                if (manager.HasChanges(client) || settings.ContainsKey(originalKey) || restore.Enabled || apply.Enabled ||
                    !hover.Equals(MultiboxWindows.ReadHoverSettings()))
                    throw new Exception("Explicit Restore with a closed client failed to clear the pending action or changed hover settings.");
            }
            Console.WriteLine("PASS: reopened planner offers Restore for an imported baseline with empty slots and handles the client closing.");
        }

        private static void CheckMonitorCoverage(CompanionForm form, Control planner, MultiboxMonitorMap map,
            List<MonitorSelection.Display> displays, Func<int, ComboBox> monitor)
        {
            const System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
            const string caption = "Use full monitor (cover taskbar)";
            var full = One<CheckBox>(planner, box => box.Text == caption);
            var titles = One<CheckBox>(planner, box => box.Text == "Remove Title Bars");
            if (!full.Checked || titles.Checked)
                throw new Exception("Fresh preferences must cover the full monitor and preserve title bars.");

            var plan = typeof(CompanionForm).GetMethod("PlannedRectangles", flags);
            var items = typeof(MultiboxMonitorMap).GetField("items", flags);
            Action<int, Rectangle> expectSlot = (number, expected) => {
                var rectangles = (List<MultiboxMonitorMap.Slot>)plan.Invoke(form, null);
                var projected = (List<MultiboxMonitorMap.MapItem>)items.GetValue(map);
                Rectangle placement = rectangles.Single(slot => slot.Number == number).Bounds;
                Rectangle preview = projected.Single(item => item.Slot != null && item.Slot.Number == number).Slot.Bounds;
                if (placement != expected || preview != expected)
                    throw new Exception("Slot " + number + " coverage: expected " + expected + ", placement " + placement + ", preview " + preview);
            };
            for (int i = 0; i < displays.Count; i++) expectSlot(i + 1, displays[i].Bounds);
            One<Button>(planner, button => button.AccessibleName == "Select slot 1").PerformClick();
            var size = One<Label>(planner, label => label.AccessibleName == "Selected slot size");
            if (!size.Text.Contains("1920 × 1080") || !size.Text.Contains("outer window"))
                throw new Exception("Full-monitor framed size is incorrect: " + size.Text);
            titles.AccessibilityObject.DoDefaultAction();
            if (!full.Checked || !size.Text.Contains("1920 × 1080") || !size.Text.Contains("borderless game area"))
                throw new Exception("Full-monitor borderless size is incorrect: " + size.Text);
            titles.AccessibilityObject.DoDefaultAction();
            full.AccessibilityObject.DoDefaultAction();
            if (full.Checked || titles.Checked || !size.Text.Contains("1920 × 1040"))
                throw new Exception("Opting out must keep the frame and report the taskbar-reserved size: " + size.Text);
            for (int i = 0; i < displays.Count; i++) expectSlot(i + 1, displays[i].WorkArea);

            using (var reopened = new CompanionForm())
                if (One<CheckBox>(reopened, box => box.Text == caption).Checked)
                    throw new Exception("Opting out of full-monitor placement must survive reopening the Companion.");

            // Put two clients on the left monitor. The layout must divide the chosen area,
            // including its negative origin, instead of giving each slot the entire display.
            monitor(1).SelectedIndex = 2;
            foreach (bool cover in new[] { false, true }) {
                if (cover) full.AccessibilityObject.DoDefaultAction();
                var area = cover ? displays[1].Bounds : displays[1].WorkArea;
                var cells = MultiboxWindows.Slots(area, 2, MultiboxLayout.Grid);
                expectSlot(1, cells[0]);
                expectSlot(2, cells[1]);
            }
            monitor(1).SelectedIndex = 1;
            expectSlot(1, displays[0].Bounds);
            using (var reopened = new CompanionForm())
                if (!One<CheckBox>(reopened, box => box.Text == caption).Checked)
                    throw new Exception("Re-enabling full-monitor placement must survive reopening the Companion.");
            Console.WriteLine("PASS: persisted full-monitor/work-area choices, independent title bars, and matching map and placement rectangles.");
        }

        private static Point MapCenter(Rectangle area)
        {
            return new Point(area.Left + area.Width / 2, area.Top + area.Height / 2);
        }

        private static void MapMouse(MultiboxMonitorMap map, string method, Point position)
        {
            const System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
            var args = new MouseEventArgs(MouseButtons.Left, 1, position.X, position.Y, 0);
            typeof(MultiboxMonitorMap).GetMethod(method, flags).Invoke(map, new object[] { args });
        }

        private static void DragTile(MultiboxMonitorMap map, Point from, Point to)
        {
            MapMouse(map, "OnMouseDown", from);
            MapMouse(map, "OnMouseMove", to);
            MapMouse(map, "OnMouseUp", to);
            if (map.Capture) throw new Exception("A drop left the monitor map holding mouse capture.");
        }

        private static IList<MultiboxMonitorMap.Slot> SquadTiles(CompanionForm form)
        {
            const System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
            var map = One<MultiboxMonitorMap>(form, control => true);
            return (IList<MultiboxMonitorMap.Slot>)typeof(MultiboxMonitorMap).GetField("slots", flags).GetValue(map);
        }

        private static Rectangle[] SquadPositions(CompanionForm form)
        {
            return SquadTiles(form).OrderBy(t => t.Number).Select(t => t.Bounds).ToArray();
        }

        private static void UseManualSelection(CompanionForm form)
        {
            var picker = One<ComboBox>(form, box => box.AccessibleName == "Squad");
            picker.SelectedItem = "Manual selection";
            if (picker.Text != "Manual selection" || !One<ComboBox>(form, box => box.AccessibleName == "Client for slot 1").Enabled)
                throw new Exception("Manual selection must unlock the individual client pickers.");
        }

        private static void SavePlannerPreview(CompanionForm form, Control planner)
        {
            var path = Environment.GetEnvironmentVariable("OFFHAND_MULTIBOX_PREVIEW");
            if (string.IsNullOrEmpty(path)) return;
            Application.DoEvents();
            LayoutAll(form);
            using (var bitmap = new Bitmap(planner.Width, planner.Height)) {
                planner.DrawToBitmap(bitmap, new Rectangle(Point.Empty, planner.Size));
                bitmap.Save(path, System.Drawing.Imaging.ImageFormat.Png);
            }
        }

        private static void CheckAutomaticPlan(CompanionForm form, Control planner)
        {
            const System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
            var type = typeof(CompanionForm);
            var selection = (WoWClientSelection)type.GetField("clientSelection", flags).GetValue(form);
            var displays = (List<MonitorSelection.Display>)type.GetField("uiDisplays", flags).GetValue(form);
            // Index by launch number, independently of the order in which the map draws each stack.
            var upperLeft = new Rectangle(-2560, 0, 2560, 720);
            var lowerLeft = new Rectangle(-2560, 720, 2560, 720);
            var upperRight = new Rectangle(2560, 0, 2560, 720);
            var lowerRight = new Rectangle(2560, 720, 2560, 720);
            var expected = new[] { upperRight, displays[1].Bounds, upperLeft, lowerLeft, lowerRight };
            type.GetField("remoteState", flags).SetValue(form, RemoteDesktop.State.Local);
            Func<string, ComboBox> picker = name => One<ComboBox>(planner, c => c.AccessibleName == name);
            if (picker("Squad").Text != "Automatic · launch order")
                throw new Exception("A fresh installation must bind by launch time without first saving a squad.");

            // Both the PID order and the order in which the windows are found disagree with launch time.
            var launches = Enumerable.Range(1, 6).Select(i =>
                new WoWClientWindow(40000 - i, i, new IntPtr(500 + i), "World of Warcraft", "Wow")).ToArray();
            // The planner may also be opened after both processes already have a window.
            using (var openedLate = new CompanionForm()) {
                var running = new List<WoWClientWindow> { launches[1], launches[0] };
                type.GetField("uiDisplays", flags).SetValue(openedLate, displays);
                type.GetField("knownClients", flags).SetValue(openedLate, running);
                type.GetMethod("RefreshMultiboxRows", flags).Invoke(openedLate, new object[] { running, null });
                var rows = (System.Collections.IList)type.GetField("plannerSlots", flags).GetValue(openedLate);
                if (rows.Count != 5 || !SquadPositions(openedLate).SequenceEqual(expected) ||
                    !launches[0].SameWindow((WoWClientWindow)rows[0].GetType().GetField("Client", flags).GetValue(rows[0])) ||
                    !launches[1].SameWindow((WoWClientWindow)rows[1].GetType().GetField("Client", flags).GetValue(rows[1])))
                    throw new Exception("Opening Multibox after two launches must put the first on the upper right and the second in the center.");
            }
            Action<int, int> scan = (running, count) => {
                var clients = launches.Take(running).Reverse().ToList();
                type.GetField("knownClients", flags).SetValue(form, clients);
                type.GetMethod("RefreshClientPicker", flags).Invoke(form, new object[] { clients, selection.Current, running > 0 });
                var slots = (System.Collections.IList)type.GetField("plannerSlots", flags).GetValue(form);
                if (slots.Count != count)
                    throw new Exception("Expected " + count + " slots for " + running + " launches, found " + slots.Count);
                for (int i = 0; i < count; i++) {
                    var actual = (WoWClientWindow)slots[i].GetType().GetField("Client", flags).GetValue(slots[i]);
                    var row = picker("Client for slot " + (i + 1));
                    if ((i < running ? !launches[i].SameWindow(actual) : actual != null) || row.Enabled ||
                        row.Text != "Client " + (i + 1) + (i < running ? " · Running" : " · Waiting"))
                        throw new Exception("Wrong automatic binding or label for launch " + (i + 1) + ": " + row.Text);
                }
                if (SquadTiles(form).Any(t => t.Label.Contains("PID")))
                    throw new Exception("The map still requires recognizing clients by PID in automatic mode.");
            };
            var span = One<CheckBox>(planner, box => box.AccessibleName == "Use Offhand span");
            var spanAction = One<Button>(planner, b => b.AccessibleName == "Span WoW Now with Offhand");
            Func<WoWClientWindow> owner = () => (WoWClientWindow)type.GetProperty("PlannerSpanClient", flags).GetValue(form, null);
            Action<int> countSlots = n => One<Button>(planner, b => b.AccessibleName == "Slot count " + n).PerformClick();
            selection.Select(null);
            scan(0, 5);
            if (span.Checked || picker("Window ratio").SelectedIndex != 0 || !SquadPositions(form).SequenceEqual(expected))
                throw new Exception("Automatic must start with 3 above 4 on the left, 2 centered and 1 above 5 on the right.");

            selection.Select(launches[0]); // Setup can already have selected the first (and only) window.
            scan(1, 5);
            span.Checked = true;
            if (owner() != null || spanAction.Enabled || !picker("Offhand client").Text.Contains("Client 2") ||
                picker("Monitor for slot 2").Enabled || !picker("Monitor for slot 1").Enabled ||
                !One<Button>(planner, b => b.Text == "Apply layout").Enabled)
                throw new Exception("Offhand must wait for client 2 and allow placement of client 1 on the right.");
            scan(2, 5);
            if (!launches[1].SameWindow(owner()) || !spanAction.Enabled ||
                SquadTiles(form).Where(t => t.IsOffhand).Any(t => !t.Label.Contains("Client 2")))
                throw new Exception("Offhand must follow the second launch even if Setup has selected the first.");
            var spanStatus = (Label)type.GetField("plannerSpanStatus", flags).GetValue(form);
            var checking = (string)type.GetProperty("CheckingSpan", System.Reflection.BindingFlags.NonPublic |
                System.Reflection.BindingFlags.Static).GetValue(null, null);
            form.SetLayoutNotice(launches[1].Pid, checking);
            if (spanStatus.Text != checking)
                throw new Exception("Multibox must wait for WoW to keep the span before suggesting a reload.");
            form.SetLayoutNotice(launches[0].Pid, CompanionForm.ReloadLayoutInstruction);
            if (spanStatus.Text == CompanionForm.ReloadLayoutInstruction)
                throw new Exception("A side client must not confirm the main span.");
            form.SetLayoutNotice(launches[1].Pid, CompanionForm.ReloadLayoutInstruction);
            if (spanStatus.Text != CompanionForm.ReloadLayoutInstruction)
                throw new Exception("Multibox lost the confirmed span notice.");
            form.SetLayoutNotice(0, "");
            span.Checked = false;
            if (!SquadPositions(form).SequenceEqual(expected))
                throw new Exception("A late second client changed the five-slot plan.");
            CheckCenterAndUpper(form, 1, launches[1], () => scan(2, 5), 2);
            scan(5, 5);
            var monitors = Enumerable.Range(1, 5).Select(i => picker("Monitor for slot " + i).SelectedIndex);
            if (!SquadPositions(form).SequenceEqual(expected) || !monitors.SequenceEqual(new[] { 3, 2, 1, 1, 3 }))
                throw new Exception("The map and monitor selectors must put 3/4 on the left, 2 in the center and 1/5 on the right.");
            SavePlannerPreview(form, planner);
            scan(6, 6);
            var six = SquadPositions(form);
            if (six[2] != new Rectangle(-2560, 480, 2560, 480) || six[3] != new Rectangle(-2560, 960, 2560, 480))
                throw new Exception("Growing past five clients must keep the original six-client order.");
            scan(0, 6);
            countSlots(5);
            One<Button>(planner, b => b.AccessibleName == "CenterSides layout").PerformClick();
            scan(2, 5);
            if (!SquadPositions(form).SequenceEqual(expected) || !One<Button>(planner, b => b.Text == "Apply layout").Enabled)
                throw new Exception("Reapplying Center + sides lost the automatic five-client arrangement.");
            var moved = new Rectangle(3200, 60, 960, 540);
            type.GetMethod("MovePlannerSlot", flags).Invoke(form, new object[] { 1, 2, moved });
            if (SquadPositions(form)[0] != moved) throw new Exception("Could not stage a custom side slot.");
            CheckCenterAndUpper(form, 1, launches[1], () => scan(2, 5), 2);
            var autoHide = One<CheckBox>(planner, box => box.Text == "Auto-hide all Windows taskbars");
            if (autoHide.AutoCheck || (Environment.OSVersion.Platform == PlatformID.Win32NT &&
                (!autoHide.Enabled || autoHide.Checked != MultiboxTaskbar.ReadAutoHide())))
                throw new Exception("Taskbar auto-hide must reflect the actual Windows setting.");
            span.Checked = true;
            var positions = SquadPositions(form);
            var unreserved = FourDisplays(false);
            foreach (var display in unreserved) display.WorkArea = display.Bounds;
            foreach (var configuration in new[] { unreserved, displays }) {
                type.GetMethod("RefreshDisplayControls", flags).Invoke(form, new object[] { configuration, false });
                scan(2, 5);
                if (!SquadPositions(form).SequenceEqual(positions) || picker("Offhand workspace display").SelectedIndex != 4 ||
                    !MonitorSelection.SameDisplays((List<MonitorSelection.Display>)type.GetField("plannerDisplays", flags).GetValue(form), configuration))
                    throw new Exception("Changing taskbar reservations lost custom side tiles, the upper span or the new work area.");
            }
            span.Checked = false;
            scan(6, 5);
            selection.Select(null);
            One<Button>(planner, b => b.AccessibleName == "CenterSides layout").PerformClick();
            countSlots(1);
            scan(1, 1);
            span.Checked = true;
            if (!launches[0].SameWindow(owner()) || !spanAction.Enabled)
                throw new Exception("An explicit one-client plan must still allow Offhand on client 1.");
            span.Checked = false;
            countSlots(2);
            scan(2, 2);
            if (!SquadPositions(form).SequenceEqual(new[] { displays[0].Bounds, displays[1].Bounds }))
                throw new Exception("An automatic duo must put client 1 on the left and client 2 in the center.");
            span.Checked = true;
            if (!launches[1].SameWindow(owner()) || !spanAction.Enabled)
                throw new Exception("Returning from a solo plan to a duo must select client 2 for Offhand.");
            span.Checked = false;
            countSlots(4);
            scan(4, 4);
            if (!SquadPositions(form).SequenceEqual(new[] { upperLeft, displays[1].Bounds, lowerLeft, displays[2].Bounds }))
                throw new Exception("The five-client swap must not change the four-client preset.");
            countSlots(5);
            scan(5, 5);
            if (!SquadPositions(form).SequenceEqual(expected))
                throw new Exception("Returning to five slots must recreate the automatic default.");
            // Recreate a 1.2.5 squad by swapping the two upper clients back.
            LayoutAll(form);
            var map = One<MultiboxMonitorMap>(planner, control => true);
            var items = (List<MultiboxMonitorMap.MapItem>)typeof(MultiboxMonitorMap).GetField("items", flags).GetValue(map);
            Func<int, Point> tileCenter = number => MapCenter(items.Single(t => t.Slot != null && t.Slot.Number == number).Area);
            DragTile(map, tileCenter(1), tileCenter(3));
            scan(5, 5);
            if (!SquadPositions(form).SequenceEqual(new[] { upperLeft, displays[1].Bounds, upperRight, lowerLeft, lowerRight }))
                throw new Exception("Dragging 1 onto 3 must exchange their positions without changing launch numbers.");
            CheckCenterAndUpper(form, 1, launches[1], () => scan(5, 5), 2);
            span.Checked = true;
            CheckSavedAutomaticSpan(form, displays, launches.Take(5).ToArray());
            if (span.Checked || picker("Squad").Text != "Automatic · launch order" || !SquadPositions(form).SequenceEqual(expected))
                throw new Exception("Returning to Automatic must restore the five-slot preset without enabling Offhand.");
            span.Checked = true;
            if (!launches[1].SameWindow(owner()))
                throw new Exception("Returning to Automatic must restore client 2 as the Offhand target.");
            UseManualSelection(form);
            if (span.Checked || owner() != null)
                throw new Exception("Switching to Manual must release the uncommitted automatic span.");
            Console.WriteLine("PASS: automatic 3/4 left, 2 main + upper, 1/5 right, saved swap, solo fallback, growth and pinned counts.");
        }

        private static void CheckSavedAutomaticSpan(CompanionForm form, List<MonitorSelection.Display> displays, WoWClientWindow[] launches)
        {
            const System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
            var type = typeof(CompanionForm);
            var classes = new[] { "Warlock", "Paladin", "Priest", "Hunter", "Mage" };
            var before = SquadPositions(form);
            Action<CompanionForm> check = planner => {
                CheckSquadBindings(planner, 2, classes, launches);
                var owner = (WoWClientWindow)type.GetProperty("PlannerSpanClient", flags).GetValue(planner, null);
                if (!launches[1].SameWindow(owner) || !SquadPositions(planner).SequenceEqual(before) ||
                    !One<ComboBox>(planner, c => c.AccessibleName == "Offhand client").Text.Contains("Paladin"))
                    throw new Exception("Saving or reopening an automatic team must retain the second launch and both Offhand displays.");
            };
            type.GetMethod("SaveSquad", flags).Invoke(form, new object[] { "Five", classes, true });
            check(form);
            using (var reopened = new CompanionForm()) {
                var clients = launches.Reverse().ToList();
                type.GetField("uiDisplays", flags).SetValue(reopened, displays);
                type.GetField("knownClients", flags).SetValue(reopened, clients);
                type.GetMethod("RefreshMultiboxRows", flags).Invoke(reopened, new object[] { clients, launches[0] });
                check(reopened);
            }
            var picker = One<ComboBox>(form, c => c.AccessibleName == "Squad");
            picker.SelectedItem = "Automatic · launch order";
            picker.SelectedItem = "Five";
            check(form);
            type.GetMethod("DeleteSquad", flags).Invoke(form, null);
        }

        private static void CheckCenterAndUpper(CompanionForm form, int center, WoWClientWindow owner, Action refresh, int mainSlot = 1)
        {
            const System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
            Func<string, ComboBox> picker = name => One<ComboBox>(form, c => c.AccessibleName == name);
            var span = One<CheckBox>(form, box => box.AccessibleName == "Use Offhand span");
            var main = picker("Main monitor");
            var workspace = picker("Offhand workspace display");
            var before = SquadPositions(form);
            if (span.Checked || main.SelectedIndex != center || before.Length != 5)
                throw new Exception("Expected a centered five-slot plan before enabling Offhand.");
            span.Checked = true;
            for (int pass = 0; pass < 2; pass++) {
                if (pass == 1) {
                    workspace.SelectedIndex = center == 0 ? 2 : 1; // Temporarily reserve the left side, then change back.
                    workspace.SelectedIndex = 4;
                }
                refresh();
                var tiles = SquadTiles(form);
                if (main.SelectedIndex != center || picker("Offhand main display").SelectedIndex != center + 1 || workspace.SelectedIndex != 4 ||
                    !tiles.Where(t => t.IsOffhand).Select(t => t.MonitorIndex).OrderBy(i => i).SequenceEqual(new[] { center, 3 }) ||
                    !tiles.Where(t => !t.IsOffhand).OrderBy(t => t.Number).Select(t => t.Bounds)
                        .SequenceEqual(before.Where((bounds, index) => index != mainSlot - 1)) ||
                    !owner.SameWindow((WoWClientWindow)typeof(CompanionForm).GetProperty("PlannerSpanClient", flags).GetValue(form, null)) ||
                    picker("Offhand client").Text.Contains("PID"))
                    throw new Exception("Center + upper Offhand changed the main client or side slots for " + picker("Squad").Text + ", pass " + pass);
            }
            span.Checked = false;
            if (!SquadPositions(form).SequenceEqual(before) || main.SelectedIndex != center)
                throw new Exception("Disabling Offhand lost the original layout for " + picker("Squad").Text);
        }

        private static void CheckSquadBindings(CompanionForm form, string[] classes, params WoWClientWindow[] expected)
        {
            CheckSquadBindings(form, 1, classes, expected);
        }

        private static void CheckSquadBindings(CompanionForm form, int mainSlot, string[] classes, WoWClientWindow[] expected)
        {
            const System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
            var slots = (System.Collections.IList)typeof(CompanionForm).GetField("plannerSlots", flags).GetValue(form);
            if (slots.Count != classes.Length) throw new Exception("Wrong slot count after switching squads: " + slots.Count);
            var tiles = SquadTiles(form);
            for (int i = 0; i < slots.Count; i++) {
                var client = (WoWClientWindow)slots[i].GetType().GetField("Client", flags).GetValue(slots[i]);
                var wanted = i < expected.Length ? expected[i] : null;
                var picker = One<ComboBox>(form, box => box.AccessibleName == "Client for slot " + (i + 1));
                if (wanted == null ? client != null : !wanted.SameWindow(client))
                    throw new Exception("Wrong launch binding for slot " + (i + 1) + " (" + classes[i] + ").");
                Color color = SquadClasses.ColorFor(classes[i]);
                var badge = One<Button>(form, button => button.AccessibleName == "Select slot " + (i + 1));
                var matches = tiles.Where(t => t.Number == i + 1 || (i + 1 == mainSlot && t.IsOffhand)).ToArray();
                if (color.IsEmpty || picker.Enabled || !picker.Text.Contains(classes[i]) || badge.ForeColor != color ||
                    matches.Length == 0 || matches.Any(t => !t.Label.Contains(classes[i]) || t.ClassColor != color))
                    throw new Exception("Missing squad class, color or locked binding for slot " + (i + 1) + ": " + picker.Text);
            }
        }

        private static void CheckSquadRestart(List<MonitorSelection.Display> displays, string[] characters, Rectangle[] saved)
        {
            const System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
            var type = typeof(CompanionForm);
            using (var form = new CompanionForm()) {
                type.GetField("uiDisplays", flags).SetValue(form, displays);
                Action<WoWClientWindow[]> scan = windows => {
                    var roster = windows.ToList();
                    type.GetField("knownClients", flags).SetValue(form, roster);
                    type.GetMethod("RefreshMultiboxRows", flags).Invoke(form, new object[] { roster, null });
                };
                scan(new WoWClientWindow[0]);
                CheckSquadBindings(form, characters);
                var picker = One<ComboBox>(form, box => box.AccessibleName == "Squad");
                if (picker.Text != "Raid" || picker.Items.Count != 4 || !picker.Items.Contains("Duo") ||
                    One<Button>(form, button => button.Text == "Apply layout").Enabled || !SquadPositions(form).SequenceEqual(saved))
                    throw new Exception("Reopening without WoW lost the active squad, a saved profile or a custom placement.");

                // Every handle and PID changed. Discovery and alphabetical order
                // both disagree with launch order, including a tie between slots 2 and 3.
                var first = new WoWClientWindow(630, 21, new IntPtr(61), "Zed", "Wow");
                var second = new WoWClientWindow(240, 22, new IntPtr(62), "Amy", "Wow");
                var third = new WoWClientWindow(450, 22, new IntPtr(63), "Bert", "Wow");
                var fourth = new WoWClientWindow(120, 23, new IntPtr(64), "Una", "Wow");
                var fifth = new WoWClientWindow(510, 24, new IntPtr(65), "Jen", "Wow");
                scan(new[] { second, first });
                CheckSquadBindings(form, characters, first, second);
                scan(new[] { third, fifth, second, first, fourth });
                CheckSquadBindings(form, characters, first, second, third, fourth, fifth);
                scan(new[] { fifth, fourth, first, third });
                CheckSquadBindings(form, characters, first, null, third, fourth, fifth);
                type.GetMethod("SaveSquad", flags).Invoke(form, new object[] { "Raid", characters, false });
                CheckSquadBindings(form, characters, first, null, third, fourth, fifth);
                type.GetField("uiDisplays", flags).SetValue(form, displays.AsEnumerable().Reverse().ToList());
                scan(new[] { third, first, fifth, fourth });
                CheckSquadBindings(form, characters, first, null, third, fourth, fifth);
                var replacement = new WoWClientWindow(240, 25, new IntPtr(66), "Kai", "Wow");
                scan(new[] { replacement, first, fifth, third, fourth });
                CheckSquadBindings(form, characters, first, replacement, third, fourth, fifth);
                if (!SquadPositions(form).SequenceEqual(saved))
                    throw new Exception("Discovery or a replacement client changed the saved squad geometry.");
            }
        }

        private static void CheckSavedSquads(CompanionForm form, List<MonitorSelection.Display> displays, List<WoWClientWindow> clients)
        {
            const System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
            var type = typeof(CompanionForm);
            Action<string, string[], bool> save = (name, members, create) =>
                type.GetMethod("SaveSquad", flags).Invoke(form, new object[] { name, members, create });
            Action<string> load = name => type.GetMethod("LoadSquad", flags).Invoke(form, new object[] { name });
            Action delete = () => type.GetMethod("DeleteSquad", flags).Invoke(form, null);
            var picker = One<ComboBox>(form, box => box.AccessibleName == "Squad");
            var span = One<CheckBox>(form, box => box.AccessibleName == "Use Offhand span");
            var originalNames = clients.Select(c => c.DisplayName).ToArray();
            var raid = new[] { "Paladin", "Priest", "Mage", "Warlock", "Hunter" };
            var duo = new[] { "Hunter", "Priest" };
            // The caller has already swapped two clients and hand-placed one on the upper screen.
            var saved = SquadPositions(form);
            save("Raid", raid, true);
            CheckSquadBindings(form, raid, clients.ToArray());
            load(null);
            UseManualSelection(form); // Teams created from Manual retain the original first-launch convention.
            One<Button>(form, b => b.AccessibleName == "Slot count 2").PerformClick();
            save("Pair", new[] { "Priest", "Hunter" }, true);
            span.Checked = true;
            One<ComboBox>(form, box => box.AccessibleName == "Offhand main display").SelectedIndex = 1;
            One<ComboBox>(form, box => box.AccessibleName == "Offhand workspace display").SelectedIndex = 2;
            save("Duo", duo, false);
            load("Raid");
            if (span.Checked || picker.Items.Contains("Pair") || !SquadPositions(form).SequenceEqual(saved))
                throw new Exception("Switching squads lost a manual placement, retained a renamed squad or leaked its span.");
            CheckSquadBindings(form, raid, clients.ToArray());
            CheckSquadRestart(displays, raid, saved);
            // A different Setup selection must not override slot 1 in an active squad.
            var selection = (WoWClientSelection)type.GetField("clientSelection", flags).GetValue(form);
            selection.Select(clients[2]);
            load("Duo");
            CheckSquadBindings(form, duo, clients[0], clients[1]);
            if (!span.Checked || !SquadTiles(form).Where(t => t.IsOffhand).Select(t => t.MonitorIndex).OrderBy(i => i).SequenceEqual(new[] { 0, 1 }) ||
                !clients[0].SameWindow((WoWClientWindow)type.GetProperty("PlannerSpanClient", flags).GetValue(form, null)))
                throw new Exception("The saved Offhand pair must use the first launch, even with other WoW clients open.");
            delete();
            selection.Select(clients[0]);
            if (span.Checked || picker.Items.Count != 3 || picker.Items.Contains("Duo"))
                throw new Exception("Deleting a squad must clear its Offhand draft and preserve the other squad.");
            load("Raid");
            delete();
            var path = (string)type.GetField("configPath", System.Reflection.BindingFlags.NonPublic |
                System.Reflection.BindingFlags.Static).GetValue(null);
            var settings = PreferenceFile.Read(path);
            if (settings.ContainsKey(MultiboxSquad.Last) || settings.Keys.Any(k => k.StartsWith(MultiboxSquad.Prefix, StringComparison.Ordinal)))
                throw new Exception("Deleted squads or their last selection survived on disk.");
            if (picker.Items.Count != 2 || picker.Text != "Automatic · launch order" || !clients.Select(c => c.DisplayName).SequenceEqual(originalNames) ||
                SquadTiles(form).Any(t => raid.Any(t.Label.Contains)))
                throw new Exception("Squad deletion left a stale selection or changed manual client names.");
            UseManualSelection(form);
            Console.WriteLine("PASS: saved 5- and 2-client squads, editing, Offhand, custom positions, restart, launch order, gaps and deletion.");
        }

        private static void SaveThroughSquadDialog(CompanionForm form, string name, string[] members)
        {
            bool saved = false;
            form.BeginInvoke(new Action(() => {
                var editor = Application.OpenForms.OfType<MultiboxSquadDialog>().Single();
                try {
                    One<TextBox>(editor, field => field.AccessibleName == "Squad name").Text = name;
                    for (int i = 0; i < members.Length; i++) {
                        var field = One<ComboBox>(editor, box => box.AccessibleName == "Class " + (i + 1));
                        if (members.Length == 5 && (string)field.SelectedItem != members[i])
                            throw new Exception("Wrong default class for launch number " + (i + 1));
                        field.SelectedItem = members[i];
                    }
                    One<Button>(editor, button => button.Text == "Save squad").PerformClick();
                    saved = editor.DialogResult == DialogResult.OK;
                }
                finally { if (!saved) editor.Close(); }
            }));
            One<Button>(form, button => button.AccessibleName == "Save as new squad").PerformClick();
            if (!saved || One<ComboBox>(form, box => box.AccessibleName == "Squad").Text != name)
                throw new Exception("Save as did not select the new squad: " + name);
        }

        private static List<MonitorSelection.Display> FourDisplays(bool centerFirst)
        {
            var displays = new List<MonitorSelection.Display> {
                PlannerDisplay(centerFirst ? 1 : 2, "Center", 0, 2560), PlannerDisplay(centerFirst ? 2 : 1, "Left", -2560, 2560),
                PlannerDisplay(3, "Right", 2560, 2560), PlannerDisplay(4, "Upper", 320, 1920)
            };
            for (int i = 0; i < displays.Count; i++) {
                var display = displays[i];
                display.Primary = i == 0;
                display.Bounds = new Rectangle(display.Bounds.X, i == 3 ? -1080 : 0, display.Bounds.Width, i == 3 ? 1080 : 1440);
                display.WorkArea = Rectangle.FromLTRB(display.Bounds.Left, display.Bounds.Top, display.Bounds.Right, display.Bounds.Bottom - 48);
            }
            return displays.OrderBy(display => display.Index).ToList();
        }

        private static void CheckFiveClientPlan(CompanionForm form, Control planner)
        {
            const System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
            var map = One<MultiboxMonitorMap>(planner, control => true);
            var clients = new List<WoWClientWindow>();
            foreach (string name in new[] { "Orion", "Lyra", "Vega", "Atlas", "Nova" }) {
                int number = clients.Count + 1;
                clients.Add(new WoWClientWindow(10000 + number, number, new IntPtr(500 + number), name, "Wow"));
            }
            var displays = FourDisplays(true);
            var selection = (WoWClientSelection)typeof(CompanionForm).GetField("clientSelection", flags).GetValue(form);
            selection.Select(clients[0]);
            var refreshPicker = typeof(CompanionForm).GetMethod("RefreshClientPicker", flags);
            typeof(CompanionForm).GetField("knownClients", flags).SetValue(form, clients);
            typeof(CompanionForm).GetField("uiDisplays", flags).SetValue(form, displays);
            Action refresh = () => {
                refreshPicker.Invoke(form, new object[] { clients, selection.Current, clients.Count != 0 });
                LayoutAll(form);
            };
            var items = typeof(MultiboxMonitorMap).GetField("items", flags);
            Func<List<MultiboxMonitorMap.MapItem>> scene = () => (List<MultiboxMonitorMap.MapItem>)items.GetValue(map);
            Func<int, MultiboxMonitorMap.MapItem> tile = n => scene().Single(t => t.Slot != null && t.Slot.Number == n);
            Func<int, ComboBox> client = n => One<ComboBox>(planner, c => c.AccessibleName == "Client for slot " + n);
            Func<int, ComboBox> monitor = n => One<ComboBox>(planner, c => c.AccessibleName == "Monitor for slot " + n);
            Action<string> click = name => One<Button>(planner, b => b.AccessibleName == name).PerformClick();
            var ratio = One<ComboBox>(planner, c => c.AccessibleName == "Window ratio");
            var center = One<ComboBox>(planner, c => c.AccessibleName == "Main monitor");
            form.ClientSize = new Size(1540, 1000);
            refresh();
            click("Slot count 5");
            for (int i = 1; i <= 5; i++) client(i).SelectedIndex = i;
            center.SelectedIndex = 0;
            ratio.SelectedIndex = 1;
            click("CenterSides layout");
            refresh();
            var screens = scene().Where(t => t.Slot == null).ToList();
            if (screens.Count != 4 || screens.Any(screen => !map.ClientRectangle.Contains(screen.Area)) ||
                tile(1).Slot.Bounds != displays[0].Bounds || scene().Any(t => t.Slot != null && t.MonitorIndex == 3) ||
                tile(2).MonitorIndex != 1 || tile(3).MonitorIndex != 1 || tile(4).MonitorIndex != 2 || tile(5).MonitorIndex != 2)
                throw new Exception("Manual selection must keep 1 centered, 2/3 on the left, 4/5 on the right and the upper screen free.");
            foreach (int side in new[] { 1, 2 }) {
                var pair = scene().Where(t => t.Slot != null && t.MonitorIndex == side).Select(t => t.Slot.Bounds).OrderBy(r => r.Top).ToList();
                if (pair.Count != 2 || pair[0].Bottom != pair[1].Top || pair[0].Top != 0 || pair[1].Bottom != 1440 ||
                    pair.Any(r => r.Width != 1280 || (side == 1 ? r.Right != 0 : r.Left != 2560)))
                    throw new Exception("16:9 satellites must stack flush against the center on both sides. Display " + (side + 1));
            }
            var upper = MapCenter(screens.Single(screen => screen.MonitorIndex == 3).Area);
            var source = tile(4).Slot.Bounds;
            var destination = tile(3).Slot.Bounds;
            DragTile(map, MapCenter(tile(4).Area), MapCenter(tile(3).Area));
            refresh();
            if (tile(4).Slot.Bounds != destination || tile(3).Slot.Bounds != source || monitor(4).SelectedIndex != tile(4).MonitorIndex + 1 ||
                monitor(3).SelectedIndex != tile(3).MonitorIndex + 1 || client(4).SelectedIndex != 4 || client(3).SelectedIndex != 3)
                throw new Exception("Dragging client 4 onto client 3 failed to exchange their exact locations while keeping their names.");
            Point start = MapCenter(tile(4).Area);
            MapMouse(map, "OnMouseDown", start);
            MapMouse(map, "OnMouseMove", upper);
            typeof(MultiboxMonitorMap).GetMethod("OnKeyDown", flags).Invoke(map, new object[] { new KeyEventArgs(Keys.Escape) });
            MapMouse(map, "OnMouseUp", upper);
            if (map.Capture || tile(4).Slot.Bounds != destination) throw new Exception("Escape must cancel the pending cross-monitor move.");
            DragTile(map, start, upper);
            refresh();
            var moved = tile(4);
            if (moved.MonitorIndex != 3 || !displays[3].Bounds.Contains(moved.Slot.Bounds) || moved.Slot.Bounds.Size != destination.Size ||
                monitor(4).SelectedIndex != 4 || tile(3).Slot.Bounds != source)
                throw new Exception("Dropping onto the upper screen moved the wrong client, lost its size or shifted another slot.");
            var corner = new Point(moved.Area.Right - 2, moved.Area.Bottom - 2);
            DragTile(map, corner, MapCenter(moved.Area));
            var resized = tile(4).Slot.Bounds;
            if (resized.Location != moved.Slot.Bounds.Location || resized.Width >= destination.Width || resized.Height >= destination.Height ||
                Math.Abs(resized.Width * 9 - resized.Height * 16) > 16)
                throw new Exception("Corner resize lost the anchor or aspect ratio. Before " + moved.Slot.Bounds + ", after " + resized);

            var small = tile(4).Area;
            var upperScreen = screens.Single(screen => screen.MonitorIndex == 3).Area;
            DragTile(map, MapCenter(small), new Point(upperScreen.Left + small.Width / 2 + 6, upper.Y));
            if (tile(4).Slot.Bounds.Left != displays[3].Bounds.Left)
                throw new Exception("A drop near the upper monitor's left edge must snap flush to that edge.");
            var upperPlacement = tile(4).Slot.Bounds;
            monitor(5).SelectedIndex = 2;
            if (tile(4).Slot.Bounds != upperPlacement || tile(5).Slot.Bounds.IntersectsWith(tile(2).Slot.Bounds))
                throw new Exception("Reassigning another client must make room on its destination and preserve the upper window.");

            CheckSavedSquads(form, displays, clients);
            for (int i = 1; i <= 5; i++) client(i).SelectedIndex = i;
            refresh();
            click("CenterSides layout");
            ratio.SelectedIndex = 0;
            if (tile(4).Slot.Bounds.Width != 2560 || tile(4).Slot.Bounds.Height != 720)
                throw new Exception("Fill should use the entire width of each side screen.");
            click("MainStrip layout");
            var strip = Enumerable.Range(2, 4).Select(n => tile(n).Slot.Bounds).OrderBy(r => r.Left).ToList();
            if (tile(1).Slot.Bounds.Width != 2560 || strip.Any(r => r.Bottom != 1440 || r.Top != tile(1).Slot.Bounds.Bottom || r.Width != 640) ||
                !strip.Select(r => r.Left).SequenceEqual(new[] { 0, 640, 1280, 1920 }))
                throw new Exception("The single-monitor preset must fit four adjacent clients directly below the main window.");
            ratio.SelectedIndex = 2;
            if (Enumerable.Range(2, 4).Any(n => Math.Abs(tile(n).Slot.Bounds.Width * 3 - tile(n).Slot.Bounds.Height * 4) > 4))
                throw new Exception("The 4:3 preset distorted a lower window.");
            center.SelectedIndex = 1;
            if (Enumerable.Range(1, 5).Any(n => tile(n).MonitorIndex != 1))
                throw new Exception("The main-and-strip preset did not move onto the selected screen.");
            center.SelectedIndex = 0;
            ratio.SelectedIndex = 1;
            click("CenterSides layout");
            click("Select slot 1");
            // A different running client may have been selected for Offhand in Setup.
            selection.Select(clients[2]);
            refresh();
            var offhand = One<CheckBox>(planner, c => c.AccessibleName == "Use Offhand span");
            if (offhand.Checked) throw new Exception("Selecting a client must not implicitly enable a span.");
            offhand.Checked = true;
            One<ComboBox>(planner, c => c.AccessibleName == "Offhand main display").SelectedIndex = 1;
            One<ComboBox>(planner, c => c.AccessibleName == "Offhand workspace display").SelectedIndex = 2;
            refresh();
            var reserved = scene().Where(t => t.Slot != null && t.Slot.IsOffhand).ToList();
            if (!reserved.Select(t => t.MonitorIndex).OrderBy(n => n).SequenceEqual(new[] { 0, 1 }) ||
                !clients[2].SameWindow(One<ComboBox>(planner, c => c.AccessibleName == "Offhand client").SelectedItem as WoWClientWindow) ||
                client(1).SelectedIndex != 3 || client(3).SelectedIndex != 1 || client(1).Enabled || monitor(1).Enabled ||
                scene().Any(t => t.Slot != null && !t.Slot.IsOffhand && t.MonitorIndex < 2))
                throw new Exception("The Offhand planner must reserve both span displays and identify its main WoW client.");
            // Exercise a narrower map and read both drag endpoints from this scene.
            form.ClientSize = new Size(1060, 800);
            refresh();
            var fourth = tile(4);
            var locked = scene().First(t => t.Slot != null && t.Slot.IsOffhand);
            var free = scene().Single(t => t.Slot == null && t.MonitorIndex == 3);
            DragTile(map, MapCenter(fourth.Area), MapCenter(locked.Area));
            if (tile(4).Slot.Bounds != fourth.Slot.Bounds)
                throw new Exception("The planner accepted a multibox drop onto the reserved Offhand span.");
            DragTile(map, MapCenter(tile(4).Area), MapCenter(free.Area));
            var custom = tile(4).Slot.Bounds;
            if (tile(4).MonitorIndex != 3 || !displays[3].Bounds.Contains(custom))
                throw new Exception("Drop on the upper screen failed after resizing the map. Source " + fourth.Area +
                    ", destination " + free.Area + ", actual " + custom + ", map " + map.ClientSize);
            selection.Select(clients[1]);
            refresh();
            if (client(1).SelectedIndex != 2 || tile(4).MonitorIndex != 3 || tile(4).Slot.Bounds != custom)
                throw new Exception("Changing the Offhand client must preserve manual placements. Client " +
                    client(1).SelectedIndex + ", placement before " + custom + ", after " + tile(4).Slot.Bounds);
            offhand.Checked = false;
            if (scene().Any(t => t.Slot != null && t.Slot.IsOffhand))
                throw new Exception("Turning off a planned span must release the two displays.");
            Console.WriteLine("PASS: 4 monitors, 5 clients, 2 presets, ratio, swap, move, snap, resize and Offhand reservations.");

            // The native hover check transfers focus to a second window. Run it
            // after all capture-dependent gestures.
            form.ClientSize = new Size(1540, 1000);
            for (int i = 1; i <= 5; i++) client(i).SelectedIndex = i;
            center.SelectedIndex = 0;
            click("CenterSides layout");
            click("Select slot 1");
            refresh();
            var names = new[] { "Paladin", "Priest", "Mage", "Warlock", "Hunter" };
            var running = clients.ToArray();
            clients.Clear();
            refresh();
            SaveThroughSquadDialog(form, "Dungeon", names);
            CheckSquadBindings(form, names);
            clients.AddRange(running);
            refresh();
            CheckSquadBindings(form, names, running);
            click("Slot count 3");
            string[] trio = { "Mage", "Hunter", "Mage" };
            SaveThroughSquadDialog(form, "Trio", trio);
            CheckSquadBindings(form, trio, clients.Take(3).ToArray());
            DragTile(map, MapCenter(tile(2).Area), MapCenter(tile(3).Area));
            var swapped = SquadPositions(form);
            click("Save squad layout");
            var squads = One<ComboBox>(form, box => box.AccessibleName == "Squad");
            squads.SelectedItem = "Dungeon";
            CheckCenterAndUpper(form, 0, clients[0], refresh);
            CheckSquadBindings(form, names, clients.ToArray());
            click("Save squad layout");
            squads.SelectedItem = "Trio";
            CheckSquadBindings(form, trio, clients.Take(3).ToArray());
            if (!swapped.SequenceEqual(SquadPositions(form)))
                throw new Exception("The saved Trio lost its client swap.");
            squads.SelectedItem = "Dungeon";
            refresh();
            Console.WriteLine("PASS: saving two teams through the editor, applying a swap and switching via the squad picker.");
            if (string.Equals(Environment.GetEnvironmentVariable("GITHUB_ACTIONS"), "true", StringComparison.OrdinalIgnoreCase))
                CheckPlannerHover(planner);
            typeof(CompanionForm).GetMethod("DeleteSquad", flags).Invoke(form, null);
            squads.SelectedItem = "Trio";
            typeof(CompanionForm).GetMethod("DeleteSquad", flags).Invoke(form, null);
            UseManualSelection(form);
        }

        private static void CheckMultiboxPage()
        {
            const System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
            using (var form = new CompanionForm())
            {
                var type = typeof(CompanionForm);
                type.GetField("startupIntroductionScheduled", flags).SetValue(form, true);
                form.Show();
                var timer = (Timer)type.GetField("monitorTimer", flags).GetValue(form);
                if (timer != null) timer.Stop();
                Application.DoEvents();
                var original = form.Bounds;
                var setupNames = One<Button>(form, button => button.Visible && button.AccessibleName == "Edit character names");
                var tab = One<Button>(form, button => button.AccessibleName == "Multibox tab");
                // Supply the real display order before the first planner refresh. A later
                // change in topology correctly invalidates the previously selected layout.
                type.GetField("uiDisplays", flags).SetValue(form, FourDisplays(false));
                tab.PerformClick();
                form.ClientSize = new Size(1280, 900);
                Application.DoEvents();
                var planner = One<TableLayoutPanel>(form, panel => panel.AccessibleName == "Multibox window layouts");
                CheckAutomaticPlan(form, planner);
                var multiboxNames = One<Button>(planner, button => button.AccessibleName == "Edit character names");
                if (setupNames.Visible || !multiboxNames.Visible)
                    throw new Exception("Both the main client selector and the Multibox planner must expose the name editor.");
                var map = One<MultiboxMonitorMap>(planner, control => true);
                var delay = One<TrackBar>(planner, bar => bar.AccessibleName == "Hover delay");
                var hover = One<CheckBox>(planner, box => box.Text == "Hover to activate windows");
                var apply = One<Button>(planner, button => button.Text == "Apply layout");
                Func<string, Button> buttonByName = name => One<Button>(planner, button => button.AccessibleName == name);
                Func<int, ComboBox> client = n => One<ComboBox>(planner, combo => combo.AccessibleName == "Client for slot " + n);
                Func<int, ComboBox> monitor = n => One<ComboBox>(planner, combo => combo.AccessibleName == "Monitor for slot " + n);
                if (!tab.AccessibleDescription.StartsWith("Selected.") || delay.Minimum != 0 ||
                    delay.Maximum != MultiboxWindows.MaxHoverDelayMs)
                    throw new Exception("Multibox navigation or hover delay range is incorrect.");
                var initialHover = MultiboxWindows.ReadHoverSettings();
                if (hover.Checked != initialHover.Enabled || delay.Visible != initialHover.Enabled ||
                    delay.Value != (int)Math.Min((uint)delay.Maximum, initialHover.DelayMs))
                    throw new Exception("Opening the planner must reflect current Windows hover settings.");
                var roster = new List<WoWClientWindow> {
                    new WoWClientWindow(1040, 1, new IntPtr(10), "Orion", "Wow"),
                    new WoWClientWindow(2080, 2, new IntPtr(20), "Lyra", "Wow"),
                    new WoWClientWindow(3120, 3, new IntPtr(30), "Vega", "Wow")
                };
                var displays = new List<MonitorSelection.Display> {
                    PlannerDisplay(1, "Center", 0, 1920), PlannerDisplay(2, "Left", -1920, 1920),
                    PlannerDisplay(3, "Right", 1920, 1920)
                };
                // A left-docked taskbar reserves space at the monitor's negative X origin.
                displays[1].WorkArea = new Rectangle(-1872, 0, 1872, 1080);
                var selection = (WoWClientSelection)type.GetField("clientSelection", flags).GetValue(form);
                var names = new Dictionary<string, string>();
                var refreshPicker = type.GetMethod("RefreshClientPicker", flags);
                Action refresh = () => {
                    // A discovery poll creates a fresh object for each live window.
                    roster = roster.ConvertAll(w => new WoWClientWindow(w.Pid, w.StartedUtcTicks, w.Handle, w.Title, w.ProcessName));
                    CharacterNames.Apply(roster, names);
                    type.GetField("knownClients", flags).SetValue(form, roster);
                    type.GetField("uiDisplays", flags).SetValue(form, displays);
                    refreshPicker.Invoke(form, new object[] { roster, selection.Current, roster.Count != 0 });
                    LayoutAll(form);
                };
                type.GetField("remoteState", flags).SetValue(form, RemoteDesktop.State.Local);
                selection.Select(null);
                refresh();
                foreach (int n in new[] { 1, 10, 3 }) {
                    buttonByName("Slot count " + n).PerformClick();
                    if (Descendants(planner).OfType<ComboBox>().Count(combo => (combo.AccessibleName ?? "").StartsWith("Client for slot ")) != n)
                        throw new Exception("Choosing " + n + " slots did not create the corresponding client roster.");
                }
                foreach (string layout in new[] { "Rows", "Columns", "Grid" })
                    buttonByName(layout + " layout").PerformClick();
                for (int i = 1; i <= 3; i++) {
                    if (client(i).Items.Count != 4 || monitor(i).Items.Count != 4)
                        throw new Exception("Slot " + i + " does not offer all running clients and monitors.");
                    client(i).SelectedIndex = i;
                    monitor(i).SelectedIndex = i;
                }
                refresh();
                if (selection.Current != null || !apply.Enabled)
                    throw new Exception("Three independent clients must be applicable without selecting an Offhand main client.");
                for (int i = 1; i <= 3; i++)
                    if (client(i).SelectedIndex != i || monitor(i).SelectedIndex != i)
                        throw new Exception("Window polling lost slot " + i + " in the three-monitor plan.");

                CheckMonitorCoverage(form, planner, map, displays, monitor);
                var scene = (List<MultiboxMonitorMap.MapItem>)typeof(MultiboxMonitorMap).GetField("items", flags).GetValue(map);
                for (int i = 1; i <= 3; i++)
                    if (!scene.Any(item => item.Slot != null && item.Slot.Number == i &&
                        item.MonitorIndex == i - 1 && item.Area.Width > 0 && item.Area.Height > 0))
                        throw new Exception("Missing rendered monitor assignment for slot " + i + ".");
                selection.Select(roster[1]);
                var mainPicker = One<ComboBox>(form, box => box.AccessibleName == "WoW client");
                Action<int, string> checkNames = (index, expected) => {
                    var item = roster[index];
                    var slotPicker = client(index + 1);
                    var currentScene = (List<MultiboxMonitorMap.MapItem>)typeof(MultiboxMonitorMap).GetField("items", flags).GetValue(map);
                    var rectangle = currentScene.Single(tile => tile.Slot != null && tile.Slot.Number == index + 1);
                    if (mainPicker.GetItemText(mainPicker.Items[index + 1]) != expected ||
                        slotPicker.GetItemText(slotPicker.SelectedItem) != expected || rectangle.Slot.Label != expected ||
                        !item.SameWindow(slotPicker.SelectedItem as WoWClientWindow))
                        throw new Exception("Main picker, slot " + (index + 1) + " and monitor map must show '" + expected +
                            "' for the same live window. Actual labels: " + mainPicker.GetItemText(mainPicker.Items[index + 1]) +
                            ", " + slotPicker.GetItemText(slotPicker.SelectedItem) + ", " + rectangle.Slot.Label);
                };
                CharacterNames.Assign(roster[1], "Sylva-Ravencrest", names);
                refresh();
                checkNames(1, "Sylva-Ravencrest");
                CharacterNames.Assign(roster[0], "Sylva-Ravencrest", names);
                refresh();
                for (int i = 0; i < 2; i++) {
                    if (!roster[i].DisplayName.StartsWith("Sylva-Ravencrest", StringComparison.Ordinal) ||
                        !roster[i].DisplayName.Contains(roster[i].Pid.ToString()))
                        throw new Exception("Duplicate characters must remain name-first and distinguishable: " + roster[i].DisplayName);
                    checkNames(i, roster[i].DisplayName);
                }
                CharacterNames.Assign(roster[1], "Lyra-Silvermoon", names);
                refresh();
                checkNames(0, "Sylva-Ravencrest");
                checkNames(1, "Lyra-Silvermoon");
                if (!selection.Current.SameWindow(mainPicker.SelectedItem as WoWClientWindow) || monitor(2).SelectedIndex != 2)
                    throw new Exception("Updating the characters' names changed the selected main window or its monitor assignment.");
                var slotTwo = scene.Single(item => item.Slot != null && item.Slot.Number == 2).Area;
                var displayThree = scene.Single(item => item.Slot == null && item.MonitorIndex == 2).Header;
                foreach (var target in new[] { slotTwo, displayThree }) {
                    MapMouse(map, "OnMouseDown", MapCenter(target));
                    MapMouse(map, "OnMouseUp", MapCenter(target));
                }
                refresh();
                if (!selection.Current.SameWindow(roster[1]) || client(2).SelectedIndex != 2 || monitor(2).SelectedIndex != 3 || !apply.Enabled)
                    throw new Exception("Selecting an unspanned Offhand client must preserve independent monitor assignments.");

                roster[1] = new WoWClientWindow(2080, 4, new IntPtr(20), "Relaunched", "Wow");
                refresh();
                if (client(2).SelectedIndex != 0 || client(1).SelectedIndex != 1)
                    throw new Exception("A reused window identity inherited a client binding or cleared unrelated clients.");
                displays = displays.Take(2).ToList();
                refresh();
                if (monitor(3).Items.Count != 3 || monitor(3).SelectedIndex != 0 || monitor(1).SelectedIndex != 1)
                    throw new Exception("Unplugging a monitor must clear its target while preserving connected targets.");

                CheckKeepLayoutPreference(planner);
                CheckFiveClientPlan(form, planner);
                OpenAndCloseNameEditor(form, multiboxNames);
                One<Button>(form, button => button.AccessibleName == "Setup tab").PerformClick();
                Application.DoEvents();
                if (Math.Abs(form.Width - original.Width) > 2)
                    throw new Exception("Leaving the wide planner did not restore the original dashboard width.");
                OpenAndCloseNameEditor(form, setupNames);
                form.SetLayoutNotice(123, CompanionForm.ReloadLayoutInstruction);
                var guidance = One<Label>(form, label => label.AccessibleName == "Span guidance instructions").Parent;
                var fold = One<Button>(guidance, button => button.Text == "Hide");
                fold.PerformClick();
                tab.PerformClick();
                if (guidance.Visible || !planner.Visible)
                    throw new Exception("Multibox must hide the entire span guidance card, including a pending notice.");
                One<Button>(form, button => button.AccessibleName == "Setup tab").PerformClick();
                if (!guidance.Visible || fold.Text != "Show" || !fold.Visible)
                    throw new Exception("Returning from Multibox must preserve the collapsed span guidance card.");
            }
            Console.WriteLine("PASS: native three-client planner, independent selection, layouts, mappings, refresh, unplug and dashboard width");
        }

        [STAThread]
        internal static int Main(string[] options)
        {
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
            Application.ThreadException += (sender, args) => {
                Console.Error.WriteLine(args.Exception);
                Environment.Exit(1);
            };
            try { Run(options); return 0; }
            catch (Exception ex) { Console.Error.WriteLine(ex); return 1; }
        }

        private static void Run(string[] options)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            // Never inherit or write the owner's real dashboard preferences.
            string isolated = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "Offhand-layout-" + Guid.NewGuid().ToString("N") + ".ini");
            foreach (string field in new[] { "configPath", "publicConfigPath" })
                typeof(CompanionForm).GetField(field, System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)
                    .SetValue(null, isolated);
            AppDomain.CurrentDomain.ProcessExit += (sender, args) => { if (System.IO.File.Exists(isolated)) System.IO.File.Delete(isolated); };
            if (options.Length == 1 && options[0] == "--multibox") {
                CheckMultiboxPage();
                CheckRestoreWithEmptySlots();
                CheckCharacterNamesDialog();
                return;
            }
            CheckDashboardTrayMenuDisposal();
            CheckDisposedPolling();
            if (options.Length == 1 && options[0] == "--disposed-polling") return;
            if (options.Length == 1 && options[0] == "--idle-polling") { CheckIdlePolling(); return; }
            CheckSpanNotice();
            if (options.Length == 1 && options[0] == "--span-notice") return;
            CheckIdlePolling();
            CheckHostWorkingArea();
            CheckScale(1f);
            CheckScale(1.25f);
            CheckScale(1.5f);
            CheckScale(1.75f);
            CheckScale(2.0f);
            CheckScale(1.75f, true);
            foreach (float factor in new float[] { 1f, 1.25f, 1.5f, 2f })
            foreach (string mode in new string[] { "standard", "single", "secondary" })
            foreach (bool smallHost in new[] { false, true })
            using (var choice = new CustomRegionModeDialog(new Dictionary<string,string> {
                {"PartialSpanEnabled", mode == "single" ? "True" : "False"},
                {"SecondaryAreaEnabled", mode == "secondary" ? "true" : "False"}
            })) {
                choice.CreateControl(); choice.Scale(new SizeF(factor, factor));
                // Reproduce the hosted Windows runner's window-track limit on
                // larger developer desktops too, including scroll-to-last-row.
                if (smallHost) choice.Size = new Size(Math.Min(1044, choice.Width), Math.Min(788, choice.Height));
                LayoutAll(choice);
                if (choice.AcceptButton != (mode == "standard" ? choice.StandardButton : mode == "secondary" ? choice.SecondaryButton : choice.SingleButton))
                    throw new Exception("Layout chooser does not default to the saved custom mode.");
                if (choice.ActiveControl != choice.AcceptButton)
                    throw new Exception("Layout chooser focuses a different mode than its default Enter action.");
                if (!choice.StandardButton.Enabled || choice.EnableCustom.Checked != (mode != "standard") ||
                    choice.SecondaryButton.Enabled != (mode != "standard"))
                    throw new Exception("Standard must always be available; fresh custom choices must require opt-in.");
                if (BoundsInside(choice.StandardButton, choice).Top >= BoundsInside(choice.SingleButton, choice).Top)
                    throw new Exception("Standard layout must precede custom editor choices.");
                foreach (Control c in Descendants(choice).Where(c => c is Button || c is Label)) {
                    Rectangle bounds = BoundsInside(c, choice);
                    bool reachableByScroll = false;
                    for (Control ancestor = c.Parent; ancestor != choice; ancestor = ancestor.Parent)
                    {
                        var scroll = ancestor as ScrollableControl;
                        if (scroll != null && scroll.AutoScroll && scroll.VerticalScroll.Visible)
                        {
                            scroll.ScrollControlIntoView(c);
                            LayoutAll(scroll);
                            reachableByScroll = scroll.ClientRectangle.Contains(BoundsInside(c, scroll));
                            scroll.AutoScrollPosition = Point.Empty;
                            LayoutAll(scroll);
                        }
                    }
                    if (bounds.Left < 0 || bounds.Top < 0 || bounds.Right > choice.ClientSize.Width ||
                        (bounds.Bottom > choice.ClientSize.Height && !reachableByScroll))
                        throw new Exception("Layout chooser clipped at " + factor + "x: " + c.Text
                            + ", bounds=" + bounds + ", client=" + choice.ClientSize
                            + ", scroll=" + reachableByScroll + ", parent=" + c.Parent.Bounds);
                }
                string preview = Environment.GetEnvironmentVariable("OFFHAND_LAYOUT_PREVIEW");
                if (factor == 1f && mode == "secondary" && !string.IsNullOrEmpty(preview))
                    using (var bitmap = new Bitmap(choice.ClientSize.Width, choice.ClientSize.Height)) {
                        using (var graphics = Graphics.FromImage(bitmap)) graphics.Clear(choice.BackColor);
                        RenderChildren(choice, bitmap, Point.Empty);
                        bitmap.Save(preview + ".mode.png", System.Drawing.Imaging.ImageFormat.Png);
                    }
                // Exercise both explicit choices, including a change from the saved mode.
                bool secondary = mode != "secondary";
                choice.EnableCustom.Checked = true;
                typeof(Button).GetMethod("OnClick", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
                    .Invoke(secondary ? choice.SecondaryButton : choice.SingleButton, new object[] { EventArgs.Empty });
                if (choice.DialogResult != DialogResult.OK || choice.Secondary != secondary)
                    throw new Exception("Layout chooser returned the wrong editor selection.");
            }
            foreach (float factor in new float[] { 1f, 1.25f, 1.5f, 2f })
            using (var dialog = new PartialSpanDialog(new List<MonitorSelection.Display> {
                new MonitorSelection.Display {Index=0, DeviceName="fixture", StableId="fixture", Bounds=new Rectangle(0,0,5120,1440)}
            }, new Dictionary<string,string>()))
            {
                dialog.CreateControl(); dialog.Scale(new SizeF(factor, factor)); LayoutAll(dialog);
                var scroll = dialog.Controls.OfType<Panel>().Single(p => p.AutoScroll);
                foreach (Control c in new Control[] {dialog.DisplaySelector, dialog.OccupiedWidth, dialog.WorkspaceWidth,
                    Descendants(dialog).OfType<Button>().Single(b => b.Text == "Select area on monitor...")}) {
                    Rectangle b = BoundsInside(c, scroll);
                    if (b.Left < 0 || b.Right > scroll.ClientSize.Width)
                        throw new Exception("Custom region control clipped at " + factor + "x: " + b);
                }
                if (dialog.Settings != null) throw new Exception("Opening editor must not commit settings.");
                string preview = Environment.GetEnvironmentVariable("OFFHAND_LAYOUT_PREVIEW");
                if (factor == 1f && !string.IsNullOrEmpty(preview))
                    using (var bitmap = new Bitmap(dialog.ClientSize.Width, dialog.ClientSize.Height)) {
                        using (var graphics = Graphics.FromImage(bitmap)) graphics.Clear(dialog.BackColor);
                        RenderChildren(dialog, bitmap, Point.Empty);
                        bitmap.Save(preview + ".custom.png", System.Drawing.Imaging.ImageFormat.Png);
                    }
            }
            foreach (Keys finish in new Keys[] { Keys.Enter, Keys.Escape })
            using (var overlay = new PartialRegionOverlay(new Rectangle(-2560,0,2560,1440),
                new PartialRegionSelection(2560,1920,640,false,false))) {
                var keyHandler = typeof(PartialRegionOverlay).GetMethod("ProcessCmdKey",
                    System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
                var message = new Message();
                keyHandler.Invoke(overlay, new object[] {message, Keys.Right});
                if (!overlay.Selection.OccupiedRight) throw new Exception("Overlay Right key did not select right monitor edge.");
                keyHandler.Invoke(overlay, new object[] {message, Keys.Left});
                if (overlay.Selection.OccupiedRight) throw new Exception("Overlay Left key did not select left monitor edge.");
                keyHandler.Invoke(overlay, new object[] {message, finish});
                if (overlay.DialogResult != (finish == Keys.Enter ? DialogResult.OK : DialogResult.Cancel))
                    throw new Exception("Overlay keyboard completion depends on focused button.");
            }
            foreach(float factor in new float[] {1f,1.25f,1.5f,2f})
            using(var dialog=new SecondaryAreaDialog(new List<MonitorSelection.Display> {
                new MonitorSelection.Display {Index=0,StableId="game",DeviceName="game",Bounds=new Rectangle(0,0,2560,1440)},
                new MonitorSelection.Display {Index=1,StableId="work",DeviceName="work",Bounds=new Rectangle(-1440,-1114,1440,2560)}
            },new Dictionary<string,string>())) {
                dialog.CreateControl();dialog.Scale(new SizeF(factor,factor));LayoutAll(dialog);
                var scroll=dialog.Controls.OfType<Panel>().Single(p=>p.AutoScroll);
                foreach(Control c in Descendants(dialog).Where(c=>c is NumericUpDown || c is ComboBox || c is CheckBox || (c is Button && c.Text.StartsWith("Select workspace")))) {
                    Rectangle b=BoundsInside(c,scroll);
                    if(b.Left<0||b.Right>scroll.ClientSize.Width)throw new Exception("Secondary area editor clipped at "+factor+"x: "+c.Text);
                }
                if(dialog.Settings!=null)throw new Exception("Opening secondary editor committed settings.");
                string preview=Environment.GetEnvironmentVariable("OFFHAND_LAYOUT_PREVIEW");
                if(factor==1f&&!string.IsNullOrEmpty(preview))using(var bitmap=new Bitmap(dialog.ClientSize.Width,dialog.ClientSize.Height)) {
                    using(var graphics=Graphics.FromImage(bitmap))graphics.Clear(dialog.BackColor);
                    RenderChildren(dialog,bitmap,Point.Empty);bitmap.Save(preview+".secondary.png",System.Drawing.Imaging.ImageFormat.Png);
                }
            }
            foreach(Keys finish in new Keys[] {Keys.Enter,Keys.Escape})
            using(var overlay=new WorkspaceAreaOverlay(new Rectangle(-1440,-1114,1440,2560),
                new WorkspaceAreaSelection(new Size(1440,2560),new Rectangle(100,200,640,1440)))) {
                var handler=typeof(WorkspaceAreaOverlay).GetMethod("ProcessCmdKey",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic);
                handler.Invoke(overlay,new object[] {new Message(),Keys.Right});handler.Invoke(overlay,new object[] {new Message(),Keys.Down});
                if(overlay.Selection.Area.Location!=new Point(110,210))throw new Exception("Secondary overlay arrow movement failed.");
                handler.Invoke(overlay,new object[] {new Message(),finish});
                if(overlay.DialogResult!=(finish==Keys.Enter?DialogResult.OK:DialogResult.Cancel))throw new Exception("Secondary overlay keyboard completion failed.");
            }
            Console.WriteLine("PASS: dashboard alignment, status and working-area fit at 100%, 125%, 150%, 175%, and 200% scaling");
        }
    }
}
