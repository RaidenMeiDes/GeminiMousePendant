# Gemini Mouse Pendant

<p align="center">
  <a href="README.md">简体中文</a> | <b>English</b>
</p>

A lightweight Windows desktop mouse pendant — hangs a squishy pixel **Gemini catgirl** right under your cursor so she swings around while you work or browse. Completely click-through during normal use, light on memory, and you can hold `Alt` anytime to pet her or fling her across the screen.

![12-frame pixel sprites](docs/sprites_preview.png)

![Settings window](docs/settings_en.png)

## Download & Run (No Setup Needed)

Grab a prebuilt binary from the [**Releases page**](https://github.com/RaidenMeiDes/GeminiMousePendant/releases/latest):

- **Easiest (Recommended)**: **`GeminiMousePendant-v1.1.0-win-x64-standalone.exe`**
  - Single `.exe` with all sprites and runtime bundled inside. Just double-click and go — no unzipping, no .NET install.
- **Want to swap sprites easily**: **`GeminiMousePendant-v1.1.0-win-x64-portable.zip`**
  - Portable green archive (no .NET required) with an external `assets/` folder ready for custom PNGs or GIFs.
- **Already have .NET 8 Desktop Runtime**: **`GeminiMousePendant-v1.1.0-win-x64-lite.zip`**
  - Tiny ~350 KB archive.

> Works on Windows 10 / 11 (64-bit). If SmartScreen warns about an unsigned executable on first run, click *More info → Run anyway* (or build from source below).

## Things You Can Do

- **Tweak everything live**: Double-click the tray icon (or run the app again) to open the Settings window. Resize her, drag the anchor points directly on the preview canvas, pick from 5 rope styles (Star Chain, Gradient Ribbon, Metal Chain, Minimal Solid String, or Hidden Floating), and switch between 4 physics presets.
- **Quick hide/show**: Press `Ctrl + Alt + G` anytime (rebindable in Settings).
- **Hold `Alt` to mess with her**:
  - Holding `Alt` pins the top of the rope in place so your cursor can reach her;
  - Click or rub over her head to pet her (blush + pixel hearts);
  - Grab and drag with left click, then let go to fling her. Release `Alt` and she hooks right back onto your cursor.
- **Stays out of your way**:
  - Gently fades to 35% opacity whenever your cursor turns into an I-beam over text/code;
  - Lands softly on the bottom screen edge / taskbar instead of falling off-screen;
  - Auto-hides on fullscreen games or videos (per-monitor aware);
  - Drops to low-power idle polling when still (usually sits around ~4–12 MB RAM).
- **English / Chinese UI & Update Alerts**: Switch live from the tray menu or Settings with no restart, plus optional silent GitHub update checks with tray notifications.

## Swap In Your Own Sprites

Drop transparent PNGs (numbered `_1.png`, `_2.png`, ...) or animated GIFs into an `assets/` folder next to the `.exe`, then hit **Reload Assets** from the tray:

- `idle_1.png` ~ `idle_3.png` (or `idle.gif`)
- `move_left_1.png` / `move_right_1.png`
- `click_1.png` ~ `click_2.png`
- `fling_1.png` ~ `fling_2.png`
- `sleep_1.png` ~ `sleep_2.png`
- `pet_1.png`
- `app.ico`

## Build From Source

Requires [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0):

```powershell
# Lightweight build (~350 KB, uses installed .NET 8 Desktop Runtime)
dotnet publish src\GeminiMousePendant.csproj -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -o dist

# Standalone self-contained build (zero runtime dependencies)
dotnet publish src\GeminiMousePendant.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o dist-portable
```

## License

[MIT](LICENSE)
