# Hush

**Minimal, real-time dictation for Windows.** One floating button shows words as you speak and continuously revises the preview as more speech comes in. Stop to copy the final text. Hush never types or pastes for you.

<img src="docs/hush-demo.gif" alt="Hush shows a transcript as words appear, corrects pear to pier, and confirms that the final text was copied" width="600">

*Demo of the Hush overlay with scripted text. No desktop or microphone recording.*

Dictation runs locally on your NVIDIA GPU with Whisper and CUDA 12. No cloud speech service, account, or Python required.

## Use it

After setup, open **Hush** from the Start menu if installed, or run `dist\Hush.exe` or `Hush.cmd` if you built from source. A translucent mic inside a faint ring sits just above the taskbar on the monitor you started on. Click anywhere inside the ring; content underneath remains visible. Hush stays above normal apps without taking focus.

| Action | What Hush does |
|---|---|
| **Click the mic** or press **Ctrl+Alt+D** | Start listening. Provisional words appear above the button. |
| **Click again** or press **Ctrl+Alt+D** | Stop, compute the final transcript, copy it once, and close the preview after a brief confirmation. Paste at your convenience. Hush never pastes or presses Enter. |
| **Right-click → Quit Hush** | Close Hush and cancel in-flight dictation. |

If the clipboard is busy, the transcript stays visible. Click to retry, or use **Discard uncopied transcript** from the menu. If there is no speech, Hush leaves the clipboard unchanged. Dictation is multilingual and automatically stops at ten minutes.

If Ctrl+Alt+D is already taken, Hush reports it and you can still click the mic.

## Setup and diagnostics

Use Windows 11 x64 with an NVIDIA GPU, a compatible driver and [CUDA 12.4.1 or later in the CUDA 12 series](https://developer.nvidia.com/cuda-12-4-1-download-archive), and the [Visual C++ x64 Redistributable](https://learn.microsoft.com/en-us/cpp/windows/latest-supported-vc-redist).
Build from source with the .NET 10 SDK. Publish into an empty output folder so files from an earlier build do not carry over. The published folder contains the .NET runtime; keep the whole folder together.

```powershell
dotnet publish .\src\Hush\Hush.csproj -c Release --self-contained true -p:RestoreLockedMode=true -o dist
```

Download the [multilingual Whisper Turbo model](https://huggingface.co/ggerganov/whisper.cpp/blob/main/ggml-large-v3-turbo.bin) as `ggml-large-v3-turbo.bin` and put it in `%LOCALAPPDATA%\Hush\models`, or set `HUSH_MODEL_DIR` to its folder before launching.

Hush never downloads the model itself and does not need cuDNN. `--check` reports whether the model file exists; use `--speech-check` to test actual inference.

## Data handling

Hush keeps audio and transcripts in memory, including during final decoding. It does not keep a history or send audio or text over the network. Hush asks Windows not to include its clipboard copies in clipboard history or cloud sync; other apps can still read text on the system clipboard. Diagnostics do not log dictated words.

## Verify

Windows CI runs the unit suite with locked packages, reports overall branch coverage, and enforces a 70% branch floor across the interaction controller and preview transcript. It also installs, upgrades and uninstalls the MSI on a disposable Windows runner. Unit tests do not record or change the Windows clipboard.

```powershell
dotnet test .\tests\Hush.Tests\Hush.Tests.csproj -p:RestoreLockedMode=true --collect "XPlat Code Coverage"
```

For an interactive Windows smoke check, run the following against the published app. Piping output makes PowerShell wait for the desktop executable.

```powershell
.\dist\Hush.exe --check | Out-Host
.\dist\Hush.exe --window-check | Out-Host
.\dist\Hush.exe --speech-check .\sample.wav "expected words in the sample" | Out-Host
```

The window check opens the idle overlay briefly without reserving hotkeys. The speech check reads a mono 16 kHz, 16-bit PCM WAV file (1–30 seconds) and looks for the expected phrase in both the CUDA Whisper preview and the final transcript. Neither opens the microphone or writes to the clipboard.
For a live check, dictate a short sentence and paste the final transcript into an editor.

`Interaction.cs` owns one turn at a time. `SpeechAudio.cs` captures microphone audio; `SpeechModels.cs` calls Whisper. `WindowsDesktop.cs` handles the Windows overlay and clipboard boundaries.

## Windows installer and upgrades

When available, download `Hush-<version>-win-x64.msi` from [GitHub Releases](https://github.com/kboom/Hush/releases). The MSI is unsigned: Windows may show an unknown-publisher warning, and managed devices may block the install.

By default, the MSI installs for the current user under `%LOCALAPPDATA%\Programs\Hush` and adds a **Hush** Start menu shortcut. To update an MSI installation, quit Hush and run the newer MSI; no uninstall is needed. The update replaces the installed app and keeps the model files. To remove the app, use **Settings → Apps → Installed apps**. The installer does not install the CUDA prerequisites or models, add a startup entry, or launch Hush automatically.

## Build and publish the MSI

From a clean checkout, build with PowerShell 7.4 or newer and the .NET 10 SDK:

```powershell
.\installer\Build-Msi.ps1
```

The MSI goes to `installer\bin\msi` and uses the version in `src\Hush\Hush.csproj`. Keep the WiX package ID fixed so newer MSI versions recognize existing installs. The build downloads WPF's third-party notices from the source commit of the restored runtime pack.

The executable and Start menu shortcut use the [launcher icon](src/Hush/Assets/Hush.ico), rendered from [vector artwork](docs/hush-icon.xaml) at 16, 20, 24, 32, 40, 48, 64, and 256 pixels.

Merging a version into `main` creates a draft on [GitHub Releases](https://github.com/kboom/Hush/releases) without creating a Git tag or publishing an MSI. Later merges with the same version leave that release alone. Use a higher three-part version for each new release.

**Public release is blocked until the payload is cleared for redistribution** (see [Third-party licenses](THIRD-PARTY-NOTICES.md#redistributing-binaries)). Once cleared, set the Actions repository variable `HUSH_REDISTRIBUTION_APPROVED_SHA` to the full commit SHA reviewed for release. After the draft appears, push a matching version tag on that commit on `main`, such as `v0.1.1`. The tag-triggered workflow tests MSI install, upgrade, and uninstall, then attaches the tested MSI to the draft and publishes it. It requires no signing secrets. If a tag-triggered run fails because of approval or a transient error, re-run it after correcting the issue; do not move the tag.

## License

Hush's source is under the [MIT License](LICENSE). The source repository does not include model weights or prebuilt binaries. See [Third-party licenses](THIRD-PARTY-NOTICES.md) for what the build uses and what must be checked before redistributing it.
