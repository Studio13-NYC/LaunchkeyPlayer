$ErrorActionPreference = 'Stop'
$assetDir = Join-Path $PSScriptRoot '..\assets'
New-Item -ItemType Directory -Force $assetDir | Out-Null
$baseUrl = 'https://raw.githubusercontent.com/mrbumpy409/GeneralUser-GS/684543d5e5efaef08d02be50dcda8d552478fa60'
$target = Join-Path $assetDir 'GeneralUser-GS.sf2'
$expected = '9575028C7A1F589F5770FCCC8CFF2734566AF40CD26ED836944E9A5152688CFE'
if (!(Test-Path $target) -or (Get-FileHash $target).Hash -ne $expected) {
    Invoke-WebRequest "$baseUrl/GeneralUser-GS.sf2" -OutFile "$target.partial"
    if ((Get-FileHash "$target.partial").Hash -ne $expected) { throw 'SoundFont checksum mismatch' }
    Move-Item -LiteralPath "$target.partial" -Destination $target -Force
}
Write-Output "Verified GeneralUser GS: $expected"
