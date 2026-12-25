# Accessible Plex

A **pure native Windows** desktop Plex client built with **C# (.NET 8) + WPF** and **`mpv`** — engineered from the ground up for **NVDA & JAWS screen readers**, **sighted living-room guests**, **all owned & invited Plex servers**, **4K HDR / Dolby Vision**, **full uncompressed & Dolby TrueHD Atmos passthrough**, and **built-in offline AI Audio Description with a neural voice**.

## Highlights
- **True Native Accessibility (NVDA & JAWS):** Native Windows UI Automation (UIA) controls — arrow keys, first-letter typing, `F6` / `Alt+1` / `Alt+2` / `Alt+3` pane switching, earcons, and LiveRegion spoken feedback. No Electron, no WebView2, no `Tab`-spam.
- **Sighted-Friendly Home Theater UI:** Windows 11 dark title bars, custom dark controls, dynamic ambient backdrop glow, cinematic hero detail pages, rounded `4K HDR` / `TrueHD Atmos` / `AD` pill badges, widescreen `16:9` episode thumbnails, and **100% / 125% / 150%** TV/Couch display scaling.
- **All Owned & Invited Plex Servers + Invites (`Ctrl+I`):** Plex OAuth PIN login, automatic server discovery using server-scoped tokens, unified Continue Watching & Search (`Ctrl+F`), and built-in **Accept / Decline / Send Server Invites**.
- **Uncompromised Video & Dolby Atmos Passthrough:** Direct Play via `mpv v0.42.0` (`gpu-next` + `libplacebo` + `d3d11`) with raw uncompressed multi-channel PCM and full WASAPI Exclusive bitstream passthrough (`truehd`, `eac3`, `dts-hd`, `dts`, `ac3`).
- **3-Way Screen-Reader Sound Mode:**
  1. *Leave audio as is* (exclusive locked)
  2. *Release exclusive audio on pause* (lets NVDA/JAWS speak on HDMI while paused)
  3. *Separate sound card* (keeps TV locked in Dolby Atmos while speech & earcons route to headphones/speakers)
- **Audio Description & Built-In Offline Neural AI:**
  - Announces `"Audio Description available"` while browsing (toggleable) + **`AD`** badges.
  - **Bundled Piper Neural Offline Voice** (`en_US-lessac-medium`) — zero user setup!
  - **Bundled Local Vision AI** (`llama.cpp` Vulkan/CPU + `SmolVLM2-500M-Video-Instruct`) for **`Ctrl+Shift+D`** (*Describe This Scene*) and **`Ctrl+Shift+A`** (*Continuous AI AD*), plus 1-click **`Qwen2.5-VL-3B`** upgrade and optional DPAPI-encrypted **Gemini / Claude / GPT** keys.
  - External AudioVault `.mp3`/`.m4a`/`.wav` and `.vtt`/`.srt` script loader.
- **SHA-256 Verified Auto-Updater:** Checks GitHub Releases automatically, prefers fast **App-Only updates** (preserving your bundled AI model, Piper voice, and `mpv`), verifies `SHA256SUMS.txt` over HTTPS, and updates seamlessly.
- **Security First:** Plex tokens and AI API keys are encrypted at rest with **Windows DPAPI** (`CurrentUser`), sent only via HTTPS headers or local `mpv` Named Pipe IPC, and redacted from error/crash logs.

## Download & Install
Download the latest **`AccessiblePlex-Setup-x.y.z.exe`** from [Releases](https://github.com/krishnajariwala/accessible-plex/releases/latest) — it bundles the self-contained app, `mpv`, Piper neural voice, and `SmolVLM2-500M` local AI model.

## Key Keyboard Shortcuts
| Shortcut | Action |
| :--- | :--- |
| `Alt+1` / `Alt+2` / `Alt+3` / `F6` | Jump between Navigation, Content, and Playback Controls |
| `Ctrl+F` | Unified search across all owned & invited servers |
| `Ctrl+I` | Server Invites & Sharing |
| `F5` | Refresh servers and pending invites |
| `Ctrl+,` | Settings |
| `Ctrl+U` | Switch Plex Home user |
| `Alt+V` | Toggle Poster Grid / Compact Accessible List |
| `Alt+P` / `Alt+A` / `Alt+S` | Play, Audio Track, Subtitles (Detail view) |
| `Space` / `Ctrl+Left/Right` | Pause/Resume, Seek ±60s (during playback) |
| `Ctrl+Up/Down` / `M` | Volume ±5%, Mute/Unmute |
| `Ctrl+Shift+D` / `Ctrl+Shift+A` | Describe This Scene / Toggle Continuous AI AD |
| `T` / `E` / `F` / `Shift+I` | Announce Status, Toggle Exclusive, Fullscreen, Skip Intro |

## Building from Source
```powershell
dotnet build AccessiblePlex.sln --configuration Release
dotnet test AccessiblePlex.sln --configuration Release
```
To publish a new GitHub Release (builds both Full Setup and App-Only Updater + `SHA256SUMS.txt`):
```powershell
.\scripts\publish-release.ps1 -Version "1.0.1" -Notes "What changed"
```
