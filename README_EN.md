# Gemini Mouse Pendant

<p align="center">
  <a href="README.md">简体中文</a> | <b>English</b>
</p>

A lightweight native **Windows desktop pixel mouse pendant** built with C# / .NET 8 and Win32 layered rendering. Hang a squishy, limp-dangling heterochromatic **Gemini pixel catgirl** beneath your cursor with 240Hz Verlet rope physics, hardware DWM VSync, smart I-beam auto-fade for reading/typing, soft screen-edge landing, hold-`Alt` petting & flinging, and instant bilingual (English / Chinese) switching.

## Preview

![12-frame 40x40 Pixel Sprites](docs/sprites_preview.png)

![Windows 11 Fluent Settings UI](docs/settings_en.png)

## Features

- **12-Frame 40×40 Crisp Pixel Art (6 States + Petting)**
  - Idle leg kick & blink, move left/right sway, click cheer, fast fling panic/dizzy, idle auto-sleep (with pixel `Zzz`), and blushing pet purr;
  - Procedural **Mochi Squash & Stretch** bounce on clicks/pets/landings, subtle breathing, and **Stable Pixel Angle** deadzone to keep resting pixels razor-sharp.
- **Silky Physics & Hardware VSync**
  - Dedicated high-priority Win32 render thread + persistent `CreateDIBSection` zero-copy backbuffer + `DwmFlush` hardware VSync;
  - 240Hz substepped cursor interpolation + bidirectional Verlet rope solver + smooth Catmull-Rom spline rendering;
  - **5 Rope Styles** (Gemini Star Chain, Gradient Ribbon, Retro Metal Chain, Minimal Solid String with 6 color swatches, Hidden Floating) & **4 Physics Presets**.
- **Desktop-Friendly Smart Rules & Ultra-Low Footprint**
  - **Auto-Fade on Text Cursor**: smoothly fades to 35% opacity over text areas (`IDC_IBEAM` cursor) so code and documents stay readable;
  - **Screen-Edge Soft Landing**: softly sits on the taskbar/bottom screen edge instead of clipping off-screen (multi-monitor friendly);
  - **Multi-Monitor Fullscreen Auto-Hide**: hides only on the monitor running a fullscreen game or video;
  - **Idle Power Saving & Memory Trimming**: drops to zero-spin idle polling when settled, typically using **~5–15 MB** working set RAM.
- **Playful Interactions & Hot-Swappable Assets**
  - **100% click-through** during normal use; **hold `Alt`** to pin the rope anchor, then click/rub to pet her or drag-and-fling;
  - **Instant Language Switching** (Auto / English / 简体中文) via tray menu or Settings with zero restart;
  - Drop custom PNG frame sequences or animated GIFs into `assets/` and click **Reload Assets** anytime.

## Controls

| Action | Behavior |
| --- | --- |
| Double-click tray icon (or relaunch app) | Open Windows 11 Settings window |
| `Ctrl + Alt + G` (customizable) | Global toggle show / hide |
| Hold `Alt` + click or rub catgirl | Pet her (blushing pose + pixel hearts) |
| Hold `Alt` + left-drag & release | Grab and fling her across the screen |

## Requirements & Build

- **Runtime**: Windows 10 / 11 (x64), [.NET 8 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/8.0) (or build self-contained)
- **SDK**: [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0)

### Lightweight single-file build (~350 KB, requires .NET 8 Desktop Runtime)

```powershell
dotnet publish src\GeminiMousePendant.csproj -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -p:DebugType=None -p:DebugSymbols=false -o dist
```

### Self-contained portable build (for GitHub Releases, zero runtime needed)

```powershell
dotnet publish src\GeminiMousePendant.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:DebugType=None -p:DebugSymbols=false -o dist-portable
```

## License

Released under the [MIT License](LICENSE).
