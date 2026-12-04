<p align="center">
  <img src="assets/Logo.png" alt="re-B.U.N.S Logo" width="210" />
</p>

<h1 align="center">re-B.U.N.S</h1>
<p align="center">
  <strong>Native Windows &amp; macOS Keyboard &amp; Mouse → Xbox &amp; PlayStation Controller Remapper for GTA 6</strong>
</p>

<p align="center">
  <a href="https://github.com/FaZeBuns/re-B.U.N.S/releases/latest">
    <img src="assets/download-windows.svg" alt="Download for Windows" width="410" />
  </a>
  &nbsp;&nbsp;
  <a href="https://github.com/FaZeBuns/re-B.U.N.S/releases/tag/v1.9.6-mac">
    <img src="assets/download-mac-v2.svg" alt="Download for macOS" width="410" />
  </a>
</p>

<p align="center">
  <a href="https://github.com/FaZeBuns/re-B.U.N.S/releases/latest">
    <img src="https://img.shields.io/badge/Windows-re--BUNS.exe-00a2ed?logo=windows&style=for-the-badge" alt="Windows Download" />
  </a>
  &nbsp;
  <a href="https://github.com/FaZeBuns/re-B.U.N.S/releases/tag/v1.9.6-mac">
    <img src="https://img.shields.io/badge/macOS-re--B.U.N.S--macOS.dmg-3ddc97?logo=apple&style=for-the-badge" alt="macOS Download" />
  </a>
  &nbsp;
  <img src="https://img.shields.io/badge/License-MIT-green?style=for-the-badge" alt="MIT License" />
</p>

---

**re-B.U.N.S** is a high-performance, native (C# / .NET 8, zero Electron bloat) keyboard and mouse to virtual **Xbox (Series X|S / One / 360)** & **PlayStation (PS5 / PS4)** controller remapper designed specifically for **GTA 6**. Available natively for both **Windows 10/11** and **macOS** (Apple Silicon M-series & Intel).

---

## 📸 Preview & In-Game Showcase

<p align="center">
  <strong>Full Keyboard to Controller Support</strong><br /><br />
  <img src="assets/showcase/1.gif" alt="Full Keyboard to Controller Support" width="760" />
</p>

<br />

<p align="center">
  <strong>Switch Between PlayStation and Xbox Controllers</strong><br /><br />
  <img src="assets/showcase/2.gif" alt="Switch Between PlayStation and Xbox Controllers" width="760" />
</p>

<br />

<p align="center">
  <strong>Keybind Customization for Mouse and Keyboard Keys</strong><br /><br />
  <img src="assets/showcase/3.gif" alt="Keybind Customization for Mouse and Keyboard Keys" width="760" />
</p>

<br />

<p align="center">
  <strong>Curve Editor and Sensitivity Settings</strong><br /><br />
  <img src="assets/showcase/4.gif" alt="Curve Editor and Sensitivity Settings" width="760" />
</p>

---

## 🚀 Downloads & Quick Start

### 🪟 Windows Setup (3 Steps)
1. Download **[`re-BUNS.exe`](https://github.com/FaZeBuns/re-B.U.N.S/releases/latest)** (via the Windows button above).
2. Double-click **`re-BUNS.exe`** (single standalone file — if the ViGEmBus driver is needed, it installs automatically with 1 click).
3. Pick your language, choose your GTA 6 Control Scheme preset, toggle **Xbox** or **PlayStation** anytime, and click **`▶ START VIRTUAL PAD`**.

### 🍏 macOS Setup (3 Steps)
1. Download **[`re-B.U.N.S-macOS.zip`](https://github.com/FaZeBuns/re-B.U.N.S/releases/tag/v1.9.6-mac)** (or `.dmg` via the macOS button above).
2. Extract / open and drag **`re-B.U.N.S.app`** into your **`/Applications`** folder.
3. Open **System Settings → Privacy & Security → Accessibility** and enable **`re-B.U.N.S`**.
4. Click **`▶ START VIRTUAL PAD`**, then launch your game or click **`🌐 Launch Cloud`**!

---

## ✨ Features

### 🎮 Controller Emulation
- **Xbox (Series X|S / One / 360) & PlayStation (PS5 / PS4)** virtual controllers — switch layouts with 1 click.
- Works with **Xbox Cloud Gaming (`play.xbox.com`)**, the **Xbox PC App**, **PlayStation Remote Play (PS5 & PS4 via built-in `chiaki-ng`)**, **Steam**, and **GeForce NOW**.
- The UI shows every GTA 6 prompt with the right glyphs (`A/B/X/Y/LB/RB` ↔ `✕/○/□/△/L1/R1/L2/R2`).
- **4 built-in GTA 6 presets:**
  1. **`1 / 4  ·  ★ re-B.U.N.S`** — custom keyboard & mouse preset (`WASD` Move, `Mouse` Look, `L-Shift` Run, `Space` Jump, `Q/Tab` Holster/Loadout/Cover, `E` Action/Cover, `R` Reload/Melee, `F/Wheel` Vehicle/Interact, `L-Ctrl/C` Crouch/Look Behind, `Arrows + B/N/Z/T` D-Pad).
  2. **`2 / 4  ·  Default`** — matches GTA 6's in-game `1/3 Default` scheme.
  3. **`3 / 4  ·  Classic`** — matches GTA 6's in-game `2/3 Classic` scheme.
  4. **`4 / 4  ·  Left-Handed`** — matches GTA 6's in-game `3/3 Left-Handed` scheme.
- **Tap, Hold (`◎`), Long Hold, and Double-Tap** activators for GTA 6's multi-function buttons.

### 🚗 Scenarios & Automatic Switching
- Separate keyboard & mouse controls for **On Foot**, **Land / Water Vehicles**, **Melee**, **Aiming**, **Aircraft**, and **Bicycle**; a key bound in the current scenario overrides its `"All"` binding.
- Switch scenarios live with **`F1`**–**`F6`** (remappable).
- **Automatic On Foot / Vehicles detection (experimental):** a small local neural network trained on real GTA 6 gameplay looks at the game picture ~5 times a second and switches automatically.
  - Right after you press **`F`** (Enter / Exit Vehicle) it decides within about a second; otherwise it only switches when very confident, so cutscenes, menus, and walking past parked cars don't flip it.
  - **Menus use On Foot controls:** pause menu, map, settings, phone, and Xbox guide automatically switch to On Foot, then restore your previous controls when closed.
- Optional **auto-switch to Aiming while holding right-click** (On Foot only).

### 🖱️ Mouse Aiming
- **Responsive:** rolling-window velocity filter reacts within ~9 ms and stops cleanly ~12 ms after your mouse stops — zero floaty drift.
- **Precise small corrections:** even a 1-count nudge is held for a full game frame, with configurable **anti-deadzone** to skip GTA 6's stick deadzone.
- **Fast turns — flick carry:** quick 180° flicks keep full stick deflection until the camera finishes turning as far as your mouse moved.
- **Stick hold (`Mouse 4`):** holds the stick at your mouse offset for hotwiring and key-cloner minigames.
- **Auto-hide locked cursor & Multi-Monitor Lock:** hides the Windows cursor globally while locked and centers on your chosen monitor (DPI-aware physical pixels).

### 🔫 Weapon Wheel Slot Keys
- Press **`1`–`8`** (remappable) to pick a Loadout wheel slot: holds the wheel button and points the look stick directly at the slot.

### 🏷️ Button Prompt Overlay & HUD Notifications
- **Live Button Prompt Overlay:** draws your mapped keyboard / mouse key right on top of GTA 6's on-screen Xbox & PlayStation prompts (`A`, `✕`, `LB`, D-pad, `L3/R3`, stick prompts…), following them smoothly as they move.
- **Top-Center 7-Second HUD Notifications:** clean, click-through status banner whenever you Lock/Unlock or switch scenarios (toggleable in **Settings → Tools → SETUP**).
- **Intro Music Toggle (`♫`):** green/red circular music button right in the top bar to mute/unmute launch intro music anytime.

### ⚙️ App & Localization
- **Remappable hotkeys:** scenarios (`F1`–`F6`), lock (`` ` `` / Windows key), emergency stop (`Ctrl + Alt + Backspace`), stick hold, and weapon wheel slots.
- **10 languages:** English, Greek, Spanish, French, German, Portuguese, Italian, Russian, Japanese, and Simplified Chinese — picked on first launch or from the top bar.
- **Anonymous 1-click updates:** checks GitHub Releases automatically with zero GitHub login required.

### 💻 Windows & macOS Parity

| Feature | Windows | macOS |
| :--- | :---: | :---: |
| Virtual controller, presets, tap / hold | ✅ | ✅ |
| Scenario hotkeys `F1`–`F4` | ✅ | 🧪 |
| Automatic On Foot / Vehicles detection | ✅ | 🧪 |
| Auto-switch to Aiming on right-click | ✅ | 🧪 |
| Flick carry / stick hold | ✅ | 🧪 |
| Weapon wheel slot keys (`1`–`8`) | ✅ | 🧪 |
| Button prompt overlay (Xbox + PS5 icons) | ✅ | 🧪 |
| Top-center 7s HUD notifications & Intro music toggle | ✅ | ✅ |

🧪 = experimental: builds and passes the automated macOS self-test.

---

## ⌨️ Global Hotkeys

| Platform | Hotkey | Action |
| :--- | :--- | :--- |
| **Windows** | **`Windows Key`** or **`` ` ``** | **Pause / Play Virtual Pad** (locks/unlocks & hides cursor without opening Start menu or unfocusing `play.xbox.com`) |
| **macOS** | **`⌘ Command`** or **`` ` ``** | **Pause / Play Virtual Pad** (unlocks cursor to manage macOS apps/tabs) |
| **Both** | **`F1` / `F2` / `F3` / `F4`** | **Switch Scenario** (`On Foot` / `Vehicles` / `Melee` / `Aiming`; hold `fn` on Mac) |
| **Both** | **`1`–`8`** | **Weapon wheel slot** (when Weapon wheel slot keys is on) |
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
