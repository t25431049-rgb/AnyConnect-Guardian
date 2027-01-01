# 用临时目录验证实际 PowerShell 处理及 v1 软件对 ACR2 快照的兼容性
[CmdletBinding()] param()
$ErrorActionPreference='Stop'
[Console]::OutputEncoding=[Text.Encoding]::UTF8
. (Join-Path $PSScriptRoot '..\backup\EventBackup.ps1')
$realDir=$script:vaultDir
$original=Get-InstallSnapshot
$testDir=Join-Path ([IO.Path]::GetTempPath()) ('AnyConnectGuardian-Test-'+[guid]::NewGuid().ToString('N'))
$script:dataDir=$testDir
$script:vaultDir=Join-Path $testDir 'Vault'
[void][IO.Directory]::CreateDirectory($script:vaultDir)
$script:passed=0
function Assert-Case([bool]$OK,[string]$Label){
    if(!$OK){throw $Label}
    $script:passed++;Write-Host "PASS $Label"
}
function Copy-Install($s){
    return [pscustomobject]@{Version=$s.Version;UI=$s.UI;Machine=$s.Machine;Binary=$s.Binary;Values=$s.Values.Clone()}
}
try {
    $old=Copy-Install $original
    $old.Version='5.1.0.10';$old.Binary=Get-TextDigest 'test archives only'
    $previous=Save-VerifiedCopy $old
    $oldPath=Join-Path $script:vaultDir ($previous+'.acv')
    $oldHash=(Get-FileHash $oldPath).Hash
    $clock=[datetime]::UtcNow
    $script:fakeSession=[pscustomobject]@{Version=$original.Version;Record=101;When=$clock}
    $script:current=Copy-Install $original
    $script:drop=$false
    $script:reads=0
    function Get-ConnectedSession {
        $script:reads++
        if($script:drop -and $script:reads -gt 1){return $null}
        return $script:fakeSession
    }
    function Get-InstallSnapshot {return $script:current}
    Assert-Case ((Get-Decision $original $null $clock) -eq 'NoSession') '没有成功连接时不备份'
    $script:fakeSession.Version='5.1.0.10'
    Assert-Case ((Get-Decision $original $script:fakeSession $clock) -eq 'NoSession') '拒绝上一版本连接'
    $script:fakeSession.Version=$original.Version
    Assert-Case ((Get-Decision $original $script:fakeSession $clock.AddMinutes(5)) -eq 'OldEvent') '拒绝旧会话'
    Assert-Case ((Get-Decision $original $script:fakeSession $clock) -eq 'NewVersion') '识别版本升级'
    $script:drop=$true
    $result=Invoke-ConnectionBackup
    Assert-Case ($result.Contains('等待下次连接') -and [IO.Directory]::GetFiles($script:vaultDir,'*.acv').Length -eq 1) '6 秒内掉线时不保留异常快照'
    $script:drop=$false
    $result=Invoke-ConnectionBackup
    Assert-Case ($result.Contains('已新增并验证') -and [IO.Directory]::GetFiles($script:vaultDir,'*.acv').Length -eq 2) '成功时只新增一份 DPAPI 快照'
    $result=Invoke-ConnectionBackup
    Assert-Case ($result.Contains('AlreadySaved') -and [IO.Directory]::GetFiles($script:vaultDir,'*.acv').Length -eq 2) '再次成功连接不会重复写入'
    Assert-Case ((Get-FileHash $oldPath).Hash -ceq $oldHash) '保留旧备份，逐字节不变'
    $script:fakeSession.When=[datetime]::UtcNow
    $script:current.UI='5.1.20.1';$script:current.Values[4]='S:5.1.20.1'
    Assert-Case ((Get-Decision $script:current $script:fakeSession ([datetime]::UtcNow)) -eq 'NewVersion') '识别仅界面升级'
    $script:current=Copy-Install $original
    $script:current.Binary='unexpected'
    Assert-Case ((Get-Decision $script:current $script:fakeSession ([datetime]::UtcNow)) -eq 'FileChange') '同版本文件变化不会自动写入'
    $exe=Join-Path (Split-Path $PSScriptRoot -Parent) 'build\AnyConnectGuardian.exe'
    if(!(Test-Path -LiteralPath $exe)){throw 'Run Build.ps1 first.'}
    $assembly=[Reflection.Assembly]::LoadFrom($exe)
    $vault=$assembly.GetType('AcRescue.Vault')
    $flags=[Reflection.BindingFlags]'NonPublic,Static'
    $instance=[Reflection.BindingFlags]'NonPublic,Instance'
    $vault.GetField('Folder',$flags).SetValue($null,[string]$script:vaultDir)
    $id=(Get-ChildItem -LiteralPath $script:vaultDir -Filter '*.acv' | Where-Object BaseName -ne $previous).BaseName
    $snap=$vault.GetMethod('Load',$flags).Invoke($null,@([string]$id))
    $live=$assembly.GetType('AcRescue.Live').GetMethod('Capture',$flags).Invoke($null,$null)
    Assert-Case ($snap.GetType().GetMethod('Compatible',$instance).Invoke($snap,@($live))) '集成版自检软件可解密新快照，识别机器与程序指纹'
    $values=$snap.GetType().GetField('Values',$instance).GetValue($snap)
    $actual=$live.GetType().GetField('Values',$instance).GetValue($live)
    Assert-Case ($values.Length -eq 23 -and ($actual -join '|') -ceq ($values -join '|')) '集成版 23 项字段、顺序、类型和值全部一致'
    Write-Output "通过 $script:passed 项，仅使用了临时备份目录。"
}
finally {
    if($script:vaultDir -ne $realDir -and (Split-Path $script:vaultDir -Parent) -eq $testDir){
        foreach($file in [IO.Directory]::GetFiles($script:vaultDir)){[IO.File]::Delete($file)}
        [IO.Directory]::Delete($script:vaultDir,$false)
        [IO.File]::Delete((Join-Path $testDir 'backup.lock'))
        [IO.Directory]::Delete($testDir,$false)
    }
}
