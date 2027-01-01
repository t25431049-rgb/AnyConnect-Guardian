# AnyConnect Guardian

**Windows x64 · Cisco Secure Client 5.1 · English / 简体中文**

AnyConnect Guardian helps Windows users prevent idle sleep during Cisco AnyConnect sessions, investigate disconnects and recover selected registry settings. It can save an encrypted backup after the first successful connection with each new client version.

Independent project. No affiliation with or endorsement by Cisco. The Cisco client is installed separately.

[Download v2.1.0 for Windows](https://github.com/t25431049-rgb/AnyConnect-Guardian/raw/refs/heads/main/dist/AnyConnect-Guardian-v2.1.0-win-x64.zip) · [SHA-256](dist/SHA256SUMS.txt) · [中文说明](README.zh-CN.md)

![English dashboard using sample data](docs/en.png)

## Upgrading to v2.1.0

The new executable is **AnyConnectGuardian.exe**. Exit the previous version before launching it. Existing backups, language settings and event tasks remain compatible. Keep the original task's script directory in place. The internal storage and task names are unchanged to preserve compatibility.

## First run

1. Extract the entire ZIP to a permanent folder. Open **AnyConnectGuardian.exe** as a standard user. The app is unsigned. If security software blocks it, stop and review the detection. Do not disable protection.
2. Use **简体中文** or **English** in the header to switch languages. The app remembers the choice for your Windows account.
3. Connect in Cisco. When you can reach your usual resources, press **Save backup**. A backup is local and encrypted for the current account.
4. Minimize to keep the power request and disconnect notifications active in the system tray. Double-click the icon to reopen. Closing the window or choosing Exit releases the request.

Windows can still lock or turn off the display. The toolkit prevents idle sleep only while the adapter has an address and AC power is available. Battery use is opt-in for the current session. No artificial traffic, automated sign-in or simulated input. It cannot override a gateway timeout or keep a sleeping computer connected.

## What to check

| Issue | Start here |
| --- | --- |
| Service provider or network sign-in warning | Look at **Events**, including the time of the next successful connection. **Test connection** optionally opens Microsoft's HTTP connectivity page. Verify the domain and HTTPS certificate before entering credentials on a portal. |
| Frequent disconnects | Review the local adapter log. Three consecutive offline polls trigger a notification, including after a manual disconnect. An adapter address alone cannot establish reachability. |
| Changed settings | Review **Registry**. A difference is a reason to investigate, not proof of damage. |
| Cannot start the client | Check service status, installation files and the selected backup. Missing drivers, missing services or damaged permissions require separate repair. |

## Optional backup after updates

**Auto backup** shows the Windows task and opens its log, script folder or Task Scheduler. If the task already exists, keep its original folder. Otherwise, review both scripts in `backup`, then run `./backup/RegisterEvent.ps1` once from Windows PowerShell as the intended user. Use your normal execution policy. Registration may be restricted by your administrator.

The visible, limited task **CampusVPNRescue - Back up after Cisco VPN connection** listens for event 2039 while the user is logged on. It checks the session's reported Agent version, adapter address, services and settings, then rechecks after six seconds. A new Agent/UI version pair gets one normal snapshot. Older files remain. This also works with the main window closed. A console may appear briefly. To stop automatic backups, disable or remove that task in Task Scheduler before moving the scripts.

## Recovery boundaries

- Designed for the default x64 Windows installation with Cisco in `C:\Program Files (x86)\Cisco\Cisco Secure Client`. Different paths, versions, drivers or event formats may require changes.
- Compares 23 entries. Five product values (`VPNClientInstalled`, `Full Install`, `InstallPathWithSlash`, `UI\ExePath`, `UI\Setup\Version`) and the existing VPN Agent start mode are eligible for restore. The remaining 17 are read-only.
- Disconnect first. Preview individual changes and confirm again after elevating with the same Windows account. Restore checks the machine, user, version and hashes of four files. The tool saves a pre-change snapshot, verifies writes and attempts rollback after errors. Unexpected paths and unsafe previous values cannot be reintroduced through Undo. No automatic service restart.
- ACR2 snapshots use Windows DPAPI. They are not a system image or a migration tool. Keep your backups private. Local state is in `%LOCALAPPDATA%\CampusVPNRescue`. Review exported reports before sharing. No telemetry.

## Build and test

Windows x64, .NET Framework 4.8 and Windows PowerShell 5.1. No package downloads.

```powershell
.\Build.ps1
.\Build.ps1 -Test -RegistryTest
```

The build writes `build\AnyConnectGuardian.exe` and its `backup` folder. UI tests generate synthetic screenshots. Backup integration tests require a matching, connected client and use a temporary vault. Registry tests use a randomized HKCU test subtree and simulate service changes. They do not write to the Cisco installation. Live registry recovery and a real client upgrade are outside the test suite.
