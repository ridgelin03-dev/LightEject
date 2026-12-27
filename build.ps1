# SPDX-License-Identifier: GPL-3.0-only
param([string]$Mode='Check')
$ErrorActionPreference='Stop'
Set-Location -LiteralPath $PSScriptRoot
$fx=Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$csc=Join-Path $fx 'csc.exe'
if($Mode -eq 'Package'){
    & $csc /nologo /codepage:65001 /platform:x64 /out:Package.exe Package.cs
    if($LASTEXITCODE -ne 0){throw 'Packaging build failed'}
    & .\Package.exe
    if($LASTEXITCODE -ne 0){throw 'MSI generation failed'}
    return
}
$arguments=@('/nologo','/codepage:65001','/platform:x64','/optimize+','/r:System.Management.dll','/r:Microsoft.CSharp.dll','/r:System.Xaml.dll',"/r:$fx\WPF\PresentationFramework.dll","/r:$fx\WPF\PresentationCore.dll","/r:$fx\WPF\WindowsBase.dll",'/resource:Desk.xaml,Desk.xaml','Disk.cs','Flow.cs','Owners.cs','Assist.cs','Desk.cs','Main.cs')
if ($Mode -eq 'Release'){
    $arguments+=@('/target:winexe','/out:LightEject.exe','/win32icon:app.ico','/win32manifest:app.manifest')
}else{
    $arguments+=@('/target:exe',"/out:$Mode.exe","$Mode.cs","/main:Unplug.$Mode")
}
$flags=@($arguments | Where-Object { $_ -like '/*' })
$sources=@($arguments | Where-Object { $_ -notlike '/*' })
& $csc @flags @sources
if($LASTEXITCODE -ne 0){throw 'Build failed'}
