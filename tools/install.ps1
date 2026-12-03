param([switch]$NoLaunch, [string]$DotnetPath = 'dotnet')
$ErrorActionPreference = 'Stop'
$projectRoot = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$publishDir = Join-Path $projectRoot 'publish'
$installDir = Join-Path $env:LOCALAPPDATA 'Programs\Studio13\LaunchkeyPlayer'
$exe = Join-Path $installDir 'LaunchkeyPlayer.exe'
& (Join-Path $PSScriptRoot 'fetch-assets.ps1')
& (Join-Path $PSScriptRoot 'fetch-midi-sdk.ps1')
$sdkVersion = & $DotnetPath --version
if ($LASTEXITCODE -ne 0 -or [int]($sdkVersion.Split('.')[0]) -lt 10) { throw 'Building requires .NET SDK 10 or later; supply -DotnetPath if needed.' }
& $DotnetPath publish (Join-Path $projectRoot 'src\LaunchkeyPlayer\LaunchkeyPlayer.csproj') -c Release -r win-x64 --self-contained true -o $publishDir --nologo
if ($LASTEXITCODE -ne 0) { throw 'Publish failed' }
$running = Get-Process LaunchkeyPlayer -ErrorAction SilentlyContinue
if ($running) { throw 'Exit Launchkey Player from its tray menu before installing an update.' }
New-Item -ItemType Directory -Force $installDir | Out-Null
Copy-Item -Path (Join-Path $publishDir '*') -Destination $installDir -Recurse -Force
$programsDir = [Environment]::GetFolderPath('Programs')
$shortcutPath = Join-Path $programsDir 'Launchkey Player.lnk'
$wsh = New-Object -ComObject WScript.Shell
$shortcut = $wsh.CreateShortcut($shortcutPath)
$shortcut.TargetPath = $exe
$shortcut.WorkingDirectory = $installDir
$shortcut.Description = 'Play your Launchkey through the Model 12'
$shortcut.Save()
# Packaged hosts can virtualize direct HKCU writes, making startup appear enabled
# to the installer while Explorer cannot see it. Use Windows' registry provider
# against this user's explicit SID, then verify the same external registry view.
$userSid = [System.Security.Principal.WindowsIdentity]::GetCurrent().User.Value
$runSubKey = "$userSid\Software\Microsoft\Windows\CurrentVersion\Run"
$registryArgs = @{ hDefKey = [uint32]2147483651; sSubKeyName = $runSubKey }
$created = Invoke-CimMethod -Namespace root/default -ClassName StdRegProv -MethodName CreateKey -Arguments $registryArgs
if ($created.ReturnValue -ne 0) { throw "Cannot open Windows startup key: $($created.ReturnValue)" }
$startupCommand = '"' + $exe + '" --tray'
$valueArgs = $registryArgs + @{ sValueName = 'Studio13 Launchkey Player' }
$written = Invoke-CimMethod -Namespace root/default -ClassName StdRegProv -MethodName SetStringValue -Arguments ($valueArgs + @{ sValue = $startupCommand })
if ($written.ReturnValue -ne 0) { throw "Cannot register Windows startup: $($written.ReturnValue)" }
$verified = Invoke-CimMethod -Namespace root/default -ClassName StdRegProv -MethodName GetStringValue -Arguments $valueArgs
if ($verified.ReturnValue -ne 0 -or $verified.sValue -cne $startupCommand) { throw 'Windows startup registration did not verify.' }
Write-Output "Installed: $exe"
Write-Output "Start menu: $shortcutPath"
Write-Output 'Enabled at user sign-in; no administrator rights or driver changes.'
if (!$NoLaunch) { Start-Process -FilePath $exe -WindowStyle Hidden }
