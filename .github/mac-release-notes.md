## ⚠️ Experimental macOS build — not yet tested on a real Mac

This brings the macOS app up to date with the Windows features where the Mac can support them. It builds and passes the automated self-test on a GitHub macOS runner, but nobody has played with it on a Mac yet — please report what works and what doesn't.

**Download:** `re-B.U.N.S-macOS.dmg` for Apple Silicon (M1/M2/M3/M4), `re-B.U.N.S-macOS-intel.dmg` for Intel Macs.
The app is not notarized: right-click → Open the first time. Grant **Accessibility** (keyboard & mouse) and, for the vehicle detector, **Screen Recording** in System Settings → Privacy & Security.

### New on macOS (open with the 🧪 Experimental button)
- **Scenario hotkeys** — F1 On Foot, F2 Land / Water Vehicles, F3 Melee, F4 Aiming (hold fn on most Mac keyboards); remappable.
- **Picture-based On Foot / Vehicles detector** — the same trained model as Windows (95% on unseen play) watches the screen ~5×/s and switches the scenario by itself. After **F** (enter / exit vehicle) it switches within about a second; otherwise it waits until it is very sure. Choose which display the game is on.
- **Training sample recorder** — saves a screenshot a second into `~/.config/re-B.U.N.S/samples/<scenario>` (skips scenario changes and getting in / out) so Mac players can help train the model.
- **Weapon wheel slot keys** — 1-8 (remappable) pick a Loadout slot: holds the wheel button and points the look stick at the slot only once the wheel is open (no camera turn). Adjustable hold time.
- **Button prompt overlay** — your key drawn on top of the game's controller prompts (A, ✕, LB, D-pad, stick prompts…), following them as they move. Same icon matching as Windows (official OpenCvSharp macOS runtime), a click-through window above fullscreen apps, and captures that never see the overlay itself. Uses the built-in icons; adjustable match strictness.
- **Auto-switch to Aiming while holding right-click** (On Foot only, optional) — same as the Windows setting.
- **Backtick (`)** now works as the lock / unlock key on Mac too (it was never mapped before).

### Not on macOS (Windows only for now)
- Teaching new prompt icons (F9), stick hold and flick carry.
- Labels are simple text keycaps instead of the Windows keyboard / mouse icons.
