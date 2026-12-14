[CmdletBinding()]
param()
$ErrorActionPreference = 'Stop'
if (-not [Environment]::Is64BitProcess) { throw 'Use 64-bit PowerShell 7.' }
$root = Join-Path ([Environment]::GetFolderPath('LocalApplicationData')) 'VitiSkyBridge\speech'
$model = Join-Path $root 'small'
$venv = Join-Path $root 'venv'
$python = Join-Path $venv 'Scripts\python.exe'
New-Item -ItemType Directory -Force -Path $model | Out-Null

if (-not (Test-Path -LiteralPath $python)) {
    & py.exe -3.11 -I -m venv $venv
    if ($LASTEXITCODE) { throw 'Python 3.11 x64 and its py.exe launcher are required.' }
}
& $python -I -c "import struct,sys; sys.exit(0 if sys.version_info[:2] == (3,11) and struct.calcsize('P') == 8 else 1)"
if ($LASTEXITCODE) { throw 'Expected Python 3.11 x64 in the speech environment.' }
& $python -I -m pip --isolated --disable-pip-version-check install --only-binary=:all: --quiet --requirement "$PSScriptRoot\requirements.txt"
if ($LASTEXITCODE) { throw 'Failed to install offline recognition dependencies.' }
& $python -I -m pip check
if ($LASTEXITCODE) { throw 'Inconsistent speech dependencies.' }

$base = 'https://huggingface.co/Systran/faster-whisper-small/resolve/536b0662742c02347bc0e980a01041f333bce120'
$files = [ordered]@{
    'B55496AC7940A7AE47D2C01EAB40EDFD8701FEEC1229D9CCE3B40014383FB828' = 'config.json'
    'FB7B63191E9BB045082C79FD742A3106A12C99513AB30DF4A0D47FA6CB6FD0AB' = 'tokenizer.json'
    '34CE3FE1C5041027B3F8D42912270993F986DBC4BB34CF27F951E34A1E453913' = 'vocabulary.txt'
    '3E305921506D8872816023E4C273E75D2419FB89B24DA97B4FE7BCE14170D671' = 'model.bin'
}
foreach ($hash in $files.Keys) {
    $name = $files[$hash]
    $path = Join-Path $model $name
    if ((Test-Path -LiteralPath $path) -and (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash -eq $hash) {
        continue
    }
    Write-Output "Fetching $name for offline speech recognition..."
    $part = "$path.part"
    & curl.exe --fail --silent --show-error --location --proto '=https' --retry 3 "$base/$name" --output $part
    if ($LASTEXITCODE) { throw "Model download failed for $name." }
    if ((Get-FileHash -LiteralPath $part -Algorithm SHA256).Hash -ne $hash) {
        throw "Unexpected model file hash for $name."
    }
    Move-Item -LiteralPath $part -Destination $path -Force
}
& $python -I -u "$PSScriptRoot\transcribe.py" --self-test
if ($LASTEXITCODE) { throw 'Offline speech self-test failed.' }
Write-Output 'Local speech recognition is ready.'
