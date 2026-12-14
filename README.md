![Valkyrie](https://raw.githubusercontent.com/NPBruce/valkyrie/master/web/banner.png)

Valkyrie custom scenario tool for Fantasy Flight Board Games.

- Website: https://npbruce.github.io/valkyrie/
- Information: https://github.com/NPBruce/valkyrie/wiki
- Discord server for community support: https://discord.gg/yrVeSVt

## ValkyrieVO

ValkyrieVO is a fork of Valkyrie that adds offline voice-over to scenario introductions, cutscenes, text overlays, and in-game event dialogs.

### Windows

- **Installer:** Run `ValkyrieVO-Setup.exe`. It installs the game and voice model in `%LOCALAPPDATA%\Programs\ValkyrieVO` for the current Windows user and adds a Start Menu shortcut and an uninstall entry.
- **Portable ZIP:** Extract the complete archive and launch `valkyrievo.exe`. Keep the executable, `valkyrievo_Data`, and the other extracted files together.

The Windows builds are unsigned, so SmartScreen may show **Unknown publisher**.

### Linux x86_64

Extract the complete Linux archive and launch `./valkyrievo` from the extracted directory. The package includes Piper and its voice model for offline English narration. Scenario recordings also play on Linux when available for the selected text and language.

### macOS and Android

- **macOS:** Extract the complete archive and open `valkyrievo.app`. Narration uses the system voice selected in macOS settings.
- **Android:** Install `valkyrievo-android-<version>.apk` from the build artifacts. Generated narration requires Android 5.0 or later and an installed offline text-to-speech voice for the language of the text.

### Voice-over

- Toggle **Voice-over** in **Options** or in the in-game menu. The setting is saved. Voice-over is enabled by default for new configurations and plays independently of the Effects volume.
- On Windows and Linux, English text uses the bundled Piper LibriTTS-R voice model. Other languages use an installed Windows voice matching the text language when available, with the default Windows voice as a fallback.
- Map passages have their own narrator. Cutscenes use **K** by default, **H** for action, and **F** for suspense. Quoted dialogue uses character voices and a slower pace. The game uses punctuation and wording to vary the delivery.
- Event dialogs offer **Replay narration** and **Stop narration**. Scenario recordings take priority over generated narration. This covers audio assets named `.text`, `.uitext`, or `.narration` before the audio extension and cataloged recordings in 14 published scenarios, including *A Strain on Reality* and *Possessed 1.2*. For cataloged tracks, the game matches the recording to the language and text of that screen.
- In *Mansions of Madness*, narration reads the six attribute symbols as Strength, Agility, Observation, Lore, Influence, and Will. Monster spawns and scenario events that explicitly mention a spawn play a short cue through the effects channel.

### Saved audio

Piper generates speech when text appears. The scenario starts without waiting for voice generation, and longer passages can start playing while later phrases are generated.

Generated English clips are saved as WAV files in `%LOCALAPPDATA%\Valkyrie\Narration\libritts-r-v1` on Windows and under the user’s local application data directory on Linux. The same text with the same voice reuses its WAV across sessions. A new combination of text and voice generates a new file.

### Build for Linux x86_64

The GitHub Actions workflow can build Windows, macOS, Linux, Android, and iOS in one run. Select each platform and leave **Create release** disabled to collect artifacts without publishing a release. For local cross-builds on Windows, install the Unity Linux Build Support (Mono) module and make Python 3.8 or later available as `python`. Run the same PowerShell build script with `BUILD_LINUX` set to `true` and the other platform flags set to `false`.

### Build for iOS

Select **Build iOS (unsigned)** to export the Xcode project and compile an unsigned iPhone app in CI. To install on a device or distribute through TestFlight, open the exported project in Xcode and configure signing with your Apple team and bundle identifier.

### Build for Windows

From the repository root, use the existing Unity version specified in `unity\ProjectSettings\ProjectVersion.txt` and the [Valkyrie build prerequisites](https://github.com/NPBruce/valkyrie/wiki/Build-Pipeline-%28Github-Action%29). Run the Windows-only build from PowerShell:

```powershell
$env:BUILD_WINDOWS = 'true'
$env:BUILD_MAC = 'false'
$env:BUILD_LINUX = 'false'
$env:BUILD_ANDROID = 'false'
pwsh -File .\workflowScripts\build.ps1
```

The Windows build bundles Piper and produces `build\ValkyrieVO-Setup.exe`. It also keeps the versioned installer filename used by the GitHub release workflow. The packaging script uses an installed NSIS compiler when available and otherwise downloads and verifies a portable copy.

To package an existing build that already includes the narration files, run:

```powershell
pwsh -File .\workflowScripts\package-windows-installer.ps1 -SourceDirectory .\build\windows
```

Use `-SourceDirectory` to point to a different completed Windows build. The installer excludes local player logs and any copied narration cache.

Speech engine and model sources are listed in the [Piper release](https://github.com/rhasspy/piper/releases/tag/2023.11.14-2) and the [LibriTTS-R voice model card](https://huggingface.co/rhasspy/piper-voices/blob/v1.0.0/en/en_US/libritts_r/medium/MODEL_CARD).

## Purpose of the application
Valkyrie is a community developed scenario builder for the board games Descent Second Edition and Mansions of Madness Second Edition.

- The app can be used to create and play user generated scenarios.
- The app requires to import data from the official Fantasy Flight games Descent Road to Legend or Mansions of Madness apps for Android or Steam or alternatively import data from a zip file.
- Custom scenarios are hosted on GitHub and then downloaded to the user device as a container file.
- Content creators can create scenarios that contain custom content such as new tiles and characters that are not included as default content in Valkyrie. These content packs can be created for Descent 2nd Edition and Mansions of Madness 2nd Edition. Those content packs can later be published on GitHub to be available in Valkyrie automatically. Using this method Valkyrie can be expanded with other games as well as long as they are based on similar systems as Descent 2nd Edition and Mansions of Madness (e.g. a DOOM: The Board Game mod is already available as custom content pack).
