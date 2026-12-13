# 在 Windows 上构建声屿

面向 Windows x64，使用 PowerShell 7、支持 .NET 8 的 SDK 和 Windows 自带的 `curl.exe`。开发时需要 SDK，下载便携版的用户无需安装 SDK 或 Python。

## 从干净的仓库开始

```powershell
git clone https://github.com/TiChuXiXi/shengyu.git
cd shengyu
./build.ps1
```

构建脚本会运行 [prepare.ps1](../prepare.ps1)，校验依赖并生成 `dist/声屿/声屿.exe` 和便携 ZIP。在已有的发布目录上重新构建之前，请先从托盘退出该目录中的声屿。只需构建测试时，运行 `./prepare.ps1` 即可准备模型和绑定。

### 首次构建下载什么

| 内容 | 来源与校验 |
| --- | --- |
| 中英双语识别模型 | 从 [v1.1.1 便携包](https://github.com/TiChuXiXi/shengyu/releases/download/v1.1.1/Shengyu-v1.1.1-win-x64.zip) 只读取 `model/` 中的四个文件。脚本不会运行压缩包中的程序。 |
| C# 绑定 | 从 [sherpa-onnx 2.0.4](https://www.nuget.org/packages/org.k2fsa.sherpa.onnx/2.0.4) 提取 `lib/net8.0/sherpa-onnx.dll`。项目单独引用 Windows x64 运行库。 |
| 其他依赖 | .NET 通过 NuGet 还原 WPF 运行时、NAudio 和原生推理库。 |

下载脚本对两个压缩包和提取的文件逐一核对 SHA-256。已验证的本地文件会复用。如果同名文件的校验值不同，脚本会停止，避免覆盖本地文件。已下载对应压缩包时，可显式传入路径。

```powershell
./prepare.ps1 -ModelArchive 'D:\Downloads\Shengyu-v1.1.1-win-x64.zip' -BindingArchive 'D:\Downloads\org.k2fsa.sherpa.onnx.2.0.4.nupkg'
./build.ps1
```

如果希望从上游独立取得模型，可解开 [sherpa-onnx 的 X-ASR 480 ms 中英标点 INT8 包](https://github.com/k2-fsa/sherpa-onnx/releases/download/asr-models/sherpa-onnx-x-asr-480ms-streaming-zipformer-transducer-zh-en-punct-int8-2026-06-05.tar.bz2)，把其中的 `encoder.int8.onnx`、`decoder.onnx`、`joiner.int8.onnx`、`tokens.txt` 放入项目根目录的 `model` 文件夹。上游压缩包的 SHA-256 为 `FA5F63D618E5A01526E275A358BB7772E403F84808A4769FBA52CFFD8160BF74`。

## 测试

```powershell
dotnet build tests/Verify.csproj -c Release
$verify = 'tests/bin/Release/net8.0-windows/win-x64/Verify.exe'
& $verify --terms
```

`--terms` 在内存中验证组合键匹配和专名纠正，逐个切分词语，确保写出的文字始终是最终结果的前缀。下面是按需运行的其他测试。

| 命令 | 条件与影响 |
| --- | --- |
| `./tests/RunSpeechCases.ps1` | 需要本机安装 David、Zira、Huihui 三种 Windows 语音。生成并识别 19 段样例，不会播放声音。 |
| `& $verify tests/audio/0.wav tests/audio/1.wav tests/audio/2.wav tests/audio/3.wav` | 使用随上游模型提供的样本，随后短暂启用默认麦克风验证采集与释放。 |
| `& $verify --desktop tests/audio/0.wav` | 在交互式桌面打开临时文本框，验证增量输入与变更焦点保护。需先创建 `.build` 目录。 |
| `& $verify --view-terms` | 需要交互式桌面和默认配置，输出设置界面截图。需先创建 `.build` 目录。 |
| `& $verify --ui` | 用默认快捷键测试试音流程，短暂打开麦克风。测试前关闭其他声屿进程。 |
| `& $verify --published <进程号>` | 对运行中的发布版发送默认快捷键，检查随行声波和焦点。 |
| `& $verify --settings <进程号>` | **限独立测试账户和默认配置。** 会临时更改并恢复快捷键、标点和个人词典。 |

## 代码导览

- [Program.cs](../src/Program.cs) 负责单实例、系统托盘、听写会话与输入目标检查。
- [Desktop.cs](../src/Desktop.cs) 处理键鼠组合、按键释放、焦点检查与 Unicode 输出。
- [Speech.cs](../src/Speech.cs) 以 16 kHz 单声道采集音频，送入本地流式识别器，松键后补入静音收尾。
- [Lexicon.cs](../src/Lexicon.cs) 在输出之前匹配完整英文词和用户词典，暂缓写入可能构成专名的尾部。
- [SettingsWindow.xaml](../src/SettingsWindow.xaml) 和 [Tide.cs](../src/Tide.cs) 绘制设置界面与随行声波。[make-icon.ps1](../make-icon.ps1) 可重新生成应用图标。
