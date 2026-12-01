# Offhand Multibox Companion

This portable Windows Companion is built from the Iceskull7 fork of Offhand.
Download the ZIP and its checksum from the same [fork release](https://github.com/Iceskull7/Offhand-DualMonitor/releases).
Run `Get-FileHash -Algorithm SHA256 <zip-file>` in PowerShell and compare the result with `checksums-sha256.txt`.

1. Exit any running Offhand Companion from its tray menu. Extract the ZIP and start `Offhand.exe`.
2. Start the WoW clients in windowed mode. Open **Multibox** and select the client to use for Offhand spanning. Use the usual Offhand setup to configure its span.
3. Assign the other clients to monitors, select a layout and choose **Apply layout**. Enable **Remove Title Bars** before applying to hide their title bars. Use **Restore windows** to return those windows to their previous bounds and framing.
4. **Hover to activate windows** is a Windows desktop setting. Changing it also affects windows outside WoW.

Use the fork releases page for Multibox updates. The Companion’s built-in update check follows the upstream Companion channel.

The in-game addon is available from the [upstream Offhand project](https://github.com/N4UX-GIT/Offhand-DualMonitor/releases).
