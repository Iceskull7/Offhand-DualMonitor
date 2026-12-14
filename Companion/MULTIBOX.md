# Offhand Multibox Companion

The Windows Companion now puts Offhand and the Multibox planner on one page. This release incorporates the upstream Beta 50 changes and uses the Companion Beta 7 addon interface.

Download the portable ZIP and `checksums-sha256.txt` from the same release. Compare the output of `Get-FileHash -Algorithm SHA256 <zip-file>` in PowerShell with the checksum. Exit the old Companion from the tray, extract the ZIP and open `Offhand.exe`. [Fork releases](https://github.com/Iceskull7/Offhand-DualMonitor/releases/latest)

## Arrange your clients

1. Start WoW in windowed mode. Open **Multibox**, choose the total number of clients and assign each running window under **Clients & monitors**.
2. Select your **Main monitor**. With five clients, **Center + sides** puts slot 1 in the middle and stacks two windows on each side, aligned toward the center. A display above the main screen stays free. **Main + strip** puts one large window above four smaller ones on the chosen screen. **Grid**, **Rows** and **Columns** divide each monitor according to your assignments.
3. Choose **16:9** or **4:3** to keep a fixed window shape. **Fill available space** uses the entire tile. For a 2560 × 1440 side monitor, a pair of 16:9 windows measures 1280 × 720 each. With Fill, each gets 2560 × 720. Select **Remove Title Bars** to give the game the exact area shown. WoW's UI scale and addon settings also affect which elements fit.
4. Drag a numbered window onto free space to move it, or drag a corner to resize it. Edges snap to nearby windows and display boundaries. Drop window 4 in the center of window 3 to exchange their positions. Press **Esc** during a drag to cancel. Choose a preset again to reset manual positions.
5. Review the map and select **Apply layout** to move the assigned windows. **Restore windows** returns them to their original placement and framing.

When titles match, open **Character names**, choose **Pick in WoW**, then activate the game window you want to name. Choose a character and realm from its local folders or type a name. A manual name follows that running window across Companion restarts. Update it when switching characters in a window whose title stays the same.

## Combine Offhand and Multibox

Enable **Use Offhand span** to reserve slot 1. Choose the client, the **Mainhand** game display and the **Offhand** workspace display. Select **Span Offhand** and follow the reload prompt in WoW. The map reserves those screens. Use **Apply layout** for the other clients. Choose **Restore Offhand** to release an active span before changing its displays.

For one client across the left and center monitors and a second client on the right, choose **2** clients. Set Mainhand to the center screen and Offhand to the left screen. Give slot 2 the right screen and choose **Fill available space**, **Use full monitor (cover taskbar)** and **Remove Title Bars**.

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
