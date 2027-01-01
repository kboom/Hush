# Hush

**Minimal, real-time dictation for Windows.** One floating button shows words as you speak and continuously revises the preview as more speech comes in. Stop to copy the final text. Hush never types or pastes for you.

<img src="docs/hush-demo.gif" alt="Hush shows a transcript as words appear, corrects pear to pier, and confirms that the final text was copied" width="600">

*Demo of the Hush overlay with scripted text. No desktop or microphone recording.*

Dictation runs locally on your NVIDIA GPU with Whisper and CUDA 12. Optional Read Aloud runs locally on the CPU with Kokoro. No cloud speech service, account, or Python required.

## Use it

After setup, open `dist\Hush.exe` or double-click `Hush.cmd` from the repository root. A translucent mic inside a faint ring sits just above the taskbar on the monitor you started on. Click anywhere inside the ring; content underneath remains visible. Hush stays above normal apps without taking focus.

| Action | What Hush does |
|---|---|
| **Click the mic** or press **Ctrl+Alt+D** | Start listening. Provisional words appear above the button. |
| **Click again** or press **Ctrl+Alt+D** | Stop, compute the final transcript, copy it once, and close the preview after a brief confirmation. Paste at your convenience. Hush never pastes or presses Enter. |
| **Select text and press Ctrl+Alt+R** | Read the selection aloud using the local Kokoro voice. Press it again or click the button to stop. |
| **Right-click → Read clipboard** | Explicit fallback for apps that do not expose a selection. First copy the intended text yourself. Hush does not capture your clipboard automatically. |
| **Right-click → Quit Hush** | Close Hush and cancel in-flight capture or playback. |

If the clipboard is busy, the transcript stays visible. Click to retry, or use **Discard uncopied transcript** from the menu. If there is no speech, Hush leaves the clipboard unchanged. Dictation automatically stops at ten minutes. Read Aloud accepts up to 10,000 characters at a time and uses the configured **English** voice; dictation is multilingual. Hush does not record while it is reading aloud. It does not speak unless you explicitly ask.

Read Aloud uses Windows UI Automation and only attempts the foreground app's selected text. It does not read password controls, scan background windows, or simulate Ctrl+C. Apps that do not expose their current selection show a fallback hint. Secure desktops, elevated apps and exclusive-fullscreen windows are not supported. If a shortcut is already taken, Hush reports it; the mouse and **Read clipboard** are still available.

## Setup and diagnostics

Use Windows 11 x64 with an NVIDIA GPU, a compatible driver and [CUDA 12.4.1 or later in the CUDA 12 series](https://developer.nvidia.com/cuda-12-4-1-download-archive), and the [Visual C++ x64 Redistributable](https://learn.microsoft.com/en-us/cpp/windows/latest-supported-vc-redist).
Build from source with the .NET 10 SDK. The published folder contains the .NET runtime; keep the whole folder together.

```powershell
dotnet publish .\src\Hush\Hush.csproj -c Release --self-contained true -p:RestoreLockedMode=true -o dist
```

Place the following files in `%LOCALAPPDATA%\Hush\models`, or set `HUSH_MODEL_DIR` to their folder before launching.

| File in the model folder | Source |
|---|---|
| `ggml-large-v3-turbo.bin` | [Preconverted multilingual Whisper Turbo weights](https://huggingface.co/ggerganov/whisper.cpp/blob/main/ggml-large-v3-turbo.bin). |
| `kokoro-v1.0.onnx` | Download [KokoroSharp's English ONNX model](https://github.com/Lyrcaxis/KokoroSharpBinaries/releases/download/v2.0.0/kokoro.onnx) and save it under this name. The build obtains the `af_heart` voice from NuGet. |

Hush never downloads models itself and does not need cuDNN. `--check` reports whether model files and UI Automation are available; use `--speech-check` to test actual inference.

## Data handling

Hush keeps audio and transcripts in memory, including during final decoding. It does not keep a history or send audio or text over the network. Hush asks Windows not to include its clipboard copies in clipboard history or cloud sync; other apps can still read text on the system clipboard. Diagnostics do not contain selected text or dictated words.

## Verify

Windows CI runs the unit suite with locked packages, reports overall branch coverage, and enforces a 70% branch floor across the interaction controller and preview transcript. It also starts the published executable. Unit tests do not record, play audio, or change the Windows clipboard.

```powershell
dotnet test .\tests\Hush.Tests\Hush.Tests.csproj -p:RestoreLockedMode=true --collect "XPlat Code Coverage"
```

For an interactive Windows smoke check, run the following against the published app. Piping output makes PowerShell wait for the desktop executable.

```powershell
.\dist\Hush.exe --check | Out-Host
.\dist\Hush.exe --window-check | Out-Host
.\dist\Hush.exe --speech-check | Out-Host
```

The window check opens the idle overlay briefly without reserving hotkeys. The speech check synthesizes a fixed phrase on CPU and checks CUDA Whisper's timed preview and final transcript. Neither opens the microphone, plays audible audio, or writes to the clipboard.
For a live check in a disposable editor, dictate a short sentence, paste it, then select it and press Ctrl+Alt+R. Click the mic while it reads to check Stop.

`Interaction.cs` owns one turn at a time. `SpeechAudio.cs` owns the audio devices; `SpeechModels.cs` calls the inference libraries. `SelectedText.cs` isolates accessibility providers in a bounded helper process, and `WindowsDesktop.cs` handles the Windows overlay and clipboard boundaries.

## License

Hush's source is under the [MIT License](LICENSE). Model weights and prebuilt binaries are not distributed in this repository. See [Third-party licenses](THIRD-PARTY-NOTICES.md) for what the build uses and what must be checked before redistributing it.
