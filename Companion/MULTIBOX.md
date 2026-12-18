# Offhand Multibox Companion

**Version 1.2.4** integrates the Windows Companion changes from [Offhand 2.1.9 Beta 9](https://github.com/N4UX-GIT/Offhand-DualMonitor/releases/tag/v2.1.9-beta.9). **Automatic · launch order** keeps client 2 in the center. The planner starts with five slots, **Center + sides** and **Fill available space**.

## What changed

- When you span a client, confirm you are in game and ready. The Companion checks that WoW keeps the new size. Wait for the confirmation before following any reload prompt. Setup's optional auto-span waits until you complete a span with **Don't ask again** selected.
- The Companion warns when Windows is low on memory. Critical memory pressure pauses automatic spanning. Monitoring can reselect a single WoW Forever client after a restart. Multibox continues to match clients by launch order.
- Setup, Advanced and the guided tour follow the Windows language. The globe next to Help lets you choose a language. Exit and reopen the Companion to apply it. The Multibox controls remain in English.

This ZIP contains the portable fork Companion. The [Offhand Beta 53 addon](https://github.com/N4UX-GIT/Offhand-DualMonitor/releases/download/v2.1.5-beta.53/Offhand-v2.1.5-beta.53.zip) is a separate download for the new HUD and workspace features. Keep using the fork's Offhand.exe for Multibox.

## Default layout

| Left display | Main display | Right display |
| --- | --- | --- |
| 1 above 3 | 2, full size | 4 above 5 |

Download the portable ZIP and `checksums-sha256.txt` from the same release. Compare the output of `Get-FileHash -Algorithm SHA256 <zip-file>` in PowerShell with the checksum. Exit the old Companion from the tray, extract the ZIP and open `Offhand.exe`. [Fork releases](https://github.com/Iceskull7/Offhand-DualMonitor/releases/latest)

## Start clients one at a time

1. Open **Multibox** and select **Automatic · launch order**. If you last used a saved squad or **Manual selection**, the Companion remembers that choice.
2. Start the upper-left client first and your main client second. Already running clients count, oldest first. Start client 3 for the lower left, then 4 and 5 for the right. You can choose a smaller team with the numbered buttons. With one slot, client 1 takes the main display and Offhand. The default plan grows beyond five clients until you pick a fixed count, up to ten.
3. For three monitors in a row and one above, check that **Main monitor** is the middle screen. To use the upper screen for Offhand, enable **Use Offhand span**. Check **Mainhand** and **Offhand**, then choose **Span Offhand** for client 2. The four side windows stay in place.
4. Choose **Apply layout** when ready. This places the assigned windows outside the span. Assignment alone leaves the windows in place. If you launch more clients, apply again.
5. To continue playing with the Companion completely closed, enable **Keep layout after Exit Companion** and use **Exit Companion**. Existing windows keep their positions. To place newly launched windows, reopen the Companion.

The Companion uses the Windows process start time. It does not infer a running window's Battle.net account or class from shared account folders. Matching clients sends no keys or clicks to WoW.

## Save a squad

1. Open **Multibox**, choose the client count and arrange the windows on the map. You can do this before starting WoW.
2. Click **Save as…** and name the squad. Choose a class for each launch number. The first five defaults are **Paladin**, **Priest**, **Mage**, **Warlock** and **Hunter**. All 13 classes are available and you can repeat a class.
3. Select the squad and start WoW in that order. The oldest running WoW client gets slot 1, the next gets slot 2, and so on. The labels come from your choices. The Companion does not read your class from the game. Close unrelated WoW clients first if they would take a slot.
4. Check the colored tiles, then choose **Apply layout**. Dragging a tile moves the client with its launch number. **Save** updates this layout. **Edit…** changes the squad name and classes.

To make a duo from your five-client squad, select **2**, choose a layout, then use **Save as…** and choose the two classes in their own launch order. This leaves your five-client squad unchanged. If you tried the earlier preview with character names, open **Edit…** once per saved squad to choose classes for the existing layout.

The planner remembers your last selection. While a squad stays active, closing one client leaves its slot open and preserves the others. A newly started replacement fills the first gap. Switching squads or reopening the Companion matches the currently running clients from the beginning. Additional clients remain unassigned. **Manual selection** returns to the individual window pickers.

A squad saved from **Automatic** remembers its Offhand client. Existing squads and squads created from **Manual selection** keep slot 1. Check the slot shown under **Use Offhand span** before choosing **Span Offhand**. Restore an active span before switching squads. The squad saves a standard two-monitor pair. Advanced and split-screen workspaces stay in Setup. Hover and exit preferences remain shared across squads.

## Arrange clients manually

1. Start WoW in windowed mode. In **Multibox**, choose **Manual selection** under **Squad**, then choose the total number of clients and assign each running window under **Clients & monitors**.
2. Select your **Main monitor**. With five clients, **Center + sides** puts slot 1 in the middle and stacks two windows on each side, aligned toward the center. A display above the main screen stays free. **Main + strip** puts one large window above four smaller ones on the chosen screen. **Grid**, **Rows** and **Columns** divide each monitor according to your assignments.
3. Choose **16:9** or **4:3** to keep a fixed window shape. **Fill available space** uses the entire tile. For a 2560 × 1440 side monitor, a pair of 16:9 windows measures 1280 × 720 each. With Fill, each gets 2560 × 720. Select **Remove Title Bars** to give the game the exact area shown. WoW's UI scale and addon settings also affect which elements fit.
4. Drag a numbered window onto free space to move it, or drag a corner to resize it. Edges snap to nearby windows and display boundaries. Drop window 4 in the center of window 3 to exchange their positions. Press **Esc** during a drag to cancel. Choose a preset again to reset manual positions.
5. Review the map and select **Apply layout** to move the assigned windows. **Restore windows** returns them to their original placement and framing.

When titles match, open **Character names**, choose **Pick in WoW**, then activate the game window you want to name. Choose a character and realm from its local folders or type a name. A manual name follows that running window across Companion restarts. Update it when switching characters in a window whose title stays the same.

## Combine Offhand and Multibox

Enable **Use Offhand span** to reserve the displayed slot. Check the client, the **Mainhand** game display and the **Offhand** workspace display. The separate **Setup** tab keeps its own launch settings. Select **Span Offhand** and follow the reload prompt in WoW. The map reserves those screens. Use **Apply layout** for the other clients. Choose **Restore Offhand** to release an active span before changing its displays.

To span your first client across the left and center monitors and place the second client on the right, choose **Manual selection** and **2** clients. Set Mainhand to the center screen and Offhand to the left screen. Give slot 2 the right screen and choose **Fill available space**, **Use full monitor (cover taskbar)** and **Remove Title Bars**.

## Taskbars on side monitors

1. Under **Multibox → Window settings**, select **Use full monitor (cover taskbar)** and **Remove Title Bars**, then choose **Apply layout**. With two stacked clients per side, the lower windows request fullscreen presentation from Windows when they extend into the taskbar area. The upper windows keep their size and position.
2. Windows controls taskbar visibility as focus changes. If you also want the bars hidden over exposed desktop space or while another client is active, enable **Auto-hide all Windows taskbars**. Move the pointer to the screen edge to reveal a bar.
3. Auto-hide is a **Windows setting for all apps and monitors**. Only this checkbox changes it in the Companion. It takes effect immediately and stays set after **Exit Companion**, independently of **Keep layout after Exit Companion**. Clear the same checkbox to turn it off, or change it in Windows under **Settings → Personalization → Taskbar**.

## Mouse focus and exit

**Hover to activate windows** starts with a **30 ms** delay. The slider changes it. **Bring window to front when activated** also raises the focused window when clients overlap. These settings apply across Windows.

When switching from WoWBoxer, close it first, then enable hover in the Companion and match WoWBoxer's **Bring window to front when activated** setting. Depending on its exit preferences, WoWBoxer can turn off Windows hover activation or restore earlier values when it closes.

Windows keeps hover activation, its delay and the bring-to-front setting after **Exit Companion**. Whenever you want your previous Windows preferences back, including after reopening the Companion, choose **Restore original hover settings**. The title-bar **X** sends the Companion to the notification area. To stop the process, choose **Exit Companion** in the dashboard or **Exit** from the tray icon.

To play with the Companion completely closed, enable **Keep layout after Exit Companion** in **Multibox**, apply the layout, then choose **Exit Companion**. The assigned windows keep their positions and frames, including a full-monitor client covering the taskbar. Later, with the same WoW clients still open, start the Companion and choose **Multibox → Restore windows**. You can restore the windows without assigning the slots again. If WoW has already closed, a newly launched client has its own window. You can still use **Restore original hover settings** to restore the saved Windows preferences.

If clicks miss visible WoW buttons with **Remove Title Bars** on, apply the layout again after updating the Companion. The borderless layout now uses WoWBoxer's popup window style and briefly widens the window by one pixel, then returns it to its assigned size so WoW can refresh its mouse bounds.

To check a client that still misses clicks, select **Check hover focus**. Move the pointer over the affected WoW button and leave it there for five seconds without clicking. The result in the Multibox tab and the Companion log shows which WoW window was under the pointer, which had foreground focus and the Windows hover settings at the time. If both entries show the expected client, compare the same in-game button with **Remove Title Bars** off and the layout applied again.

You can also configure a single span in **Setup**. **Advanced** offers custom workspaces and named display plans.

Choose **Check for Updates** to look for a newer stable Companion from this fork. If one is available, you can open its release page to download it.

The in-game addon is available from the [upstream Offhand project](https://github.com/N4UX-GIT/Offhand-DualMonitor/releases).
