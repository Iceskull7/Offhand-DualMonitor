# Offhand Multibox Companion

This portable Windows Companion is built from the Iceskull7 fork of Offhand.
Download the ZIP and its checksum from the same [fork release](https://github.com/Iceskull7/Offhand-DualMonitor/releases).
Run `Get-FileHash -Algorithm SHA256 <zip-file>` in PowerShell and compare the result with `checksums-sha256.txt`.

1. Exit any running Offhand Companion from its tray menu. Extract the ZIP and start `Offhand.exe`.
2. Start your WoW clients in windowed mode. In **Multibox**, choose the number of slots. For three clients on three screens, choose **3**, then assign a different WoW window and monitor to each numbered slot. The map shows where each window will go.
3. To put several clients on one monitor, assign their slots to that monitor and pick a layout. Select **Remove Title Bars** if you want borderless windows, then choose **Apply layout**. **Restore windows** returns the windows to their previous positions and framing.
4. Turn on **Hover to activate windows** to start with a **30 ms** delay, as in WoWBoxer. Move the slider to change the delay. **Bring window to front when activated** also raises the focused window, which matters when clients overlap. These settings apply across Windows.

When switching from WoWBoxer, close it first, then enable hover in the Companion and match WoWBoxer's **Bring window to front when activated** setting. Depending on its exit preferences, WoWBoxer can turn off Windows hover activation or restore earlier values when it closes.

If clicks miss visible WoW buttons with **Remove Title Bars** on, apply the layout again after updating the Companion. The borderless layout now uses WoWBoxer's popup window style and briefly widens the window by one pixel, then returns it to its assigned size so WoW can refresh its mouse bounds.

To check a client that still misses clicks, select **Check hover focus**. Move the pointer over the affected WoW button and leave it there for five seconds without clicking. The result in the Multibox tab and the Companion log shows which WoW window was under the pointer, which had foreground focus and the Windows hover settings at the time. If both entries show the expected client, compare the same in-game button with **Remove Title Bars** off and the layout applied again.

Use **Setup** for Offhand spanning and **Advanced** for the original workspace options. To include a currently spanned client in a Multibox layout, first use **Restore Window** in Setup.

Use the fork releases page for Multibox updates. The Companion’s built-in update check follows the upstream Companion channel.

The in-game addon is available from the [upstream Offhand project](https://github.com/N4UX-GIT/Offhand-DualMonitor/releases).
