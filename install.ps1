[CmdletBinding()]
param([switch]$Launch, [switch]$Conversation)
$ErrorActionPreference = 'Stop'
$root = Join-Path ([Environment]::GetFolderPath('LocalApplicationData')) 'Programs\Viti SkyBridge'
$target = Join-Path $root 'SkyBridge.exe'
$link = Join-Path ([Environment]::GetFolderPath('DesktopDirectory')) 'Viti SkyBridge.lnk'
if (Get-Process -Name SkyBridge -ErrorAction SilentlyContinue | Where-Object { $_.Path -eq $target }) {
    throw 'Close Viti SkyBridge before installing an update.'
}
$wsh = New-Object -ComObject WScript.Shell
$shortcut = $wsh.CreateShortcut($link)
if ((Test-Path -LiteralPath $link) -and $shortcut.TargetPath -ne $target) {
    throw 'A shortcut of the same name already points elsewhere.'
}
if ($Conversation) { & (Join-Path $PSScriptRoot 'speech\install.ps1') }
$exe = & (Join-Path $PSScriptRoot 'build.ps1')
New-Item -ItemType Directory -Force -Path $root | Out-Null
Copy-Item -LiteralPath $exe -Destination $target -Force
if ((Get-FileHash -LiteralPath $target).Hash -ne (Get-FileHash -LiteralPath $exe).Hash) {
    throw 'Installed file does not match the build.'
}
$speech = Join-Path $root 'speech'
New-Item -ItemType Directory -Force -Path $speech | Out-Null
Copy-Item -LiteralPath "$PSScriptRoot\speech\transcribe.py" -Destination $speech -Force
if ((Get-FileHash "$speech\transcribe.py").Hash -ne (Get-FileHash "$PSScriptRoot\speech\transcribe.py").Hash) {
    throw 'Speech helper verification failed.'
}
$shortcut.TargetPath = $target
$shortcut.Arguments = ''
$shortcut.WorkingDirectory = $root
$shortcut.IconLocation = "$target,0"
$shortcut.Description = 'Viti SkyBridge - Windows Desktop Assistant'
$shortcut.Save()
if ($wsh.CreateShortcut($link).TargetPath -ne $target) { throw 'Shortcut verification failed.' }
Write-Output "Installed $target"
Write-Output "Desktop shortcut $link"
if ($Launch) { Start-Process -FilePath $link }
