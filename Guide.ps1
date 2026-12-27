# SPDX-License-Identifier: GPL-3.0-only
$ErrorActionPreference='Stop'
Set-Location -LiteralPath $PSScriptRoot
$html=[IO.File]::ReadAllText((Join-Path $PSScriptRoot 'Guide.template.html'))
foreach($img in 'connected','occupied'){
    $bytes=[IO.File]::ReadAllBytes((Join-Path $PSScriptRoot "$img.png"))
    $html=$html.Replace(('%%'+$img.ToUpperInvariant()+'%%'),[Convert]::ToBase64String($bytes))
}
if($html.Contains('%%')){throw 'Incomplete guide'}
[IO.File]::WriteAllText((Join-Path $PSScriptRoot 'Guide.html'),$html,[Text.UTF8Encoding]::new($false))
