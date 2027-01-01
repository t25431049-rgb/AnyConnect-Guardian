#Requires -Version 5.1
[CmdletBinding()]param([switch]$Test,[switch]$RegistryTest)
$ErrorActionPreference='Stop'
Push-Location $PSScriptRoot
try{
    $csc=Join-Path $env:SystemRoot 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
    if(!(Test-Path $csc)){throw 'Windows x64 and .NET Framework 4.8 required.'}
    [void][IO.Directory]::CreateDirectory((Join-Path $PSScriptRoot 'build'))
    $common=@('/nologo','/utf8output','/platform:x64','/optimize+','/r:System.ServiceProcess.dll','/r:System.Security.dll','/r:System.Drawing.dll','/r:System.Windows.Forms.dll','/r:Microsoft.CSharp.dll','/win32manifest:src\app.manifest','/win32icon:src\Rescue.ico')
    $src=@('src\App.cs','src\Companion.cs','src\Core.cs','src\Diagnostics.cs','src\Registry.cs','src\Restore.cs')
    function Test-BuildResult {if($LASTEXITCODE -ne 0){throw "Build or test failed ($LASTEXITCODE)"}}
    & $csc @common /target:winexe /out:build\AnyConnectGuardian.exe @src
    Test-BuildResult
    Copy-Item -LiteralPath 'backup' -Destination 'build' -Recurse -Force
    if($Test){
        & $csc @common /target:exe /out:build\Preview.exe /main:AcRescue.Preview tests\Preview.cs @src
        Test-BuildResult
        & .\build\Preview.exe
        Test-BuildResult
        & "$env:SystemRoot\System32\WindowsPowerShell\v1.0\powershell.exe" -NoProfile -NonInteractive -File .\tests\Verify.ps1
        Test-BuildResult
    }
    if($RegistryTest){
        & $csc @common /target:exe /define:TEST /out:build\RegistryTests.exe /main:AcRescue.Tests tests\Tests.cs @src
        Test-BuildResult
        & .\build\RegistryTests.exe
        Test-BuildResult
    }
    Get-FileHash -LiteralPath .\build\AnyConnectGuardian.exe -Algorithm SHA256
}finally{Pop-Location}
