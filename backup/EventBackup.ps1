#Requires -Version 5.1
# 本脚本只读取 Cisco 与 Windows 状态。由 2039 事件启动一次，结束即退出。
[CmdletBinding()]
param([switch]$CheckOnly)
Set-StrictMode -Version 2
$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.Security
Add-Type -AssemblyName System.ServiceProcess
$script:dataDir=Join-Path ([Environment]::GetFolderPath('LocalApplicationData')) 'CampusVPNRescue'
$script:vaultDir=Join-Path $script:dataDir 'Vault'
$script:entropy=[Text.Encoding]::UTF8.GetBytes('CampusVPNRescue.v2.CurrentUser')
$script:channel='Cisco Secure Client - AnyConnect VPN'
function Get-TextDigest([string]$Value) {
    $hash=[Security.Cryptography.SHA256]::Create()
    try {return [BitConverter]::ToString($hash.ComputeHash([Text.Encoding]::UTF8.GetBytes($Value))).Replace('-','')}
    finally {$hash.Dispose()}
}
function Get-VersionText([string]$Path) {
    $info=[Diagnostics.FileVersionInfo]::GetVersionInfo($Path)
    return '{0}.{1}.{2}.{3}' -f $info.FileMajorPart,$info.FileMinorPart,$info.FileBuildPart,$info.FilePrivatePart
}
function Read-ConfigValue([string]$SubKey,[string]$Name) {
    $k=[Microsoft.Win32.Registry]::LocalMachine.OpenSubKey($SubKey,$false)
    if($null -eq $k){return '#'}
    try{
        if($k.GetValueNames() -notcontains $Name){return '-'}
        $val=$k.GetValue($Name,$null,[Microsoft.Win32.RegistryValueOptions]::DoNotExpandEnvironmentNames)
        switch ($k.GetValueKind($Name).ToString()){
            'DWord' {return 'D:'+[string]$val}
            'String' {return 'S:'+$val}
            'ExpandString' {return 'E:'+$val}
            'MultiString' {return 'M:'+($val -join [char]0)}
            default {throw "不支持的值类型 $Name"}
        }
    }finally{$k.Dispose()}
}
function Get-ConnectedSession {
    # 2039 表明 Cisco 已建立 VPN 并可传输数据，2044 等握手事件不足以证明成功。
    $events=Get-WinEvent -FilterHashtable @{LogName=$script:channel;Id=2039,2036,2009,2010} -MaxEvents 100
    $established=$null
    foreach($ev in $events){
        $msg=[string]$ev.Properties[0].Value
        if($ev.Id -in 2009,2010 -and $msg -match 'Termination reason code'){return $null}
        if($ev.Id -eq 2039 -and !$established){
            if($msg -notmatch 'VPN connection has been established and can now pass data'){return $null}
            $established=$ev
        }
        if($ev.Id -eq 2036){
            if(!$established -or $msg -notmatch 'AnyConnect VPN version\s+(\d+\.\d+\.\d+\.\d+)\b'){return $null}
            return [pscustomobject]@{Version=$Matches[1];Record=[long]$established.RecordId;When=$established.TimeCreated.ToUniversalTime()}
        }
    }
    return $null
}
function Get-InstallSnapshot {
    if(![Environment]::Is64BitProcess){throw '请使用 64 位 Windows PowerShell。'}
    $homePath='C:\Program Files (x86)\Cisco\Cisco Secure Client\'
    $files=@(($homePath+'vpnagent.exe'),($homePath+'UI\csc_ui.exe'),'C:\Windows\System32\drivers\vpnva64-6.sys','C:\Windows\System32\drivers\acsock64.sys')
    $agent=Get-VersionText $files[0]
    $ui=Get-VersionText $files[1]
    if($agent -notmatch '^5\.' -or $ui -notmatch '^5\.'){throw '请核实新版本安装布局。'}
    $hashes=foreach($file in $files){(Get-FileHash -Algorithm SHA256 -LiteralPath $file).Hash}
    $device=[Microsoft.Win32.Registry]::GetValue('HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Cryptography','MachineGuid',$null)
    if(!$device){throw '无法确认设备。'}
    $id=Get-TextDigest ('AcRescue.v1/'+$device+'/'+[Security.Principal.WindowsIdentity]::GetCurrent().User.Value)
    foreach($name in 'csc_vpnagent','vpnva','acsock'){
        $svc=New-Object System.ServiceProcess.ServiceController($name)
        try{
            $expectedStart=if($name -eq 'csc_vpnagent'){2}else{3}
            if([int]$svc.Status -ne 4 -or [int]$svc.StartType -ne $expectedStart){throw "$name 尚未就绪。"}
        }finally{$svc.Dispose()}
    }
    $ready=$false
    foreach($adapter in [Net.NetworkInformation.NetworkInterface]::GetAllNetworkInterfaces()){
        if($adapter.Description -notlike '*Cisco AnyConnect Virtual Miniport*' -or $adapter.Description -like '*Filter-*' -or $adapter.OperationalStatus -ne 'Up'){continue}
        foreach($a in $adapter.GetIPProperties().UnicastAddresses){
            if(!$a.Address.IsIPv6LinkLocal -and $a.Address.ToString() -notmatch '^(169\.254\.|127\.|0\.0\.0\.0$|::1?$)'){$ready=$true}
        }
    }
    if(!$ready){throw '虚拟网卡无有效地址。'}
    $product='SOFTWARE\WOW6432Node\Cisco\Cisco Secure Client'
    $services='SYSTEM\CurrentControlSet\Services\'
    # 固定 ACR2 字段顺序。前六个是主程序的恢复值，余下十七个仅作对比。
    $values=@(
        foreach($n in 'VPNClientInstalled','Full Install','InstallPathWithSlash'){Read-ConfigValue $product $n}
        Read-ConfigValue ($product+'\UI') 'ExePath'
        Read-ConfigValue ($product+'\UI\Setup') 'Version'
        foreach($n in 'Start','ImagePath','ObjectName','Type','ErrorControl','DependOnService','Group','DelayedAutoStart'){Read-ConfigValue ($services+'csc_vpnagent') $n}
        foreach($driver in 'vpnva','acsock'){foreach($n in 'Start','Type','ImagePath','ErrorControl'){Read-ConfigValue ($services+$driver) $n}}
        Read-ConfigValue $product 'OrigNativeDoHSetting'
        Read-ConfigValue ($product+'\Upgrades') 'UpdateComplete'
    )
    $expected=@('D:1','S:on',('S:'+$homePath),('S:'+$files[1]),('S:'+$ui),'D:2',('E:"'+$files[0]+'"'),'S:LocalSystem','D:16','D:1','M:Tcpip','S:TDI',$null,
        'D:3','D:1','E:\SystemRoot\System32\drivers\vpnva64-6.sys','D:1','D:3','D:1','E:\SystemRoot\system32\DRIVERS\acsock64.sys','D:1')
    if($values.Count -ne 23){throw '快照字段数量不符。'}
    for($i=0;$i -lt $expected.Count;$i++){
        if($null -ne $expected[$i] -and (($i -lt 6 -and $values[$i] -cne $expected[$i]) -or $values[$i] -ne $expected[$i])){throw "第 $($i+1) 项与安装预期不符。"}
    }
    if($values[12] -notin '-','D:0' -or $values[21] -notmatch '^(-|D:[01])$' -or $values[22] -notin 'D:1','-','#'){throw '更新未完成或待核查。'}
    return [pscustomobject]@{Machine=$id;Binary=(Get-TextDigest ($hashes -join '/'));Version=$agent;UI=$ui;Values=$values}
}
function Read-Snapshot([string]$Path) {
    if((Get-Item -LiteralPath $Path).Length -gt 524288){throw '文件过大。'}
    $raw=[Security.Cryptography.ProtectedData]::Unprotect([IO.File]::ReadAllBytes($Path),$script:entropy,[Security.Cryptography.DataProtectionScope]::CurrentUser)
    $stream=[IO.MemoryStream]::new($raw,$false)
    $r=[IO.BinaryReader]::new($stream,[Text.Encoding]::UTF8)
    try{
        if($r.ReadString() -cne 'ACR2'){throw '备份格式不符。'}
        $id=$r.ReadString()
        if($id -cne [IO.Path]::GetFileNameWithoutExtension($Path)){throw '文件名不一致。'}
        $created=[datetime]::new($r.ReadInt64(),[DateTimeKind]::Utc)
        $machine=$r.ReadString();$binary=$r.ReadString();$version=$r.ReadString();$ui=$r.ReadString()
        $undo=$r.ReadBoolean();$mask=$r.ReadInt32()
        if($r.ReadInt32() -ne 23 -or (!$undo -and $mask -ne 63)){throw '备份范围不符。'}
        $values=@(for($i=0;$i -lt 23;$i++){$r.ReadString()})
        if($stream.Position -ne $stream.Length){throw '多余数据。'}
        return [pscustomobject]@{Machine=$machine;Binary=$binary;Version=$version;UI=$ui;Undo=$undo;Created=$created;Values=$values}
    }finally{$r.Dispose();$stream.Dispose()}
}
function Save-VerifiedCopy($State) {
    $id=[guid]::NewGuid().ToString('N')
    $file=Join-Path $script:vaultDir ($id+'.acv')
    $ms=[IO.MemoryStream]::new()
    $w=[IO.BinaryWriter]::new($ms,[Text.Encoding]::UTF8)
    try{
        $w.Write('ACR2');$w.Write($id);$w.Write([datetime]::UtcNow.Ticks)
        foreach($item in $State.Machine,$State.Binary,$State.Version,$State.UI){$w.Write([string]$item)}
        $w.Write($false);$w.Write([int]63);$w.Write([int]23)
        foreach($v in $State.Values){$w.Write([string]$v)}
        $w.Flush()
        $bytes=[Security.Cryptography.ProtectedData]::Protect($ms.ToArray(),$script:entropy,[Security.Cryptography.DataProtectionScope]::CurrentUser)
    }finally{$w.Dispose();$ms.Dispose()}
    $temp=Join-Path $script:vaultDir ($id+'.pending')
    $fs=[IO.File]::Open($temp,'CreateNew','Write','None')
    try{$fs.Write($bytes,0,$bytes.Length);$fs.Flush($true)}finally{$fs.Dispose()}
    $verify=Read-Snapshot $temp
    if($verify.Undo -or !(Compare-Install $verify $State)){throw '回读验证失败，未发布新快照。'}
    [IO.File]::Move($temp,$file)
    return $id
}
function Compare-Install($A,$B) {
    if($A.Machine -cne $B.Machine -or $A.Binary -cne $B.Binary -or $A.Version -cne $B.Version -or $A.UI -cne $B.UI){return $false}
    for($i=0;$i -lt 23;$i++){if($A.Values[$i] -cne $B.Values[$i]){return $false}}
    return $true
}
function Get-Decision($State,$Session,[datetime]$Now) {
    if(!$Session -or $Session.Version -cne $State.Version){return 'NoSession'}
    $last=[datetime]::MinValue
    foreach($file in [IO.Directory]::GetFiles($script:vaultDir,'*.acv')){
        $old=Read-Snapshot $file
        if($old.Machine -cne $State.Machine -or $old.Undo){continue}
        if($old.Version -ceq $State.Version -and $old.UI -ceq $State.UI){
            if($old.Binary -cne $State.Binary){return 'FileChange'}
            return 'AlreadySaved'
        }
        if($old.Created -gt $last){$last=$old.Created}
    }
    if($Session.When -le $last -or $Session.When -gt $Now.AddSeconds(5) -or $Session.When -lt $Now.AddMinutes(-3)){return 'OldEvent'}
    return 'NewVersion'
}
function Invoke-ConnectionBackup([switch]$DryRun) {
    $session=Get-ConnectedSession
    if(!$session){return '未找到有效的本次连接。'}
    $state=Get-InstallSnapshot
    $label='VPN '+$state.Version+' / UI '+$state.UI
    $choice=Get-Decision $state $session ([datetime]::UtcNow)
    if($DryRun -or $choice -ne 'NewVersion'){return "$label  连接记录 $($session.Record)  $choice"}
    Start-Sleep -Seconds 6
    $current=Get-InstallSnapshot
    $recent=Get-ConnectedSession
    if(!$recent -or $recent.Record -ne $session.Record -or !(Compare-Install $state $current)){return '连接或配置发生变化，等待下次连接。'}
    $lock=[IO.File]::Open((Join-Path $script:dataDir 'backup.lock'),'OpenOrCreate','ReadWrite','None')
    try{
        $final=Get-Decision $current $recent ([datetime]::UtcNow)
        if($final -ne 'NewVersion'){return "$label  $final"}
        $guid=Save-VerifiedCopy $current
        return "$label  已新增并验证 $guid.acv"
    }finally{$lock.Dispose()}
}
if($MyInvocation.InvocationName -ne '.'){
    $status=0
    try{
        if(!$CheckOnly){[void][IO.Directory]::CreateDirectory($script:vaultDir)}
        $result=Invoke-ConnectionBackup -DryRun:$CheckOnly
    }catch{$result='未保存。'+$_.Exception.Message;$status=1}
    if(!$CheckOnly){
        $preference=Join-Path $script:dataDir 'language.txt'
        $en=if(Test-Path -LiteralPath $preference){[IO.File]::ReadAllText($preference).Trim() -eq 'en'}else{[Globalization.CultureInfo]::CurrentUICulture.TwoLetterISOLanguageName -ne 'zh'}
        if($en){
            $result=$result.Replace('连接记录','Event').Replace('已新增并验证','Saved and verified ').Replace('未找到有效的本次连接。','No current session confirmed.').Replace('连接或配置发生变化，等待下次连接。','Connection or settings changed. Waiting for the next connection.').Replace('AlreadySaved','Backup already exists.').Replace('NoSession','No matching session.').Replace('FileChange','File mismatch. Check the installation.').Replace('OldEvent','Waiting for a new connection.')
            if($status -ne 0){$result='Backup skipped. Check the client, service, adapter, registry and vault.'}
        }else{
        $result=$result.Replace('AlreadySaved','已有本版本的正常备份，跳过重复保存。').Replace('NoSession','当前版本与连接事件不符，未保存。').Replace('FileChange','版本号相同但文件指纹变化，请核查安装后手动备份。').Replace('OldEvent','连接记录较早，等待下一次成功连接。')
        }
        $line=(Get-Date -Format 'yyyy-MM-dd HH:mm:ss')+'  '+$result+[Environment]::NewLine
        [IO.File]::AppendAllText((Join-Path $script:dataDir '连接事件备份记录.txt'),$line,[Text.UTF8Encoding]::new($true))
    }
    Write-Output $result
    exit $status
}
