# Third-party licenses

Hush's own code is [MIT licensed](LICENSE). The source repository references, but does not vendor, the packages, models, or voice below. They keep their own licenses.

| Component | Upstream license |
|---|---|
| [Whisper.net and its CUDA 12 packages](https://github.com/sandrohanea/whisper.net) 1.9.6, including [Whisper.cpp](https://github.com/ggml-org/whisper.cpp/blob/master/LICENSE) | MIT |
| [KokoroSharp and KokoroSharp.CPU](https://github.com/Lyrcaxis/KokoroSharp) 0.8.5, code only | MIT |
| [ONNX Runtime](https://github.com/microsoft/onnxruntime/blob/v1.22.0/LICENSE) 1.22.0, native and managed packages | MIT; see also its [third-party notices](https://github.com/microsoft/onnxruntime/blob/v1.22.0/ThirdPartyNotices.txt) |
| [NAudio and its component packages](https://github.com/naudio/NAudio) 2.2.1 | MIT |
| [MisakiSharp](https://github.com/Lyrcaxis/MisakiSharp/tree/beb91a9f06ebe5e25e595b5a3c990ee616ad75e5) 2.2.0 | Apache-2.0 declared in NuGet; see the [upstream NOTICE](https://github.com/Lyrcaxis/MisakiSharp/blob/beb91a9f06ebe5e25e595b5a3c990ee616ad75e5/NOTICE) for code and data with other terms |
| [NumSharp](https://github.com/SciSharp/NumSharp/blob/master/LICENSE) 0.30.0 | Apache-2.0 |
| [OpenAL Soft native library](https://www.nuget.org/packages/Silk.NET.OpenAL.Soft.Native/1.23.1), pulled in by KokoroSharp | LGPL-2.0-or-later |
| [.NET Runtime](https://github.com/dotnet/runtime), [WPF](https://github.com/dotnet/wpf), [System.Numerics.Tensors](https://github.com/dotnet/runtime), and [Microsoft.Extensions.AI.Abstractions](https://github.com/dotnet/extensions) | MIT; keep the runtime packs' third-party notices when redistributing |
| [Coverlet](https://github.com/coverlet-coverage/coverlet), [Microsoft test platform](https://github.com/microsoft/vstest), and [Json.NET](https://github.com/JamesNK/Newtonsoft.Json) | MIT; test-only |
| [xUnit](https://github.com/xunit/xunit) and its test tooling | Apache-2.0; test-only |

The complete resolved package versions are in the [app lockfile](src/Hush/packages.lock.json) and [test lockfile](tests/Hush.Tests/packages.lock.json).

| Model or voice | Upstream license |
|---|---|
| [OpenAI Whisper large-v3-turbo](https://huggingface.co/openai/whisper-large-v3-turbo), [converted to GGML](https://huggingface.co/ggerganov/whisper.cpp/blob/98aa99a0a9db05ae2342309f5096248665f7cba3/README.md) | MIT |
| [Kokoro-82M](https://huggingface.co/hexgrad/Kokoro-82M), [converted to ONNX](https://github.com/Lyrcaxis/KokoroSharpBinaries/releases/tag/v2.0.0), and its `af_heart` voice converted to NumPy by KokoroSharp | Apache-2.0; see the [model card's training data attribution](https://huggingface.co/hexgrad/Kokoro-82M#creative-commons-attribution) |

## Redistributing binaries

The local `dist` build is not ready to redistribute. It includes the self-contained .NET/WPF runtime, native libraries, and the Kokoro voice, even though Git does not track those files. This inventory does not replace the original license texts, copyright notices, or vendor terms.

Before sharing a prebuilt zip or installer, preserve the applicable license and notice files. Review the LGPL requirements for `soft_oal.dll` and the [MisakiSharp NOTICE](https://github.com/Lyrcaxis/MisakiSharp/blob/beb91a9f06ebe5e25e595b5a3c990ee616ad75e5/NOTICE), which identifies LGPL- and GPL-derived portions; the package's Apache-2.0 label alone does not settle those obligations.

Users install the NVIDIA driver, CUDA Toolkit, and Visual C++ Redistributable separately. If a future installer includes NVIDIA or Microsoft redistributables, check the exact files and versions against the [CUDA EULA](https://docs.nvidia.com/cuda/archive/12.4.0/eula/index.html) and the [Visual C++ redistribution terms](https://learn.microsoft.com/en-us/cpp/windows/redistributing-visual-cpp-files).
