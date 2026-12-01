# Offhand Multibox Companion

This portable Windows Companion is built from the Iceskull7 fork of Offhand.
Download the ZIP and its checksum from the same [fork release](https://github.com/Iceskull7/Offhand-DualMonitor/releases).
Run `Get-FileHash -Algorithm SHA256 <zip-file>` in PowerShell and compare the result with `checksums-sha256.txt`.

1. Exit any running Offhand Companion from its tray menu. Extract the ZIP and start `Offhand.exe`.
2. Start your WoW clients in windowed mode. In **Multibox**, choose the number of slots. For three clients on three screens, choose **3**, then assign a different WoW window and monitor to each numbered slot. The map shows where each window will go.
3. To put several clients on one monitor, assign their slots to that monitor and pick a layout. Select **Remove Title Bars** if you want borderless windows, then choose **Apply layout**. **Restore windows** returns the windows to their previous positions and framing.
4. **Hover to activate windows** lets you focus a window by leaving the pointer over it. The slider sets the delay in milliseconds. The planner default is **30 ms**. This Windows setting applies to all applications.

Use **Setup** for Offhand spanning and **Advanced** for the original workspace options. To include a currently spanned client in a Multibox layout, first use **Restore Window** in Setup.

Use the fork releases page for Multibox updates. The Companion’s built-in update check follows the upstream Companion channel.

The in-game addon is available from the [upstream Offhand project](https://github.com/N4UX-GIT/Offhand-DualMonitor/releases).
