# 时笺 · 办公提醒与桌面伙伴

用一句话定闹钟，把一整天的行程粘贴进来，或者等游戏退出、网页关闭后再提醒。时笺负责日程，小铃负责桌面互动。两个程序可以独立运行，也可以放在一起使用。

**[下载最新版本](https://github.com/xuxi-jinlin/shijian-desktop/releases/latest)**　·　[时笺使用说明](desktop/使用说明.txt)　·　[小铃使用说明](desktop/小铃使用说明.txt)　·　[构建与可选组件](docs/BUILD.md)

| 你想做什么 | 下载 | 打开方式 |
| --- | --- | --- |
| 用 Windows 桌面提醒和桌宠 | [Windows x64 合集](https://github.com/xuxi-jinlin/shijian-desktop/releases/latest/download/Shijian-Windows-x64.zip) | 完整解压到可写目录，打开 `时笺.exe`，在「桌宠」中显示小铃 |
| 只使用桌面伙伴 | [小铃独立版](https://github.com/xuxi-jinlin/shijian-desktop/releases/latest/download/Xiaoling-Windows-x64.zip) | 解压后运行 `小铃.exe`，右键桌宠设置应用联动 |
| 先试一下日程功能 | [单文件网页版](https://github.com/xuxi-jinlin/shijian-desktop/releases/latest/download/Shijian-Web.html) | 下载后用浏览器打开，提醒期间保持页面开启 |

Windows 版面向 Windows 10/11 64 位，需要 .NET Framework 4.8。时笺主程序还需要 Microsoft Edge WebView2 运行时。发布包未做代码签名，可用发行页上的 SHA-256 校验文件核对下载。

## 小铃可以单独运行

![小铃桌宠的主页，包含一起看屏幕、应用连接和互动按钮](docs/companion.png)

- **应用联动**　检测程序启动或退出、文件下载完成、单个浏览器标签页关闭、播放器切歌、任务栏闪烁和电脑状态。
- **消息提示**　检测到已选应用的任务栏闪烁时显示气泡。不会读取聊天记录或代发回复。只有托盘红点的消息可能无法识别。
- **屏幕陪伴**　从「一起看屏幕」选择窗口，可随时暂停或停止。轻量模式识别画面里的文字提示，也可以连接本机的 Ollama 或 LM Studio。
- **桌面互动**　摸摸头、送星星、喝茶、听小曲，或让她小睡。小睡期间仍能收到时笺提醒。

公开版默认使用文字气泡，保留提醒铃声。语音合成、双向语音和本地视觉的接入代码已包含在仓库中。模型权重、语音运行环境、个人录音和克隆音色未随包分发。

## 时笺怎么用

输入「25 分钟后提醒我休息」或「下午三点提醒我开会」。没有确定结束时间时，可以选择要监视的应用或标签页，等它关闭后再提醒。浏览器无法列出标签页时，可改用浏览器提供的共享选择器。

打开「整天行程」，把多件事一起粘贴进去。核对识别结果后再批量添加。

```text
09:00-10:30 撰写项目方案
10:30-11:00 部门例会
11:15 给供应商回电话
下午两点到三点半 拜访客户
17:30 提交日报
```

![整天行程识别示例](docs/schedule.jpg)

## 数据与权限

桌面版把日程、偏好和联动规则保存在程序旁的「本地数据」目录。网页版使用当前浏览器的存储。升级前可从「备份与导入」导出日程。请勿把个人备份、应用配置或包含隐私的截图附在公开 Issue 里。

只有主动选择共享后才会分析画面。选择显示器时，其他窗口和通知也可能进入画面。连接外部本机模型服务后，所选服务会收到相应请求，是否记录或转发由该服务的配置决定。电脑休眠、退出应用或浏览器限制后台计时都可能让提醒延迟。

## 从源码运行

```powershell
node build.cjs
node --test tests/*.test.cjs
.\desktop\build.ps1 -Stage
.\tests\test-pet.ps1
```

网页构建不需要安装 npm 依赖。桌面构建请在 Windows 上运行。更多细节见[构建说明](docs/BUILD.md)。
