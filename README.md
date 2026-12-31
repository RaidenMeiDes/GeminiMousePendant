# Gemini 像素猫娘鼠标挂件 (Gemini Mouse Pendant)

<p align="center">
  <b>简体中文</b> | <a href="README_EN.md">English</a>
</p>

一款致敬《简易指针挂件制作器》风格的 **Windows 原生桌面像素鼠标挂件**：一只 1.3 头身软趴趴被拎起垂吊的异色瞳 **Gemini 像素猫娘**，通过 240Hz 物理绳索挂在你的鼠标指针下方，支持 DWM 硬件垂直同步、全屏避让、打字区自动淡出、屏幕底边软着陆、按住 `Alt` 摸头/甩飞互动与零重启中英双语切换。

## 像素动画与界面预览

![12 帧 40x40 透明像素动画总表](docs/sprites_preview.png)

![Windows 11 Fluent 设置面板](docs/settings_zh.png)

## 核心特性

- **12 帧软趴趴 40×40 真像素动画（6 状态 + 摸头）**
  - 待机晃脚眨眼、左/右移动飘摆、点击开心蹦跶、高速甩动惊慌/眩晕、久置打瞌睡（带像素 `Zzz`）、摸头害羞呼噜；
  - 支持点击/摸头/落地 **Q 弹挤压回弹（Squash & Stretch）** 与柔和呼吸，以及 **静止像素稳角防锯齿**。
- **丝滑物理引擎与硬件同步**
  - 独立高优先级 Win32 渲染线程 + 持久化 `CreateDIBSection` 零拷贝画布 + `DwmFlush` 硬件垂直同步；
  - 240Hz 子步光标插值 + 双向 Verlet 绳索约束 + Catmull-Rom 平滑曲线；
  - 内置 **5 种挂绳样式**（Gemini 像素星链、紫蓝渐变丝带、复古金属链、极简纯色细绳 6 色快切、隐形浮空）与 **4 套物理手感预设**。
- **专为日常办公与多屏打磨的避让与节能**
  - **打字区域自动淡出**：检测到 `I` 型文本输入光标时柔和淡化至 35%，写代码/看文档不挡字；
  - **屏幕边缘软着陆**：鼠标贴近任务栏或底边时猫娘软萌蹲坐不掉出屏幕（支持跨屏无障碍移动）；
  - **全屏自动隐藏**：仅隐藏全屏游戏/视频所在显示器，移至副屏正常显示；
  - **静止智能节能 + 内存瘦身**：停稳后自动零自旋降频省电，常驻工作集仅约 **5~15 MB**。
- **隐藏互动与热替换**
  - **平时 100% 点击穿透**不抢焦；**按住 `Alt`** 钉住挂绳顶端，可轻点/轻蹭猫娘摸头，或左键抓起甩飞；
  - **中英文即时切换**（跟随系统 / 简体中文 / English，托盘与设置面板均可一键热切换）；
  - 支持在 `assets/` 目录替换任意状态的 PNG 序列帧或动画 GIF 并一键热重载。

## 快捷操作

| 操作 | 功能 |
| --- | --- |
| 双击系统托盘图标（或再次双击程序） | 打开 Win11 微调设置面板 |
| `Ctrl + Alt + G`（可在面板修改） | 全局一键显示 / 隐藏挂件 |
| 按住 `Alt` + 轻点 / 来回轻蹭猫娘 | 摸头互动（触发害羞表情与像素爱心） |
| 按住 `Alt` + 左键拖拽甩出 | 抓取并把猫娘甩飞，松开 `Alt` 挂回指针 |

## 环境要求与构建

- **运行环境**：Windows 10 / Windows 11（64 位），[.NET 8 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/8.0)（或下载自包含发布包免装运行时）
- **开发环境**：[.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0)

### 方式 A：构建轻量单文件（约 350 KB，依赖本机 .NET 8 桌面运行时）

```powershell
dotnet publish src\GeminiMousePendant.csproj -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -p:DebugType=None -p:DebugSymbols=false -o dist
```

### 方式 B：构建自包含绿色单文件（适合发布 GitHub Releases，他人无需装 .NET）

```powershell
dotnet publish src\GeminiMousePendant.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:DebugType=None -p:DebugSymbols=false -o dist-portable
```

## 自定义像素素材

在可执行文件同级的 `assets/` 目录中放置以下命名的透明 PNG（支持多帧 `_1.png`, `_2.png`...）或动画 GIF（如 `idle.gif`），然后在托盘或设置面板点击 **「热重载素材」** 即可即时生效：

- `idle_1.png` ~ `idle_3.png`（或 `idle.gif`）：待机与眨眼
- `move_left_1.png` / `move_right_1.png`：左 / 右移动
- `click_1.png` ~ `click_2.png`：鼠标点击反应
- `fling_1.png` ~ `fling_2.png`：高速甩动惊慌 / 眩晕
- `sleep_1.png` ~ `sleep_2.png`：久置打瞌睡
- `pet_1.png`：摸头害羞反应
- `app.ico`：应用与系统托盘图标

## 开源协议

基于 [MIT License](LICENSE) 开源。
