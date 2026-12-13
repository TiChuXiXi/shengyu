# 第三方来源与许可

仓库根目录的 MIT 许可证适用于声屿自己的源码。以下组件的版权和许可由各自的上游项目保留。

| 组件 | 用途与来源 | 许可文件 |
| --- | --- | --- |
| [X-ASR-zh-en](https://github.com/Gilgamesh-J/X-ASR) | 中英识别。使用 [sherpa-onnx 导出的 480 ms、INT8、含标点版本](https://github.com/k2-fsa/sherpa-onnx/releases/download/asr-models/sherpa-onnx-x-asr-480ms-streaming-zipformer-transducer-zh-en-punct-int8-2026-06-05.tar.bz2)。模型文件和 `tests/audio` 的四段测试音频来自该上游包。 | [Apache-2.0](X-ASR.txt) |
| [sherpa-onnx](https://github.com/k2-fsa/sherpa-onnx) 2.0.4 | C# 绑定与 Windows x64 推理库 | [Apache-2.0](sherpa-onnx.txt) |
| [ONNX Runtime](https://github.com/microsoft/onnxruntime) | 由 sherpa-onnx 运行时提供的 CPU 推理引擎 | [MIT](ONNXRuntime.txt) · [第三方声明](ONNXRuntime-ThirdParty.txt) |
| [NAudio](https://github.com/naudio/NAudio) 2.2.1 | WASAPI 音频采集与音频格式支持 | [MIT](NAudio.txt) |
| [.NET 8](https://github.com/dotnet/runtime) 与 [WPF](https://github.com/dotnet/wpf) | 自包含 Windows 桌面运行环境 | [MIT](dotnet-LICENSE.TXT) · [第三方声明](dotnet-THIRD-PARTY-NOTICES.TXT) |

宣传片中的两段示例语音由本机 Windows 语音合成生成，听写文字与增量时序来自声屿的实际识别。示例中的便笺和光标是为展示交互而绘制的动画。设置界面来自声屿自身。
