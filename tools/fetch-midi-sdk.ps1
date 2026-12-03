$ErrorActionPreference = 'Stop'
$directory = Join-Path $PSScriptRoot '..\packages'
New-Item -ItemType Directory -Force $directory | Out-Null
$name = 'Microsoft.Windows.Devices.Midi2.1.0.17-rc.4.25.nupkg'
$package = Join-Path $directory $name
if (!(Test-Path -LiteralPath $package)) {
    Invoke-WebRequest "https://github.com/microsoft/MIDI/releases/download/rc-4/$name" -OutFile $package
}
if ((Get-FileHash -LiteralPath $package -Algorithm SHA256).Hash -ne 'D0A420E724154AAF707CBCEEFDE0E355B0B6D9DCD37160F767BFAC6A9C9A86E6') {
    throw 'Windows MIDI SDK package hash mismatch.'
}
