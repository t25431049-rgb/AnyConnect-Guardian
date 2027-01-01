#Requires -Version 5.1
# 手动配置普通账户的 Cisco 连接事件任务。不会安装或启动常驻程序。
[CmdletBinding()] param()
$ErrorActionPreference='Stop'
$taskName='CampusVPNRescue - Back up after Cisco VPN connection'
$account=[Security.Principal.WindowsIdentity]::GetCurrent().User.Value
$exe=[Security.SecurityElement]::Escape((Join-Path $env:SystemRoot 'System32\WindowsPowerShell\v1.0\powershell.exe'))
$ps1=[Security.SecurityElement]::Escape((Get-Item -LiteralPath (Join-Path $PSScriptRoot 'EventBackup.ps1')).FullName)
$xml=@"
<Task version="1.3" xmlns="http://schemas.microsoft.com/windows/2004/02/mit/task">
  <RegistrationInfo><Version>3.0.0.0</Version><Description>AnyConnect Guardian • Back up a new VPN version after Cisco event 2039. AnyConnect 守护者在新版首次连接后加密备份一次。</Description></RegistrationInfo>
  <Triggers><EventTrigger>
    <Enabled>true</Enabled>
    <Subscription>&lt;QueryList&gt;&lt;Query Id="0" Path="Cisco Secure Client - AnyConnect VPN"&gt;&lt;Select Path="Cisco Secure Client - AnyConnect VPN"&gt;*[System[EventID=2039]]&lt;/Select&gt;&lt;/Query&gt;&lt;/QueryList&gt;</Subscription>
    <Delay>PT5S</Delay>
  </EventTrigger></Triggers>
  <Principals><Principal id="CurrentUser"><UserId>$account</UserId><LogonType>InteractiveToken</LogonType><RunLevel>LeastPrivilege</RunLevel></Principal></Principals>
  <Settings>
    <MultipleInstancesPolicy>Queue</MultipleInstancesPolicy>
    <DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries><StopIfGoingOnBatteries>false</StopIfGoingOnBatteries>
    <StartWhenAvailable>true</StartWhenAvailable><AllowStartOnDemand>true</AllowStartOnDemand>
    <Enabled>true</Enabled><Hidden>false</Hidden><WakeToRun>false</WakeToRun>
    <ExecutionTimeLimit>PT2M</ExecutionTimeLimit>
    <RestartOnFailure><Interval>PT1M</Interval><Count>1</Count></RestartOnFailure>
  </Settings>
  <Actions Context="CurrentUser">
    <Exec><Command>$exe</Command><Arguments>-NoProfile -NonInteractive -File &quot;$ps1&quot;</Arguments></Exec>
  </Actions>
</Task>
"@
Register-ScheduledTask -TaskName $taskName -Xml $xml | Select-Object TaskName,State
