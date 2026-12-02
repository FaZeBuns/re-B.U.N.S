<p align="center">
  <img src="assets/Logo.png" alt="re-B.U.N.S Logo" width="210" />
</p>

<h1 align="center">re-B.U.N.S</h1>
<p align="center">
  <strong>Native Windows &amp; macOS Keyboard &amp; Mouse → Xbox &amp; PlayStation Controller Remapper for GTA 6</strong>
</p>

<p align="center">
  <a href="https://github.com/OGShotz/re-B.U.N.S/releases/latest">
    <img src="assets/download-windows.svg" alt="Download for Windows" width="410" />
  </a>
  &nbsp;&nbsp;
  <a href="https://github.com/OGShotz/re-B.U.N.S/releases/tag/v1.7.2.0-mac">
    <img src="assets/download-mac-v2.svg" alt="Download for macOS" width="410" />
  </a>
</p>

<p align="center">
  <a href="https://github.com/OGShotz/re-B.U.N.S/releases/latest">
    <img src="https://img.shields.io/badge/Windows-re--BUNS.exe-00a2ed?logo=windows&style=for-the-badge" alt="Windows Download" />
  </a>
  &nbsp;
  <a href="https://github.com/OGShotz/re-B.U.N.S/releases/tag/v1.7.2.0-mac">
    <img src="https://img.shields.io/badge/macOS-re--B.U.N.S--macOS.dmg-3ddc97?logo=apple&style=for-the-badge" alt="macOS Download" />
  </a>
  &nbsp;
  <img src="https://img.shields.io/badge/License-MIT-green?style=for-the-badge" alt="MIT License" />
</p>

---

**re-B.U.N.S** is a high-performance, native (C# / .NET 8, zero Electron bloat) keyboard and mouse to virtual **Xbox (Series X|S / One / 360)** & **PlayStation (PS5 / PS4)** controller remapper designed specifically for **GTA 6**. Available natively for both **Windows 10/11** and **macOS** (Apple Silicon M-series & Intel).

---

## 🚀 Downloads & Quick Start

### 🪟 Windows Setup (3 Steps)
1. Download **[`re-BUNS.exe`](https://github.com/OGShotz/re-B.U.N.S/releases/latest)** (via the Windows button above).
2. Double-click **`re-BUNS.exe`** (single standalone file — if ViGEmBus driver is needed, it installs automatically with 1 click).
3. Pick your language, choose your GTA 6 Control Scheme preset, toggle **Xbox** or **PlayStation** anytime, and click **`▶ START VIRTUAL PAD`**.

### 🍏 macOS Setup (3 Steps)
1. Download **[`re-B.U.N.S-macOS.dmg`](https://github.com/OGShotz/re-B.U.N.S/releases/tag/v1.7.2.0-mac)** (via the macOS button above).
2. Open the DMG (`-intel` for Intel Macs) and drag **`re-B.U.N.S.app`** into your **`/Applications`** folder.
3. Open **System Settings → Privacy & Security → Accessibility** and enable **`re-B.U.N.S`**.
4. Click **`▶ START VIRTUAL PAD`**, then launch your game or click **`🌐 Launch Cloud`**!

---

## ✨ Features

- **Xbox (Series X|S / One / 360) & PlayStation (PS5 / PS4) Support**:
  - Switch seamlessly between **Xbox** and **PlayStation** controller layouts with 1 click.
  - Works natively with **Xbox Cloud Gaming (`play.xbox.com`)**, **Xbox PC App**, **PlayStation Remote Play (PS5 & PS4)**, **Steam**, and **GeForce NOW**.
  - UI dynamically updates all GTA 6 schematic prompts and glyphs (`A/B/X/Y/LB/RB` ↔ `✕/○/□/△/L1/R1/L2/R2`).
- **Per-Scenario Controls (On Foot, Vehicles, Melee, Aiming)**:
  - Configure completely separate keyboard & mouse inputs for **On Foot**, **Land / Water Vehicles**, **Melee**, **Aiming**, **Aircraft**, and **Bicycle**.
  - Switch scenarios live in-game anytime with **`F1`**–**`F4`**.
- **Smooth, Zero-Lag Mouse Engine**:
  - Automatic cursor centering so aiming never clips or freezes at monitor edges.
  - Polling-rate-independent exponential velocity filter (`125Hz–1000Hz` mice) with configurable X/Y Sensitivity, Anti-Deadzone %, Response Curve, Smoothing, and Y-Axis Invert.
- **Multi-Language Support**:
  - Built-in language picker on first launch and top-bar dropdown supporting 10 languages (English, Greek, Spanish, French, German, Portuguese, Italian, Russian, Japanese, Simplified Chinese), with full international Windows locale compatibility.
- **GTA 6 Control Scheme UI & 4 Built-In Presets**:
  1. **`1 / 4  ·  ★ re-B.U.N.S`** — Custom GTA 6 keyboard & mouse preset (`WASD` Move, `Mouse` Look, `L-Shift` Run, `Space` Jump, `Q/Tab` Holster/Loadout/Cover, `E` Action/Cover, `R` Reload/Melee, `F/Wheel` Vehicle/Interact, `L-Ctrl/C` Crouch/Look Behind, `Arrows + B/N/Z/T` D-Pad).
  2. **`2 / 4  ·  Default`** — Matches GTA 6's in-game `1/3 Default` control scheme.
  3. **`3 / 4  ·  Classic`** — Matches GTA 6's in-game `2/3 Classic` control scheme.
  4. **`4 / 4  ·  Left-Handed`** — Matches GTA 6's in-game `3/3 Left-Handed` control scheme.
- **Tap vs. Hold (`◎`) & Double-Tap Support**:
  - Supports **1:1 Tap & Hold**, **Single Tap**, **Long Hold (`◎` 650ms auto-hold)**, and **Double-Tap** activators for multi-function GTA 6 controller buttons.
- **Automatic GitHub Updates**:
  - Checks public GitHub Releases anonymously (no GitHub login required) and offers a 1-click update popup when a new version is published.

---

## 🆕 New Since v1.6.7.1

### 🚗 Automatic On Foot / Vehicles Detection (picture based, experimental)
- A small neural network (MobileNetV3, trained on thousands of real GTA 6 gameplay screenshots) looks at the game picture about 5 times a second and switches between **On Foot** and **Land / Water Vehicles** by itself — no more pressing `F1` / `F2` every time you get in or out of a car.
- **F-key trigger:** right after you press **`F`** (Enter / Exit Vehicle) it decides within about a second; the rest of the time it only switches on a long, near-certain run, so cutscenes, menus and walking past parked cars don't flip it.
- 95% correct per screenshot on gameplay it never saw during training. Scenario hotkeys still work alongside it and always win.
- **Training sample recorder:** saves one screenshot a second into a folder named after the current scenario (skipping scenario changes and getting in / out), so you can record more play and retrain the model on your own setup.

### 🏷️ Button Prompt Overlay (Windows)
- Shows **your keyboard / mouse key** right on top of GTA 6's on-screen controller prompts (`A`, `✕`, `LB`, D-pad, `L3/R3`, stick prompts…), drawn as real key / mouse icons.
- Reads the game window directly (Windows Graphics Capture) and labels follow moving prompts smoothly; works on bright surfaces (ATM screens, shop menus) and 1080p streams.
- Built-in icons for **both Xbox and PlayStation 5** prompts (`A/B/X/Y` and `✕/○/□/△`, bumpers, triggers, sticks, D-pad, View/Menu and Touchpad/Options).
- **Teach hotkey (`F9`)** captures a new prompt icon the overlay doesn't know yet.
- Visible in **Discord / OBS** screen shares while it reads the game window. All overlay settings live on their own **OVERLAY** tab.

### 🔫 Weapon Wheel Slot Keys
- Press **`1`–`8`** (remappable) to pick a Loadout wheel slot: re-B.U.N.S holds the wheel button and points the look stick at the slot (1 = top, then clockwise), then releases.
- The stick only moves once the wheel is open, so the camera no longer jerks; the hold time is adjustable.

### 🕹️ Stick Hold & Flicks
- **Stick hold (`Mouse 4`):** while held, the mouse moves the stick like your thumb and it stays put — for hotwiring (hold and move down) and the key cloner (hold and circle).
- **Flick carry:** fast mouse flicks turn all the way instead of being cut short.

### ⚙️ Remappable Hotkeys & Cleanup
- Scenario (`F1`–`F4`), lock (`` ` `` / Windows key), emergency stop (`Ctrl + Alt + Backspace`), teach and stick-hold keys are all remappable from the hotkeys panel.
- Old, unreliable auto-switch methods (minimap / wanted-level reading, F toggle) and unused settings were removed — only the picture detector and your hotkeys switch scenarios now.

### 🍏 macOS (experimental, untested on a real Mac)
The macOS app gets all of the new features under the **🧪 Experimental** button: scenario hotkeys (`F1`–`F4`, hold `fn`), the picture-based On Foot / Vehicles detector with the F-key trigger, the training sample recorder, the weapon wheel slot keys, stick hold and flick carry, and the button prompt overlay with the same keyboard / mouse icons and icon matching as Windows (official OpenCvSharp macOS runtime, click-through window above fullscreen apps), including teaching new icons with `F9`. The detector and overlay need the **Screen Recording** permission.

| Feature | Windows | macOS |
| :--- | :---: | :---: |
| Scenario hotkeys `F1`–`F4` | ✅ | 🧪 |
| Picture-based On Foot / Vehicles detector + F-key trigger | ✅ | 🧪 |
| Training sample recorder | ✅ | 🧪 |
| Weapon wheel slot keys | ✅ | 🧪 |
| Button prompt overlay (keyboard / mouse icons) | ✅ | 🧪 |
| Teach new prompt icons (`F9`) | ✅ | 🧪 |
| Auto-switch to Aiming while holding right-click | ✅ | 🧪 |
| Stick hold (`Mouse 4`) / flick carry | ✅ | 🧪 |

🧪 = experimental: builds and passes the automated macOS self-test, not yet tested by a player on a Mac.

---

## ⌨️ Global Hotkeys

| Platform | Hotkey | Action |
| :--- | :--- | :--- |
| **Windows** | **`Windows Key`** or **`` ` ``** | **Pause / Play Virtual Pad** (locks/unlocks cursor without opening Start menu or unfocusing `play.xbox.com`) |
| **macOS** | **`⌘ Command`** or **`` ` ``** | **Pause / Play Virtual Pad** (unlocks cursor to manage macOS apps/tabs) |
| **Both** | **`F1` / `F2` / `F3` / `F4`** | **Switch Scenario** (`On Foot` / `Vehicles` / `Melee` / `Aiming`; hold `fn` on Mac) |
| **Both** | **`1`–`8`** | **Weapon wheel slot** (when Weapon wheel slot keys is on) |
| **Both** | **`F9`** | **Teach** a new button-prompt icon to the overlay |
| **Both** | **`Mouse 4`** | **Stick hold** (hotwiring / key cloner) |
| **Windows** | **`Ctrl + Alt + Backspace`** or **`Ctrl + Alt + Delete`** | **Emergency Stop** (disconnects the virtual controller immediately) |
| **macOS** | **`Control + Option + Delete`** | **Emergency Stop** (disconnects the virtual controller immediately) |

---

## 🛠️ Building from Source

Requires the [.NET 8.0 SDK](https://dotnet.microsoft.com/download/dotnet/8.0):

### Windows
```powershell
dotnet build re-B.U.N.S/re-B.U.N.S.csproj -c Release
```

### macOS
```bash
dotnet build re-B.U.N.S.Mac/re-B.U.N.S.Mac.csproj -c Release
```

### Run Self-Test
```bash
dotnet run --project re-B.U.N.S.Mac/re-B.U.N.S.Mac.csproj -- --self-test
```

---

## 📄 License

Licensed under the [MIT License](LICENSE).
