# Launchkey Player

Play a Novation Launchkey Mini through a TASCAM Model 12 without opening a DAW. This Windows tray instrument offers Grand Piano, Electric Piano, Organ, and Warm Pad, synthesized locally from the GeneralUser GS SoundFont.

## Requirements

- Windows 11 x64. The app targets Windows build 26100.
- A Launchkey MIDI input and a Model 12 stereo playback endpoint. The Windows output name must contain `M12` or `Model 12` and the chosen pair, `1/2` or `9/10`.
- Windows MIDI Services with a compatible App SDK runtime. Version 0.1.6 was tested with Release Candidate 4. Microsoft still hosts the RC4 developer package but has withdrawn the RC4 runtime installer. Compatibility with later runtime releases needs verification. [Microsoft RC4 release](https://github.com/microsoft/MIDI/releases/tag/rc-4)
- To build from source, install the .NET 10 SDK and the .NET 8 Windows Desktop runtime for the test project. The published x64 player includes its .NET runtime. [Microsoft .NET downloads](https://dotnet.microsoft.com/download/dotnet)

## Build and test

Run in PowerShell from the repository root. The fetch scripts download the pinned SoundFont and Windows MIDI SDK, then check their SHA-256 hashes. NuGet restores the remaining dependencies.

```powershell
.\tools\fetch-assets.ps1
.\tools\fetch-midi-sdk.ps1
dotnet test .\tests\LaunchkeyPlayer.Tests -c Release
dotnet publish .\src\LaunchkeyPlayer -c Release -r win-x64 --self-contained true -o .\publish
```

Run `publish\LaunchkeyPlayer.exe` from the published folder. Keep the full folder together, including its `assets` directory. To install for your Windows account, exit any running copy from its tray menu and run the following command from the repository root.

```powershell
.\tools\install.ps1
```

The installer publishes to `%LOCALAPPDATA%\Programs\Studio13\LaunchkeyPlayer`, creates a Start menu shortcut, registers tray startup at sign-in, and opens the player. Use `-NoLaunch` to skip opening it or `-DotnetPath` to select a .NET SDK installation.

## Play

1. Connect the Launchkey and Model 12. Open **Launchkey Player** and select the output pair routed to your mixer. The initial selection is **9/10**.
2. Choose an instrument and volume. Click **Test sound** to play three notes through the selected pair. Play a key to check the MIDI input.
3. Close the window to keep playing from the tray. **Pause** releases the MIDI input and audio output. With **Pause while Reason is running** enabled, opening Reason releases them automatically.
4. Right-click the tray icon for **Stop all notes**, **Reconnect**, or **Exit**. **Start with Windows** controls automatic startup.

Settings and diagnostic logs are stored in `%LOCALAPPDATA%\Studio13\LaunchkeyPlayer`. Logs can contain local device identifiers. Inspect them before sharing an excerpt.

## Credits

GeneralUser GS is by S. Christian Collins. MeltySynth renders the SoundFont. NAudio handles shared-mode WASAPI output, and Microsoft Windows MIDI Services supplies MIDI input. Component versions and licenses are listed in [third-party notices](assets/NOTICE.md).
