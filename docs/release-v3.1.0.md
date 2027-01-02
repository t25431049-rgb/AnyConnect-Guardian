# AnyConnect Guardian v3.1.0 · Windows x64

[下载 Windows 便携版 / Download ZIP](https://github.com/t25431049-rgb/AnyConnect-Guardian/releases/download/v3.1.0/AnyConnect-Guardian-v3.1.0-win-x64.zip) · [中文说明](https://github.com/t25431049-rgb/AnyConnect-Guardian/blob/v3.1.0/README.zh-CN.md) · [English guide](https://github.com/t25431049-rgb/AnyConnect-Guardian/blob/v3.1.0/README.md) · [SHA-256](https://github.com/t25431049-rgb/AnyConnect-Guardian/blob/v3.1.0/dist/SHA256SUMS.txt)

### 启动与托盘

第一次点击主窗口的 **×** 时，可以选择「保留在托盘」或「退出程序」。勾选「记住我的选择，下次不再提示」后，重启仍会沿用这次选择。想重新选择，打开「启动与托盘」，将「点击 × 时」改回「每次询问」。

- **开机自启默认关闭。** 开启后，Guardian 会在当前用户登录 Windows 时启动，默认直接进入托盘。可取消「自启时直接进入托盘」以显示主窗口。Guardian 不会替你登录或连接 VPN。
- **最小化到托盘默认开启。** 取消勾选即可把窗口留在任务栏。双击托盘图标或再次打开程序可返回主窗口。
- 如需**完全退出**，请右键托盘图标，选择「退出并释放电源请求」。防睡眠和断线提醒会停止，独立的自动备份任务继续运行。

**升级时**，先从托盘退出旧版，完整解压到固定目录，然后用原 Windows 账户以普通权限打开 `AnyConnectGuardian.exe`。旧备份会保留。若更换目录，请先确认已启用的自动备份任务已迁移，再移除旧目录。

**建议常备 Guardian。** 趁 VPN 正常、能访问常用资源时点击「新建备份」，也可以启用[升级后自动备份](https://github.com/t25431049-rgb/AnyConnect-Guardian/blob/v3.1.0/README.zh-CN.md#自动备份)。如果重装 AnyConnect 仍然无效，在考虑重置电脑前可以先做「深度修复」检查。有兼容备份可一键恢复符合条件的设置，没有旧备份也可尝试补回能核实的缺失值。

### Startup and tray

The first time you click **×**, choose **Keep in tray** or **Exit Guardian**. Check **Remember my choice and don’t ask again** to keep that choice across restarts. To bring the prompt back, open **Startup & tray** and set **When closing** to **Ask every time**.

- **Start Guardian with Windows is off by default.** Enable it to start Guardian in the tray when you sign in. Clear **Start in the tray at sign-in** to show the dashboard instead. Guardian never signs in to the VPN or connects it for you.
- **Minimize to the tray is on by default.** Turn it off to keep the window on the taskbar. Double-click the tray icon or open Guardian again to restore the dashboard.
- **To quit**, right-click the tray icon and choose **Exit and release power request**. Stay-awake mode and disconnect alerts stop. The separate automatic backup task keeps working.

**To upgrade**, exit the previous copy from the tray. Extract the entire ZIP to a permanent folder and open `AnyConnectGuardian.exe` as a standard user with the same Windows account. Older backups stay available. If you changed folders, verify that any enabled backup task has moved before removing the old copy.

**Keep Guardian handy.** Select **Save backup** while your usual resources are reachable and consider [automatic backups after Cisco updates](https://github.com/t25431049-rgb/AnyConnect-Guardian/blob/v3.1.0/README.md#optional-backup-after-updates). If reinstalling AnyConnect did not help, run **Deep repair** before resetting Windows. A compatible backup can restore supported settings. Without one, **Smart repair** can still fill verified missing values.

### 验证与兼容性 / Verification and compatibility

Windows x64 · .NET Framework 4.8 · Cisco Secure Client 5.1 · 独立开发，未签名，不含 Cisco 软件。Independent unsigned build. No Cisco software included.

已通过 53 项启动与托盘检查、74 项隔离注册表及修复检查、66 项模拟任务迁移检查、12 项临时备份检查、16 种电源状态及中英文界面测试。自启测试使用临时目录的快捷方式模拟登录，未重启电脑。

The test suite passed 53 startup and tray checks, 74 isolated registry and repair checks, 66 simulated task migration checks and 12 temporary backup checks. It also covered 16 power states and both languages. Sign-in was simulated with a real shortcut in a temporary folder. No reboot was performed.

SHA-256 · `1544afbb46be9f82cace66e5e825192fdb9c7d6d614b3b4b690180e746e446e8`
