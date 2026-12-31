# Gemini 鼠标挂件

<p align="center">
  <b>简体中文</b> | <a href="README_EN.md">English</a>
</p>

前阵子在 B 站刷到 UP 主「普通的线框」的《简易鼠标挂件制作器》，觉得在鼠标下面挂一只晃来晃去的小像素人太好玩了，就顺手用 C# 自己写了一个 **Gemini 像素猫娘** 桌面挂件。

平时她就被拎着垂在鼠标指针下面，跟着你的鼠标乱晃；不抢焦点也不挡点击，闲着无聊还能按住 `Alt` 摸她头或者抓起来甩着玩。

![12 帧像素预览](docs/sprites_preview.png)

![设置界面](docs/settings_zh.png)

## 下载与运行（推荐直接用打包好的版本）

直接去 [**Releases 页面**](https://github.com/RaidenMeiDes/GeminiMousePendant/releases/latest) 下载就行，不需要自己配环境：

- **最省事（推荐）**：下载 **`GeminiMousePendant-v1.0.0-win-x64-standalone.exe`**
  - 单个 `.exe`，内嵌了像素图和运行环境，**不用解压也不用装 .NET，双击直接挂上鼠标**。
- **想自己换图的**：下载 **`GeminiMousePendant-v1.0.0-win-x64-portable.zip`**
  - 绿色免安装压缩包，解压后双击 `GeminiMousePendant.exe` 运行，同目录自带 `assets` 文件夹方便随时替换图片。
- **电脑已经装过 .NET 8 桌面运行时的**：下载 **`GeminiMousePendant-v1.0.0-win-x64-lite.zip`**
  - 只有 300 多 KB，解压即用。

> 支持 Windows 10 / Windows 11（64 位）。如果 Windows Defender 首次弹出「未知发布者」拦截，点「更多信息 → 仍要运行」即可（开源代码都在这个仓库里，也可以自己编译）。

## 怎么玩

- **打开设置**：双击右下角托盘里的猫娘图标（或者直接再双击一次程序）就能打开设置面板，挂件大小、绳子样式（星链 / 渐变丝带 / 金属链 / 纯色细绳 / 隐形浮空）、挂点位置、重力阻尼都可以边拖边看效果。
- **快捷显隐**：默认按 `Ctrl + Alt + G` 一键隐藏或显示（可以在设置里改成自己顺手的键）。
- **按住 `Alt` 逗她玩**：
  - 按住 `Alt` 键时，绳子顶上会自动钉在原地，这时候就能把鼠标移到猫娘身上；
  - 轻点或者来回蹭她会触发害羞眯眼和爱心；
  - 按住左键可以把她拉走再松手甩飞，松开 `Alt` 就又乖乖挂回鼠标了。
- **日常不碍事**：
  - 写文档、写代码光标变成 `I` 字形时会自动淡成半透明，不挡字；
  - 鼠标移到屏幕底边或任务栏附近，她会蹲在边上不掉出屏幕；
  - 全屏打游戏或看视频时自动藏起来（多屏的话只藏全屏那块屏）；
  - 鼠标不动歇着的时候会自动降频省电，挂后台也就几 MB 内存。
- **中英文切换**：右键托盘图标或者在「系统与素材」里可以直接切简体中文 / English，不用重启。

## 自己换图片 / 做别的角色

如果你想挂别的小人，只要在 `.exe` 旁边的 `assets` 文件夹里放对应的透明 PNG（支持 `_1.png`、`_2.png` 多帧）或者直接丢 GIF 进去，再在托盘里点一下「热重载素材」就行：

- `idle_1.png` ~ `idle_3.png`（或 `idle.gif`）：平时待机 & 眨眼
- `move_left_1.png` / `move_right_1.png`：往左/右移
- `click_1.png` ~ `click_2.png`：点鼠标时的反应
- `fling_1.png` ~ `fling_2.png`：甩太快时的惊慌 / 圈圈眼
- `sleep_1.png` ~ `sleep_2.png`：鼠标久不动打瞌睡
- `pet_1.png`：按 `Alt` 摸头时的表情
- `app.ico`：托盘和窗口图标

## 从源码自己编译

如果你有 [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0)，克隆下来一行命令就能编出单文件：

```powershell
# 轻量版（约 350 KB，依赖本机 .NET 8 桌面运行时）
dotnet publish src\GeminiMousePendant.csproj -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -o dist

# 独立绿色版（无需目标电脑装 .NET）
dotnet publish src\GeminiMousePendant.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o dist-portable
```

## License

[MIT](LICENSE)
