# Offhand Multibox Companion

The Iceskull7 fork of the Windows Companion has its own version numbers starting at **1.0.0**. If you used a `multibox-*` release, the new build reads your existing Companion settings. The dashboard header shows the Companion version alongside the detected addon version.

Download the portable ZIP and `checksums-sha256.txt` from the same release. In PowerShell, run `Get-FileHash -Algorithm SHA256 <zip-file>` and compare the result with the checksum. [Fork releases](https://github.com/Iceskull7/Offhand-DualMonitor/releases/latest)

1. Exit any running Offhand Companion from its tray menu. Extract the ZIP and start `Offhand.exe`.
2. Start your WoW clients in windowed mode. **Setup** and **Multibox** show names from window titles such as `WoW - Amnesia-Heals`. If the clients have identical titles, open **Character names**, choose **Pick in WoW**, then activate the game window you want to name. Select a character and realm from the list or type a name, then save. The list comes from that installation's local character folders.
3. In **Multibox**, choose the number of slots. For three clients on three screens, choose **3**, then assign a character and monitor to each numbered slot. The map shows the same names as the client picker.
4. To put several clients on one monitor, assign their slots to that monitor and pick a layout. Select **Remove Title Bars** if you want borderless windows, then choose **Apply layout**. **Restore windows** returns the windows to their previous positions and framing.
5. Turn on **Hover to activate windows** to start with a **30 ms** delay, as in WoWBoxer. Move the slider to change the delay. **Bring window to front when activated** also raises the focused window, which matters when clients overlap. These settings apply across Windows.

A manually assigned name belongs to that running WoW window. You can restart the Companion while the game stays open. If you switch characters in a window whose title stays the same, update its name in **Character names**. A newly launched WoW client needs its own assignment.

For an Offhand client spanning two screens and another client on a third screen, assign only the separate client to a Multibox slot on that third screen. Select **Use full monitor (cover taskbar)** and **Remove Title Bars**, then **Apply layout**. A single borderless window uses the third screen's entire pixel area, including the strip Windows normally reserves for the taskbar. Clear **Use full monitor (cover taskbar)** and reapply to leave that strip free. WoW's UI scale and addon scale still determine the size of the quest tracker.

When switching from WoWBoxer, close it first, then enable hover in the Companion and match WoWBoxer's **Bring window to front when activated** setting. Depending on its exit preferences, WoWBoxer can turn off Windows hover activation or restore earlier values when it closes.

Windows keeps hover activation, its delay and the bring-to-front setting after **Exit Companion**. Whenever you want your previous Windows preferences back, including after reopening the Companion, choose **Restore original hover settings**. The title-bar **X** sends the Companion to the notification area. To stop the process, choose **Exit Companion** in the dashboard or **Exit** from the tray icon.

To play with the Companion completely closed, enable **Keep layout after Exit Companion** in **Multibox**, apply the layout, then choose **Exit Companion**. The assigned windows keep their positions and frames, including a full-monitor client covering the taskbar. Later, with the same WoW clients still open, start the Companion and choose **Multibox → Restore windows**. You can restore the windows without assigning the slots again. If WoW has already closed, a newly launched client has its own window. You can still use **Restore original hover settings** to restore the saved Windows preferences.

If clicks miss visible WoW buttons with **Remove Title Bars** on, apply the layout again after updating the Companion. The borderless layout now uses WoWBoxer's popup window style and briefly widens the window by one pixel, then returns it to its assigned size so WoW can refresh its mouse bounds.

To check a client that still misses clicks, select **Check hover focus**. Move the pointer over the affected WoW button and leave it there for five seconds without clicking. The result in the Multibox tab and the Companion log shows which WoW window was under the pointer, which had foreground focus and the Windows hover settings at the time. If both entries show the expected client, compare the same in-game button with **Remove Title Bars** off and the layout applied again.

Use **Setup** for Offhand spanning and **Advanced** for the original workspace options. To include a currently spanned client in a Multibox layout, first use **Restore Window** in Setup.

Choose **Check for Updates** to look for a newer stable Companion from this fork. If one is available, you can open its release page to download it.

The in-game addon is available from the [upstream Offhand project](https://github.com/N4UX-GIT/Offhand-DualMonitor/releases).
