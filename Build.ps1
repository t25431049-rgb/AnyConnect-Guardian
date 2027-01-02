#Requires -Version 5.1
[CmdletBinding()]param([switch]$Test,[switch]$RegistryTest)
$ErrorActionPreference='Stop'
Push-Location $PSScriptRoot
try{
    $csc=Join-Path $env:SystemRoot 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
    if(!(Test-Path $csc)){throw 'Windows x64 and .NET Framework 4.8 required.'}
    [void][IO.Directory]::CreateDirectory((Join-Path $PSScriptRoot 'build'))
    $common=@('/nologo','/utf8output','/platform:x64','/optimize+','/r:System.ServiceProcess.dll','/r:System.Security.dll','/r:System.Drawing.dll','/r:System.Windows.Forms.dll','/r:Microsoft.CSharp.dll','/win32manifest:src\app.manifest','/win32icon:src\Rescue.ico')
    $common+=@('/r:System.Xml.Linq.dll','/resource:backup\EventBackup.ps1,Guardian.EventBackup.ps1')
    $common+='/r:System.Management.dll'
    $src=@('src\App.cs','src\Companion.cs','src\WindowOptions.cs','src\BackupTask.cs','src\Core.cs','src\Diagnostics.cs','src\Registry.cs','src\Restore.cs','src\InstallEvidence.cs','src\Recovery.cs','src\RepairUI.cs')
    function Test-BuildResult {if($LASTEXITCODE -ne 0){throw "Build or test failed ($LASTEXITCODE)"}}
    & $csc @common /target:winexe /out:build\AnyConnectGuardian.exe @src
    Test-BuildResult
    $version=[Diagnostics.FileVersionInfo]::GetVersionInfo((Resolve-Path -LiteralPath 'build\AnyConnectGuardian.exe').Path).FileVersion
    if(!(Select-String -LiteralPath 'backup\RegisterEvent.ps1' -SimpleMatch "<Version>$version</Version>") -or !(Select-String -LiteralPath 'src\app.manifest' -SimpleMatch ('assemblyIdentity version="'+$version+'"'))){throw 'Version mismatch in task registration or manifest.'}
    [void][IO.Directory]::CreateDirectory((Join-Path $PSScriptRoot 'build\backup'))
    Copy-Item -LiteralPath 'backup\EventBackup.ps1','backup\RegisterEvent.ps1' -Destination 'build\backup' -Force
    if($Test){
        & $csc @common /target:exe /out:build\MigrationTests.exe /main:AcRescue.MigrationTests tests\MigrationTests.cs @src
        Test-BuildResult
        & .\build\MigrationTests.exe
        Test-BuildResult
        & $csc @common /target:exe /out:build\Preview.exe /main:AcRescue.Preview tests\Preview.cs tests\WindowTests.cs @src
        Test-BuildResult
        & .\build\Preview.exe
        Test-BuildResult
        & "$env:SystemRoot\System32\WindowsPowerShell\v1.0\powershell.exe" -NoProfile -NonInteractive -File .\tests\Verify.ps1
        Test-BuildResult
    }
    if($RegistryTest){
        & $csc @common /target:exe /define:TEST /out:build\RegistryTests.exe /main:AcRescue.Tests tests\Tests.cs tests\RepairTests.cs @src
        Test-BuildResult
        & .\build\RegistryTests.exe
        Test-BuildResult
    }
    Get-FileHash -LiteralPath .\build\AnyConnectGuardian.exe -Algorithm SHA256
}finally{Pop-Location}
