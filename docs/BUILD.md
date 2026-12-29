# 本地构建

## 基础版本

在仓库根目录执行。已用 Node.js 24、PowerShell 7 和 Windows x64 测试。

```powershell
node build.cjs
node --test tests/*.test.cjs
.\desktop\build.ps1 -Stage
.\tests\test-pet.ps1
```

- 第一条命令生成独立的 `时笺办公提醒.html`。网页源文件位于 `src/`。
- 桌面版使用 .NET Framework 4.8 的 64 位 C# 编译器、Windows 系统元数据和 UI Automation 类型库。首次构建会从 NuGet 获取 Microsoft.Web.WebView2 1.0.3124.44 并校验 SHA-256。离线时可提前把该版本原始包放到 `desktop/lib/WebView2.nupkg`。
- `-Stage` 将程序写到 `desktop/release/`。根目录生成桌面合集和独立桌宠两个 ZIP。压缩包只收入构建脚本列出的程序、必要 DLL 和说明文件。
- 桌宠测试需要交互式 Windows 桌面。测试使用独立数据目录和模拟消息。应用联动中的标签页识别依赖浏览器和 Windows 提供的辅助功能信息。
- 更新到新版前请退出托盘中的两个程序，并保留原来的「本地数据」目录。不要把两个安装目录的数据混在一起。

## 可选模型

轻量文字识别需要对应语言的 Windows OCR 支持。聊天和视觉服务可在本机启动 Ollama 或 LM Studio 后，从小铃里选择并连接，默认端口分别为 11434 和 1234。

如需内置视觉推理，按 `desktop/PetVision.cs` 中的文件名和长度配置程序旁的 `vision/`。其中需要 Windows 版 llama.cpp 的 `runtime/llama-server.exe` 和配套 DLL，以及匹配的 Qwen3-VL 4B 量化模型和视觉投影文件。只选择你有权使用的模型，遵守其许可。

## 本机语音开发

公开构建不依赖语音文件。要启用语音，请自行安装 VoiceStudio 及 OmniVoice，并准备已获许可的参考音频。本地接入按 VoiceStudio 0.6.3 的目录结构实现，其他版本可能需要调整。

1. 将环境变量 `VOICESTUDIO_HOME` 设为 VoiceStudio 安装目录。Python 运行环境应位于 `%APPDATA%\VoiceStudio\runtime\project\.venv`，OmniVoice 权重应已缓存在 `%LOCALAPPDATA%\OmniVoice\hf_cache`。合成使用 NVIDIA CUDA，显存不足时保留文字互动。
2. 在 `desktop/voice-profile/` 放入 `dialogue.wav` 和对应的 UTF-8 文本 `reference.txt`。可选的 `alarm.wav` 用于铃声后的补充提醒。
3. 按 `desktop/build-voice.ps1` 的文件列表在 `desktop/voice-deps/` 准备 NAudio 1.10.0、sherpa-onnx 1.13.5、配套 Windows x64 运行库、Silero VAD、SenseVoiceSmall 的模型与词表，并保留许可说明。
4. 运行 `.\desktop\build.ps1 -Stage -WithVoice`。本机测试可运行 `.\desktop\release\voice\PetVoiceHost.exe --check 100`。双向语音还需要内置视觉组件。

请勿将语音包、模型、个人数据或整个运行目录提交到 Git。发布新版本时仅使用上面的基础构建产物。
