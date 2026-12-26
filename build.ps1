[CmdletBinding()]
param([switch]$Tests)
$ErrorActionPreference = 'Stop'
Set-Location -LiteralPath $PSScriptRoot
$framework = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$compiler = Join-Path $framework 'csc.exe'
if (-not (Test-Path -LiteralPath $compiler)) { throw 'Use 64-bit Windows with .NET Framework 4.8.' }
$references = @('System.dll','System.Core.dll','System.Xml.dll','System.Runtime.Serialization.dll','System.Web.Extensions.dll','WPF\PresentationCore.dll','WPF\PresentationFramework.dll','WPF\WindowsBase.dll','System.Xaml.dll')
$flags = @('/nologo','/target:winexe','/optimize+','/warn:4','/warnaserror+','/codepage:65001','/platform:x64')
foreach ($name in $references) {
    $p = Join-Path $framework $name
    if (-not (Test-Path -LiteralPath $p)) { throw "Missing $name" }
    $flags += "/r:$p"
}
$out = Join-Path $PSScriptRoot 'out'
if (-not (Test-Path -LiteralPath $out)) { New-Item -Path $out -ItemType Directory | Out-Null }
$source = @(Get-ChildItem -LiteralPath '.\src' -Filter '*.cs' -File | Sort-Object Name | ForEach-Object {$_.FullName})
if (Test-Path -LiteralPath '.\src\app.manifest') { $flags += '/win32manifest:src\app.manifest' }
if (Test-Path -LiteralPath '.\src\adapter.py') { $flags += '/resource:src\adapter.py,RouteCanvas.adapter.py' }
if (Test-Path -LiteralPath '.\src\mark.ico') { $flags += '/win32icon:src\mark.ico' }
if ($Tests) {
    $flags = @($flags | Where-Object { $_ -ne '/target:winexe' })
    $flags += @('/target:exe','/main:RouteCanvas.Probe','/out:out\RouteTests.exe')
    $source += @(Get-ChildItem -LiteralPath '.\tests' -Filter '*.cs' -File | Sort-Object Name | ForEach-Object {$_.FullName})
} else {
    $flags += @('/main:RouteCanvas.Program','/out:out\RouteCanvas.exe')
}
& $compiler @flags @source
if ($LASTEXITCODE -ne 0) { throw 'Compilation failed' }
if ($Tests) {
    & '.\out\RouteTests.exe'
    if ($LASTEXITCODE -ne 0) { throw 'Test failed' }
}
