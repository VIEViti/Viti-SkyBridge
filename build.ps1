[CmdletBinding()]
param([switch]$Tests)
$ErrorActionPreference = 'Stop'
if (-not [Environment]::Is64BitProcess) { throw '64-bit PowerShell is required.' }
$fx = Join-Path $env:windir 'Microsoft.NET\Framework64\v4.0.30319'
$csc = Join-Path $fx 'csc.exe'
$dir = Join-Path $PSScriptRoot 'build'
New-Item -ItemType Directory -Force -Path $dir | Out-Null
$refs = 'Media','Foundation','Graphics' | ForEach-Object { "/r:$env:windir\System32\WinMetadata\Windows.$_.winmd" }
$options = @('/nologo','/platform:x64','/optimize+','/warnaserror+','/codepage:65001',
    '/r:Accessibility.dll','/r:System.Runtime.dll','/r:System.Drawing.dll','/r:System.Windows.Forms.dll',
    '/r:System.Web.Extensions.dll',"/r:$fx\WPF\System.Speech.dll")
$sources = (Get-ChildItem -LiteralPath (Join-Path $PSScriptRoot 'src') -File -Filter '*.cs').FullName
if ($Tests) {
    $out = Join-Path $dir 'Checks.exe'
    & $csc @options @refs /target:exe /main:SkyBridge.Checks "/out:$out" @sources "$PSScriptRoot\tests\Checks.cs"
} else {
    $out = Join-Path $dir 'SkyBridge.exe'
    & $csc /nologo /target:exe /r:System.Drawing.dll "/out:$dir\IconBuilder.exe" "$PSScriptRoot\Icon.cs" "$PSScriptRoot\src\Sphere.cs"
    if ($LASTEXITCODE -ne 0) { throw 'Icon builder compilation failed.' }
    & "$dir\IconBuilder.exe" "$dir\SkyBridge.ico"
    if ($LASTEXITCODE -ne 0) { throw 'Icon generation failed.' }
    & $csc @options @refs /target:winexe "/win32icon:$dir\SkyBridge.ico" "/out:$out" @sources
}
if ($LASTEXITCODE -ne 0) { throw 'Compilation failed.' }
$speech = Join-Path $dir 'speech'
New-Item -ItemType Directory -Force -Path $speech | Out-Null
Copy-Item -LiteralPath "$PSScriptRoot\speech\transcribe.py" -Destination $speech -Force
Write-Output $out
