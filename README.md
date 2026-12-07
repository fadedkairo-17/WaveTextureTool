<p align="center">
  <img src="assets/icon.png" width="96" alt="WaveTextureTool icon">
</p>

<h1 align="center">WaveTextureTool</h1>

<p align="center">Fix, combine and polish Minecraft texture packs, with a sunny-beach day mode and a moonlit night mode.</p>

<p align="center">
  <img src="assets/screenshot-day.png" width="49%" alt="Day theme">
  <img src="assets/screenshot-night.png" width="49%" alt="Night theme">
</p>

## Download

Grab `WaveTextureTool.exe` from the [Releases](../../releases) page and run it. There's nothing to install. It runs on Windows 10 and 11.

> Windows SmartScreen may warn you the first time because the app isn't code-signed. Click **More info**, then **Run anyway**.

## How to use

- **Drag a pack `.zip` onto the window** (or onto the `.exe`) to Auto-Fix it.
- Or click a tool card and pick one or more packs.
- Fixed packs are saved next to the original as `YourPack_fixed.zip`. **Your original file is never changed.**
- Switch between **Day** and **Night** with the toggle in the top-right corner or `Ctrl+T`. Your choice is remembered.

## Tools

| Tool | What it does |
| --- | --- |
| ✨ **Auto-Fix Everything** | Runs all the safe fixes below in one click. |
| 📦 **Unwrap Extra Folder** | Fixes zips with an extra folder inside, the most common reason a pack doesn't show up in Minecraft. |
| 🍎 **Fix Eating & Items** | Fixes stretched or purple item icons, broken eating particles, animated food without `.mcmeta`, and old `items/` paths in item models. |
| 🧱 **Fix Texture Glitches** | Fixes squished animation strips, renamed JPGs posing as PNGs, odd color formats, broken or orphaned `.mcmeta` files, non-square block/item textures, and corrupt images. |
| 🔀 **Combine Packs** | Merges several packs. You choose the priority order. Language, `sounds.json`, atlas and font files are merged instead of overwritten. |
| 🔢 **Change Version** | Sets `pack_format` for any Minecraft release from 1.6.1 to 26.3, with an optional multi-version range. |
| ✏️ **Edit Description** | Changes the menu text, with `&a`-style color codes. |
| 🖼️ **Set Pack Icon** | Turns any image into `pack.png` (128×128), keeping pixel art crisp. |
| 🩺 **Health Check** | Lists every problem found without changing anything. |
| 🧹 **Clean Up Files** | Removes `__MACOSX`, `.DS_Store` and `Thumbs.db`, and fixes capital letters and spaces in file names. |
| 🔍 **Resize Textures** | Upscales 2×/4× or downscales with nearest-neighbor scaling. |
| 📁 **Folder to Pack** | Turns an unzipped pack folder into an auto-fixed `.zip`. |

Auto-Fix also repairs broken `pack.mcmeta` JSON (stray commas, comments, hidden BOM, curly quotes). For packs marked 1.13+, it renames old 1.12 `blocks/`/`items/` folders to `block/`/`item/`.

## Build it yourself

Everything compiles with the C# compiler that ships with Windows, so you don't need Visual Studio:

```powershell
powershell -ExecutionPolicy Bypass -File build.ps1
```

## Credits

Made by [fadedkairo](https://github.com/fadedkairo-17).
