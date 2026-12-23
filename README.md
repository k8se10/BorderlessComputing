<p align="center"><img src="assets/readme/hero.svg" width="100%" alt="Borderless Computing: one mouse and keyboard across all your PCs, on any network. A modern fork of Mouse Without Borders."></p>

<p align="center">
<a href="https://github.com/k8se10/BorderlessComputing/releases"><img src="https://img.shields.io/github/v/release/k8se10/BorderlessComputing?include_prereleases&style=for-the-badge&label=Download&labelColor=0f1214&color=ff8a00&logo=github&logoColor=f1f3ee" alt="Download the latest release"></a>
<img src="https://img.shields.io/badge/Windows_11-0f1214?style=for-the-badge&logo=windows11&logoColor=4d9dff" alt="Windows 11">
<img src="https://img.shields.io/badge/.NET_10-0f1214?style=for-the-badge&logo=dotnet&logoColor=a78bfa" alt=".NET 10">
<img src="https://img.shields.io/badge/Cloudflare_Workers-0f1214?style=for-the-badge&logo=cloudflareworkers&logoColor=ffb52e" alt="Cloudflare Workers">
<img src="https://img.shields.io/badge/License-MIT-0f1214?style=for-the-badge&labelColor=0f1214&color=35d07f" alt="MIT licence">
</p>

https://github.com/user-attachments/assets/9ef4293a-ce06-4935-82f3-9a4556072658

<p align="center"><sub>The debut advert. Also on <a href="https://www.youtube.com/watch?v=F73ULg5uCxI">YouTube</a>.</sub></p>

<p align="center"><img src="assets/readme/screenshot-devices.png" width="100%" alt="The Devices page: your PCs as cards, and a screen arrangement like Windows Display settings for every PC's monitors"></p>

<p align="center">
<img src="assets/readme/networks.svg" width="49%" alt="Any network: direct links between PCs, even across the internet">
<img src="assets/readme/look.svg" width="49%" alt="Brand new look: animated, dark, simple">
</p>
<p align="center">
<img src="assets/readme/private.svg" width="49%" alt="Private by design: end-to-end encrypted with your own pairing code, no telemetry">
<img src="assets/readme/familiar.svg" width="49%" alt="Everything you know: clipboard, files, edge switching and shortcuts">
</p>

## Get started

1. **Install** the latest `BorderlessComputing-…-x64-setup.exe` from [Releases](https://github.com/k8se10/BorderlessComputing/releases) on each PC. It includes everything: the app, the Secure Desktop service for UAC prompts, the lock screen and signing in after a restart, ViGEmBus and HidHide for controller sharing, and FakerInput for the mouse in games (Windows may ask whether to install it; it's optional). It asks for administrator rights once. The app itself installs for your user and starts with Windows. The beta isn't code-signed yet, so SmartScreen may ask you to confirm: **More info**, then **Run anyway**.
2. **Add a PC:** click an open spot on the **Devices** page. Enter that PC's code here, or this PC's code there. PCs with the same code find each other on any network and appear by themselves.
3. **Arrange** the other PCs' screens around yours under **Screen arrangement** (it works like Windows' Display settings and never changes them), then push the mouse past a screen edge.

## Why

Mouse Without Borders came out of Microsoft Garage in 2011. It's still brilliant at making several PCs feel like one, but it only works on a single local network and looks its age. Borderless Computing keeps everything that made it good and removes those limits: PCs connect **directly, peer to peer, over any network**, with a small relay that only introduces them. Your keyboard, mouse, clipboard and files never pass through it.

## Status

**Beta (v0.5.5).** A PC at its sign-in screen, after a boot, a restart or signing out, can be controlled from your other PCs so you can sign in to it without its own keyboard (new in v0.5.5, not yet tested at a real sign-in screen). The app has sound and motion: short sounds for connections, switching, clipboard and files, a glow where the pointer arrives, and an animated tray icon (all can be turned off). Arrange every PC's screens like Windows' Display settings and the pointer crosses exactly where screens touch. Game controllers follow you: plugged into one PC, a controller works on whichever PC you're on, with rumble, and games never see it unplug (Xbox-style controllers; wheels, pedals and shifters are planned). Settings sync across your PCs. Games keep the mouse: no switching at the screen edge while a game holds it, Alt+Tab out like a normal mouse, and raw movement for games on the other PC. UAC prompts and the lock screen can be answered from another PC, with Ctrl+Alt+End for Ctrl+Alt+Del (the setup explains the security trade-off). The screen arrangement, settings sync, controller sharing, UAC control and the sounds, glow and tray icon are tested between two PCs. Ctrl+Alt+End is fixed in v0.5.5 and tested against the simulated PC. Windows 11 only. Known limits are in [re_notes/known_issues.md](re_notes/known_issues.md), and changes in [PATCHNOTES.md](PATCHNOTES.md). Building from source: [docs/DEVELOPMENT.md](docs/DEVELOPMENT.md).

## Credits

Built on [Mouse Without Borders](https://github.com/microsoft/PowerToys/tree/main/src/modules/MouseWithoutBorders) by Truong Do and Microsoft Garage, MIT licence (see [NOTICE.md](NOTICE.md)). The setup includes [ViGEmBus](https://github.com/nefarius/ViGEmBus) (BSD-3-Clause) and [HidHide](https://github.com/nefarius/HidHide) (MIT), and the app uses [ViGEm.NET](https://github.com/nefarius/ViGEm.NET) (MIT), all by Nefarius Software Solutions. It also includes [FakerInput](https://github.com/Ryochan7/FakerInput) (MIT) by Ryochan7. Cards set in [Isotherm Sans](https://github.com/k8se10/isotherm-sans). The name was inspired by Borderless Gaming. Not affiliated with Microsoft, PowerToys or Borderless Gaming.

<p align="center">
<a href="https://www.youtube.com/@officialk8yt"><img src="https://img.shields.io/badge/OfficialK8-ff4b3e?style=for-the-badge&logo=youtube&logoColor=0f1214" alt="OfficialK8 on YouTube"></a>
<a href="https://www.youtube.com/@officialk8music"><img src="https://img.shields.io/badge/OfficialK8_Music-a78bfa?style=for-the-badge&logo=youtubemusic&logoColor=0f1214" alt="OfficialK8 Music on YouTube"></a>
<a href="https://ko-fi.com/officialk8"><img src="https://img.shields.io/badge/Support_on_Ko--fi-ffb52e?style=for-the-badge&logo=kofi&logoColor=0f1214" alt="Support on Ko-fi"></a>
</p>
