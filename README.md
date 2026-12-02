<p align="center">
  <img src="assets/Logo.png" alt="re-B.U.N.S Logo" width="210" />
</p>

<h1 align="center">re-B.U.N.S</h1>
<p align="center">
  <strong>Native Windows &amp; macOS Keyboard &amp; Mouse â†’ Xbox &amp; PlayStation Controller Remapper for GTA 6</strong>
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

## ðŸš€ Downloads & Quick Start

### ðŸªŸ Windows Setup (3 Steps)
1. Download **[`re-BUNS.exe`](https://github.com/OGShotz/re-B.U.N.S/releases/latest)** (via the Windows button above).
2. Double-click **`re-BUNS.exe`** (single standalone file â€” if ViGEmBus driver is needed, it installs automatically with 1 click).
3. Pick your language, choose your GTA 6 Control Scheme preset, toggle **Xbox** or **PlayStation** anytime, and click **`â–¶ START VIRTUAL PAD`**.

### ðŸ macOS Setup (3 Steps)
1. Download **[`re-B.U.N.S-macOS.dmg`](https://github.com/OGShotz/re-B.U.N.S/releases/tag/v1.7.2.0-mac)** (via the macOS button above).
2. Open the DMG (`-intel` for Intel Macs) and drag **`re-B.U.N.S.app`** into your **`/Applications`** folder.
3. Open **System Settings â†’ Privacy & Security â†’ Accessibility** and enable **`re-B.U.N.S`**.
4. Click **`â–¶ START VIRTUAL PAD`**, then launch your game or click **`ðŸŒ Launch Cloud`**!

---

## âœ¨ Features

### ðŸŽ® Controller Emulation
- **Xbox (Series X|S / One / 360) & PlayStation (PS5 / PS4)** virtual controllers â€” switch layouts with 1 click.
- Works with **Xbox Cloud Gaming (`play.xbox.com`)**, the **Xbox PC App**, **PlayStation Remote Play (PS5 & PS4)**, **Steam** and **GeForce NOW**.
- The UI shows every GTA 6 prompt with the right glyphs (`A/B/X/Y/LB/RB` â†” `âœ•/â—‹/â–¡/â–³/L1/R1/L2/R2`).
- **4 built-in GTA 6 presets:**
  1. **`1 / 4  Â·  â˜… re-B.U.N.S`** â€” custom keyboard & mouse preset (`WASD` Move, `Mouse` Look, `L-Shift` Run, `Space` Jump, `Q/Tab` Holster/Loadout/Cover, `E` Action/Cover, `R` Reload/Melee, `F/Wheel` Vehicle/Interact, `L-Ctrl/C` Crouch/Look Behind, `Arrows + B/N/Z/T` D-Pad).
  2. **`2 / 4  Â·  Default`** â€” matches GTA 6's in-game `1/3 Default` scheme.
  3. **`3 / 4  Â·  Classic`** â€” matches GTA 6's in-game `2/3 Classic` scheme.
  4. **`4 / 4  Â·  Left-Handed`** â€” matches GTA 6's in-game `3/3 Left-Handed` scheme.
- **Tap, Hold (`â—Ž`), Long Hold and Double-Tap** activators for GTA 6's multi-function buttons.

### ðŸš— Scenarios & Automatic Switching
- Separate keyboard & mouse controls for **On Foot**, **Land / Water Vehicles**, **Melee**, **Aiming**, **Aircraft** and **Bicycle**; a key bound in the current scenario replaces its "All" binding.
- Switch scenarios live with **`F1`**â€“**`F4`** (remappable).
- **Automatic On Foot / Vehicles detection (experimental):** a small neural network trained on thousands of real GTA 6 screenshots looks at the game picture about 5 times a second and switches by itself â€” 95% correct on gameplay it never saw during training.
  - Right after you press **`F`** (Enter / Exit Vehicle) it decides within about a second; otherwise it only switches when it is very sure, so cutscenes, menus and walking past parked cars don't flip it.
  - **Menus use the On Foot controls:** pause menu, map, settings, phone and the Xbox guide switch to On Foot, and your previous controls come back when the menu closes (the weapon wheel keeps your current controls).
  - Your scenario hotkeys always work alongside it.
- **Training sample recorder:** saves one screenshot a second into a folder named after the current scenario, to record more play and improve the model.
- Optional **auto-switch to Aiming while holding right-click** (On Foot only).

### ðŸ–±ï¸ Mouse Aiming
Your mouse drives the look stick so it feels as close to real mouse aim as a controller game allows:
- **Responsive:** mouse speed is measured over a short rolling window, so the camera reacts within ~9 ms and **stops ~12 ms after your mouse does** â€” no floaty drift after a flick.
- **Precise small corrections:** the turn stays proportional to how far you move, and even a 1-count nudge is held for one full game frame so the stream never drops it. The **anti-deadzone** skips GTA 6's stick deadzone, so tiny moves aren't swallowed.
- **Fast turns â€” flick carry:** the game caps turning speed at full stick; flick faster than that and re-B.U.N.S keeps the stick at full until the camera has turned as far as your mouse moved (quick 180s included).
- **Stick hold (`Mouse 4`):** while held, the mouse moves the stick like your thumb and it stays put â€” hotwiring (hold and move down) and the key cloner (hold and circle).
- **Tune it your way:** separate X / Y sensitivity, anti-deadzone, response curve, smoothing window, flick carry and Y invert; works with any mouse from `125 Hz` to `1000 Hz+` (the cursor is locked to the centre, so it never hits a screen edge).

### ðŸ”« Weapon Wheel Slot Keys
- Press **`1`â€“`8`** (remappable) to pick a Loadout wheel slot: re-B.U.N.S holds the wheel button and points the look stick at the slot (1 = top, then clockwise).
- The stick only moves once the wheel is open, so the camera doesn't turn; the hold time is adjustable.

### ðŸ·ï¸ Button Prompt Overlay
- Shows **your keyboard / mouse key** right on top of GTA 6's on-screen controller prompts (`A`, `âœ•`, `LB`, D-pad, `L3/R3`, stick promptsâ€¦), drawn as key / mouse icons that follow the prompts as they move.
- Built-in icons for **Xbox and PlayStation 5** prompts (`A/B/X/Y` and `âœ•/â—‹/â–¡/â–³`, bumpers, triggers, sticks, D-pad, View/Menu and Options).
- Reads the game window directly and works on bright surfaces (ATM screens, shop menus) and 1080p streams; visible in **Discord / OBS** screen shares.

### ðŸ—‚ï¸ App Layout
- **CONTROL SCHEME** â€” pick a GTA 6 preset and Xbox / PlayStation, and bind keys per controller button.
- **KEYBINDS** â€” a clickable keyboard & mouse with a **Binds for** scenario picker (e.g. your driving keys), the hotkeys, and a **Table** view of every binding.
- **SETTINGS** â€” mouse aiming, the game window, automatic scenario switching and the button prompt overlay, with a live controller view.
- **PROFILES & UPDATES** â€” profiles, updates and the ViGEmBus driver.

### âš™ï¸ App
- Remappable hotkeys: scenarios (`F1`â€“`F4`), lock (`` ` `` / Windows key), emergency stop (`Ctrl + Alt + Backspace`), stick hold and weapon wheel slots.
- **10 languages** (English, Greek, Spanish, French, German, Portuguese, Italian, Russian, Japanese, Simplified Chinese), picked on first launch or from the top bar.
- **Automatic updates:** checks GitHub Releases anonymously (no login) and offers a 1-click update.

### ðŸ Windows & macOS
The macOS app has all of these under its **ðŸ§ª Experimental** button (the detector and the overlay need the **Screen Recording** permission; hold `fn` for `F1`â€“`F4`).

| Feature | Windows | macOS |
| :--- | :---: | :---: |
| Virtual controller, presets, tap / hold | âœ… | âœ… |
| Scenario hotkeys `F1`â€“`F4` | âœ… | ðŸ§ª |
| Automatic On Foot / Vehicles detection + training recorder | âœ… | ðŸ§ª |
| Auto-switch to Aiming on right-click | âœ… | ðŸ§ª |
| Flick carry / stick hold | âœ… | ðŸ§ª |
| Weapon wheel slot keys | âœ… | ðŸ§ª |
| Button prompt overlay (Xbox + PS5 icons) | âœ… | ðŸ§ª |

ðŸ§ª = experimental: builds and passes the automated macOS self-test, not yet tested by a player on a Mac.

---

## âŒ¨ï¸ Global Hotkeys

| Platform | Hotkey | Action |
| :--- | :--- | :--- |
| **Windows** | **`Windows Key`** or **`` ` ``** | **Pause / Play Virtual Pad** (locks/unlocks cursor without opening Start menu or unfocusing `play.xbox.com`) |
| **macOS** | **`âŒ˜ Command`** or **`` ` ``** | **Pause / Play Virtual Pad** (unlocks cursor to manage macOS apps/tabs) |
| **Both** | **`F1` / `F2` / `F3` / `F4`** | **Switch Scenario** (`On Foot` / `Vehicles` / `Melee` / `Aiming`; hold `fn` on Mac) |
| **Both** | **`1`â€“`8`** | **Weapon wheel slot** (when Weapon wheel slot keys is on) |
| **Both** | **`Mouse 4`** | **Stick hold** (hotwiring / key cloner) |
| **Windows** | **`Ctrl + Alt + Backspace`** or **`Ctrl + Alt + Delete`** | **Emergency Stop** (disconnects the virtual controller immediately) |
| **macOS** | **`Control + Option + Delete`** | **Emergency Stop** (disconnects the virtual controller immediately) |

---

## ðŸ› ï¸ Building from Source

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

## ðŸ“„ License

Licensed under the [MIT License](LICENSE).
