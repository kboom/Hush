# Third-party licenses

Hush's own code is [MIT licensed](LICENSE). The source repository references but does not vendor the packages or model below. They keep their own licenses.

| Component | Upstream license |
|---|---|
| [Whisper.net and its CUDA 12 packages](https://github.com/sandrohanea/whisper.net/blob/eb7fdccbe5cfd3ad2102f7360aed8621c0ea4902/LICENSE) 1.9.6, including [Whisper.cpp](https://github.com/ggml-org/whisper.cpp/blob/96ec4d9823e9d0211944172da35f9f29134af990/LICENSE) | MIT |
| [NAudio.WinMM and NAudio.Core](https://github.com/naudio/NAudio/blob/b5d5ff83fd378f046398891fe5cd99426ce44732/license.txt) 2.2.1 | MIT; see the component attributions below |
| [Microsoft.Extensions.AI.Abstractions](https://github.com/dotnet/extensions/tree/ec513f282588f3913b27da41b51bca01c333b3a7) 11.1.0 | MIT |
| [.NET Runtime](https://github.com/dotnet/runtime) and [WPF](https://github.com/dotnet/wpf) | MIT; see also the runtime packs' third-party notices |
| [Coverlet](https://github.com/coverlet-coverage/coverlet), [Microsoft test platform](https://github.com/microsoft/vstest), and [Json.NET](https://github.com/JamesNK/Newtonsoft.Json) | MIT; test-only |
| [xUnit](https://github.com/xunit/xunit) and its test tooling | Apache-2.0; test-only |

The complete resolved package versions are in the [app lockfile](src/Hush/packages.lock.json) and [test lockfile](tests/Hush.Tests/packages.lock.json).

Whisper.cpp's [CPU](https://github.com/ggml-org/whisper.cpp/blob/96ec4d9823e9d0211944172da35f9f29134af990/ggml/src/ggml-cpu/ops.cpp#L6082) and [CUDA](https://github.com/ggml-org/whisper.cpp/blob/96ec4d9823e9d0211944172da35f9f29134af990/ggml/src/ggml-cuda/rope.cu#L21) rotary embedding implementations include MIT-licensed code, copyright (c) 2023 Jeffrey Quesnelle and Bowen Peng.

NAudio.Core includes the [Cockos WDL resampler](https://github.com/naudio/NAudio/blob/b5d5ff83fd378f046398891fe5cd99426ce44732/NAudio.Core/Dsp/WdlResampler.cs), copyright (c) 2005 and later Cockos Incorporated, and [Stephan M. Bernsee's pitch shifter](https://github.com/naudio/NAudio/blob/b5d5ff83fd378f046398891fe5cd99426ce44732/NAudio.Core/Dsp/SmbPitchShifter.cs), copyright 1999–2006 under the Wide Open License. Its [G.722 codec](https://github.com/naudio/NAudio/blob/b5d5ff83fd378f046398891fe5cd99426ce44732/NAudio.Core/Codecs/G722Codec.cs) acknowledges Steve Underwood and Carnegie Mellon University (Chengxiang Lu and Alex Hauptmann); see the [original permissions](https://github.com/sippy/libg722/blob/8045767af59a6721436ba1fd066960ede38178eb/LICENSE).

| Model (not bundled) | Upstream license |
|---|---|
| [OpenAI Whisper large-v3-turbo](https://huggingface.co/openai/whisper-large-v3-turbo), [converted to GGML](https://huggingface.co/ggerganov/whisper.cpp/blob/98aa99a0a9db05ae2342309f5096248665f7cba3/README.md) | MIT |

## Redistributing binaries

The Windows MSI includes the upstream licenses and notices in `licenses`. The MSI build copies the original files from `installer\licenses` and from the resolved .NET and Windows Desktop runtime packs. It obtains WPF's third-party notices from the exact source commit recorded in the Windows Desktop pack. When updating a locked package, refresh its bundled notices before approving a release.

A local `dist` build does not collect these notices. If redistributing a portable build, include the original notices for its exact payload; this inventory does not replace them.

Users install the NVIDIA driver, CUDA Toolkit, and Visual C++ Redistributable separately. The Windows Desktop pack includes its own [app-local WPF redistributables](https://github.com/dotnet/wpf/blob/main/Documentation/redistributables.md), which Hush ships unchanged as part of that pack.
