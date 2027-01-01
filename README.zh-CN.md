# AnyConnect Guardian · AnyConnect 守护者

**Windows x64 · Cisco Secure Client 5.1 · 简体中文和 English**

[下载 Windows 版 v2.1.0](https://github.com/t25431049-rgb/AnyConnect-Guardian/raw/refs/heads/main/dist/AnyConnect-Guardian-v2.1.0-win-x64.zip) · [SHA-256 校验值](dist/SHA256SUMS.txt) · [English](README.md)

AnyConnect 守护者是面向 Cisco AnyConnect 和 Cisco Secure Client 用户的 Windows 工具。连接期间可防止电脑因空闲而睡眠，断线后可检查事件和配置差异。启用自动备份后，每个新版本首次成功连接时都会保存一份加密快照。

本项目独立开发，与 Cisco 无隶属关系，未经 Cisco 官方背书。需另行安装 Cisco 客户端。下图使用模拟数据。

![中文界面](docs/zh.png)

## 升级到 v2.1.0

请退出旧程序，再启动 **AnyConnectGuardian.exe**。已有备份、语言偏好和 Windows 事件任务可以继续使用。为保留兼容性，内部数据目录和任务标识保持不变。已经登记过任务的用户请保留原脚本目录，无需重复登记。

## 初次使用

1. 完整解压到固定目录，以普通用户身份打开 AnyConnectGuardian.exe。程序未做发行商签名。遇到安全软件告警时应先停止运行并核查，请勿关闭防护。
2. 点击右上角 English 或简体中文切换语言，选择会保存在当前 Windows 账户中。
3. 使用 Cisco 连接 VPN，确认能访问所需资源后点击「新建备份」。老用户可以直接读取同账户原有的 ACR2 备份。
4. 最小化到托盘可继续防睡眠和接收离线提醒。双击托盘图标返回。关闭窗口或选择退出会释放电源请求。

默认仅在接通电源且 VPN 网卡已获得地址时防止空闲睡眠，电池模式需单独勾选。电脑仍能锁屏和熄屏。工具不生成维持会话的流量，不代为登录，无法阻止VPN 网关超时、合盖或手动睡眠。

## 断线时

- 连续三次检测到网卡离线时会提醒，包括主动断开。网卡有地址不等于校内服务可达。
- 提示「运营商限制」时先看「网络事件」里的门户检测和后续连接记录。「打开联网检测页」经确认后在浏览器中打开微软的 HTTP 连通性页面。请核实认证网站的正式域名和 HTTPS 证书，不要在 HTTP 页面输入密码。
- 注册表有差异时先核对版本和恢复点。出现网络提示不一定需要恢复注册表。

## 自动备份

「自动备份」菜单可以查看现有任务、打开记录、脚本目录或任务计划程序。已启用旧任务时请保留原脚本目录，不必重复安装。新用户可先查看 backup 文件夹内的两个脚本，在 Windows PowerShell 中运行 .\backup\RegisterEvent.ps1 登记任务。请遵守系统脚本策略和单位管理要求。

当前用户登录后，Windows 任务在 Cisco 报告 VPN 已建立且可传输数据的事件 2039 出现时运行。核对本次连接的版本、网卡、服务及配置，再等 6 秒复查。每组新的 VPN Agent 和界面版本保存一次，旧备份会保留。主程序不必常驻，可能短暂出现 PowerShell 窗口。

如需停用，在任务计划程序库中禁用或移除 **CampusVPNRescue - Back up after Cisco VPN connection**。任务指向登记时的脚本路径，移动目录前请先移除该任务。

## 安全恢复

按默认安装在 C:\Program Files (x86)\Cisco\Cisco Secure Client 的 5.1 客户端设计。目录、事件格式或驱动布局不同可能无法工作。核对 23 项，只允许恢复 5 个安装及界面值和已注册的 VPN Agent 启动方式，另外 17 项仅供比对。

先从 Cisco 主动断开连接，等升级或安装结束，再点击「预览恢复」。逐项选择，同一账户提权后再次确认。程序会检查机器、账户、版本和四个文件的指纹。写入前保存操作前快照，写入后回读，发生异常时尝试回退。「预览撤回」不能重新写入未知路径或不安全的旧值。不会自动重启服务，不能重建丢失的服务、驱动或系统权限。

备份使用当前用户的 Windows DPAPI 加密，位于 %LOCALAPPDATA%\CampusVPNRescue\Vault。重置 Windows 或换机后可能无法使用。不要公开备份，分享报告前请先核查内容。本程序不上传诊断数据。

## 构建

需要 x64 Windows、.NET Framework 4.8 和 Windows PowerShell 5.1。运行 .\Build.ps1 编译。运行 .\Build.ps1 -Test -RegistryTest 验证双语界面、临时快照和隔离注册表。快照兼容性测试需要连接处于正常状态的匹配客户端。测试不写入真实 Cisco 配置，也不执行真实客户端升级。
