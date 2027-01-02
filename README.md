# AnyConnect Guardian

**English** | [简体中文](README.zh-CN.md)

**v3.1.0 · Windows x64 · Cisco Secure Client 5.1 · Bilingual interface**

[Startup and tray](#startup-and-tray) · [GitHub releases and downloads](https://github.com/t25431049-rgb/AnyConnect-Guardian/releases)

**Keep AnyConnect Guardian handy and back up while your VPN works.** Connect with AnyConnect, check that you can reach your usual campus or work resources, then select **Save backup**. If your VPN suddenly stops working, run **Deep repair**. If you find settings you can restore, disconnect the VPN, select **One-click restore** and review the changes from your latest compatible backup before confirming.

To avoid missing a backup after a Cisco client upgrade, enable [automatic backups](#optional-backup-after-updates). The first successful connection that passes the checks on each new version creates a new encrypted backup. Older backups stay available, and Guardian can be closed.

**First time using Guardian and your VPN is already down?** Even without a backup, you can run diagnostics and try **Smart repair**. It can restore up to five missing registry values verified against local installation records. Existing values stay unchanged.

**Reinstalled AnyConnect and still thinking about resetting Windows?** Try Guardian first. If a few local settings are missing or damaged, repairing them may be your best option for keeping the rest of your system intact.

Guardian also helps prevent idle sleep during VPN sessions and records connection status to help diagnose disconnects.

Independent project. No affiliation with or endorsement by Cisco. The Cisco client is installed separately.

![English dashboard using sample data](docs/en.png)

## Choosing a repair

| Situation | Select | What happens |
| --- | --- | --- |
| You saved a backup when VPN worked | **One-click restore** | Selects the newest healthy snapshot matching your PC, account, client versions and four file hashes. Excludes undo snapshots and lists the eligible changes for confirmation. |
| No backup and installation settings are missing | **Smart repair** | Checks Cisco signatures, the default location and installed Windows Installer components. Adds only independently verified missing values and leaves existing values unchanged. |
| You are unsure what failed, or reinstallation did not help | **Deep repair** | Reviews seven areas, offers the repair tools, and can start an eligible stopped agent or open Programs and Features. You can export a short diagnostic report. |

![Deep repair using sample data](docs/deep-en.png)

**One-click restore** automates backup selection. Disconnect VPN, close the Cisco window and wait for installation or updates to finish. You must approve elevation and confirm the proposed changes. For a specific snapshot or a subset of values, choose **Preview restore** instead.

**Smart repair** can fill five missing values covering the VPN and full-install flags, install folder, UI executable path and UI version. It checks the signed Cisco Agent and UI, Windows Installer registration and installed components against a read-only cached MSI database. It never runs a cached package, copies arbitrary paths or guesses service settings. Unsupported values are skipped. Smart repair does not mark the damaged state as healthy. Save a new backup once the connection works.

**Deep repair** checks program signatures, installer records, installation settings, VPN Agent registration and state, two driver registrations, the virtual adapter and its Plug and Play status, and selected registry access rules. The last check covers readability and broad write grants for common groups. The checks do not cover every permission or driver signature. With your confirmation, Guardian can start a stopped, registered, automatic VPN Agent after offline, installation and access checks pass. Existing policy may cause reconnection. Guardian does not recreate services, reinstall drivers, loosen permissions or reset Windows.

If Windows offers Repair or Change, follow [Microsoft’s repair guide](https://support.microsoft.com/en-us/windows/apps/repair-apps-and-programs-in-windows). If these options are disabled or a driver, service or permission is damaged, ask your IT team for the approved installer. [Cisco’s DART guide](https://www.cisco.com/c/en/us/support/docs/security/secure-client/221919-collect-dart-bundle-for-secure-client.html) explains how to collect diagnostics. Keep these bundles private. Account, gateway, ISP and organization policy issues may need administrator support.

## Updating Guardian and moving the backup task

Starting with v2.2.0, opening a newer Guardian release automatically moves an existing enabled backup task to the new installation. You still choose when to download and extract a release. Updating Guardian does not trigger a Cisco snapshot.

1. Exit the previous app, including the tray icon. Extract the full ZIP to a permanent private folder on a local fixed drive. Keep the `backup` folder next to the app.
2. Open **AnyConnectGuardian.exe** as the same standard Windows user. The move works offline. No VPN connection or second registration is required.
3. Choose **Task migrated** or **Auto backup**, then **Task path and migration status**. Check that the task points to the new `backup\EventBackup.ps1` before removing the old installation. Encrypted backups and language preferences stay in the original user profile.

Guardian checks the existing user, event 2039 subscription, action and script files. It compares the new script with the copy embedded in the app. Before updating the path and version it saves the previous task XML in `%LOCALAPPDATA%\CampusVPNRescue\TaskMigration`. It verifies the resulting definition, including the original permissions and trigger. If verification fails it attempts rollback only when the registration still matches its own write. Guardian never deletes the old folder.

Missing and disabled tasks stay that way. Guardian retries a busy task for about two minutes. Opening an older version or a second copy of the same version leaves a working newer installation in place. If **Check backup** appears, keep the old installation, verify the files and use a private permanent folder without write access for other standard users. Reopen the latest version after correcting the problem.

## First run

1. Extract the entire ZIP to a permanent folder. Open **AnyConnectGuardian.exe** as a standard user. The app is unsigned. If security software blocks it, stop and review the detection. Do not disable protection.
2. Use the Simplified Chinese or English language button in the header to switch languages. The app remembers the choice for your Windows account.
3. Connect in Cisco. When you can reach your usual resources, press **Save backup**. A backup is local and encrypted for the current account.
4. Open **Startup & tray** to choose how Guardian starts, minimizes and closes. Stay-awake mode and disconnect alerts continue in the tray.

Windows can still lock or turn off the display. The toolkit prevents idle sleep only while the adapter has an address and AC power is available. Battery use is opt-in for the current session. No artificial traffic, automated sign-in or simulated input. It cannot override a gateway timeout or keep a sleeping computer connected.

## Startup and tray

**The first time you click ×, Guardian asks whether to keep running in the tray or exit.** By default, your choice applies just once. Check **Remember my choice and don’t ask again** before choosing a button to use that action next time, including after a restart. Press Esc or close the prompt to cancel without saving.

![Close prompt with an optional checkbox to remember your choice](docs/close-en.png)

Open **Startup & tray** from the dashboard or the tray icon’s right-click menu. Changes are saved automatically.

| Setting | Default | How it works |
| --- | --- | --- |
| Start Guardian with Windows | Off | Launches Guardian when you sign in to your Windows account. It never signs in to the VPN or connects it for you. |
| Start in the tray at sign-in | On when startup is enabled | Turn this off to open the dashboard at sign-in. Starting Guardian manually always shows the window. |
| Minimize to the tray | On | Turn this off to keep the minimized window on the taskbar. **Hide to tray now** works independently. |
| When closing | Ask every time | Choose **Keep in tray** or **Exit Guardian**. Select **Ask every time** to restore the prompt. |

Double-click the tray icon or open Guardian again to return. To quit without a prompt, right-click the tray icon and choose **Exit and release power request**. This stops stay-awake mode and disconnect alerts. The separate automatic backup task keeps working.

![Startup and tray settings with sample data](docs/settings-en.png)

Enabling startup adds `AnyConnect Guardian.lnk` to your Windows Startup folder. Turning it off removes Guardian’s shortcut. Check **Settings → Apps → Startup** if Windows has disabled this entry. If you move the app and Guardian reports that another copy starts at sign-in, run the new copy and turn startup off and back on. Window preferences are stored in `%LOCALAPPDATA%\CampusVPNRescue\window.ini`.

## What to check

| Issue | Start here |
| --- | --- |
| Service provider or network sign-in warning | Look at **Events**, including the time of the next successful connection. **Test connection** optionally opens Microsoft's HTTP connectivity page. Verify the domain and HTTPS certificate before entering credentials on a portal. |
| Frequent disconnects | Review the local adapter log. Three consecutive offline polls trigger a notification, including after a manual disconnect. An adapter address alone cannot establish reachability. |
| Changed settings | Review **Registry**. A difference is a reason to investigate, not proof of damage. |
| Cannot start the client | Check service status, installation files and the selected backup. Missing drivers, missing services or damaged permissions require separate repair. |

## Optional backup after updates

**Auto backup** shows the Windows task and opens its log, script folder or Task Scheduler. For first-time setup only, review both scripts in `backup`, then run `./backup/RegisterEvent.ps1` once from Windows PowerShell as the intended user. Use your normal execution policy. Registration may be restricted by your administrator.

The visible, limited task **CampusVPNRescue - Back up after Cisco VPN connection** listens for event 2039 while the user is logged on. It checks the session's reported Agent version, adapter address, services and settings, then rechecks after six seconds. A new Agent/UI version pair gets one normal snapshot. Older files remain. This also works with the main window closed. A console may appear briefly. To stop automatic backups, disable or remove that task in Task Scheduler before moving the scripts.

## Recovery boundaries

- Designed for the default x64 Windows installation with Cisco in `C:\Program Files (x86)\Cisco\Cisco Secure Client`. Different paths, versions, drivers or event formats may require changes.
- Compares 23 entries. Five product values (`VPNClientInstalled`, `Full Install`, `InstallPathWithSlash`, `UI\ExePath`, `UI\Setup\Version`) and the existing VPN Agent start mode are eligible for restore. The remaining 17 are read-only.
- Disconnect first. Preview individual changes and confirm again after elevating with the same Windows account. Restore checks the machine, user, version and hashes of four files. The tool saves a pre-change snapshot, verifies writes and attempts rollback after errors. Unexpected paths and unsafe previous values cannot be reintroduced through Undo. No automatic service restart. Undo acts on individual values and may leave empty keys.
- ACR2 snapshots use Windows DPAPI. They are not a system image or a migration tool. Keep your backups private. Local state is in `%LOCALAPPDATA%\CampusVPNRescue`. Review exported reports before sharing. No telemetry.

## Build and test

Windows x64, .NET Framework 4.8 and Windows PowerShell 5.1. No package downloads.

```powershell
.\Build.ps1
.\Build.ps1 -Test -RegistryTest
```

The build writes `build\AnyConnectGuardian.exe` and its `backup` folder. Migration tests use simulated task definitions. UI tests generate synthetic screenshots. Backup integration tests require a matching, connected client and use a temporary vault. Registry tests use a randomized HKCU test subtree and simulate service changes. They do not write to the Cisco installation. Live registry recovery and a real client upgrade are outside the test suite.

v3.1.0 passed 53 startup, tray and close dialog checks, 74 isolated registry and repair checks, 66 simulated task migration checks, 12 temporary backup checks, 16 power states and bilingual UI tests. Startup tests use a real Windows shortcut in a temporary folder and simulate sign-in without changing your startup entries or rebooting Windows. Run `.\build\Preview.exe --local` from the project root for sample screenshots and read-only local diagnostics.
