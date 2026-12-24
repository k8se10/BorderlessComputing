<p align="center">
<img src="https://raw.githubusercontent.com/k8se10/BorderlessComputing/readme-live/hero.svg" width="100%" alt="Borderless Computing: one mouse, keyboard and controller across all your PCs, on any network. A modern fork of Mouse Without Borders. The pointer hops between two PCs, with the current release, downloads and commits.">
</p>

<p align="center">
<a href="https://github.com/k8se10/BorderlessComputing/releases/latest"><img src="https://img.shields.io/github/v/release/k8se10/BorderlessComputing?include_prereleases&style=for-the-badge&label=Release&labelColor=0f1214&color=ff8a00&logo=github&logoColor=f1f3ee" alt="Latest release"></a>
<a href="https://github.com/k8se10/BorderlessComputing/releases"><img src="https://img.shields.io/github/downloads/k8se10/BorderlessComputing/total?style=for-the-badge&label=Downloads&labelColor=0f1214&color=b04dff" alt="Total downloads"></a>
<a href="https://github.com/k8se10/BorderlessComputing/commits/main"><img src="https://img.shields.io/github/last-commit/k8se10/BorderlessComputing?style=for-the-badge&label=Last%20commit&labelColor=0f1214&color=a78bfa" alt="Last commit"></a>
<img src="https://img.shields.io/badge/Windows_11-0f1214?style=for-the-badge" alt="Windows 11">
<a href="LICENSE"><img src="https://img.shields.io/badge/License-MIT-35d07f?style=for-the-badge&labelColor=0f1214" alt="License: MIT"></a>
<a href="https://ko-fi.com/officialk8"><img src="https://img.shields.io/badge/Support_on_Ko--fi-ffb52e?style=for-the-badge&logo=kofi&logoColor=0f1214" alt="Support on Ko-fi"></a>
</p>

<p align="center">
<a href="https://github.com/k8se10/BorderlessComputing/releases/latest"><img src="https://img.shields.io/badge/Download-ff8a00?style=for-the-badge&logo=github&logoColor=0f1214" alt="Download"></a>
<a href="#get-started"><img src="https://img.shields.io/badge/Get_started-0f1214?style=for-the-badge" alt="Get started"></a>
<a href="#any-network"><img src="https://img.shields.io/badge/How_it_connects-0f1214?style=for-the-badge" alt="How it connects"></a>
<a href="#controllers"><img src="https://img.shields.io/badge/Controllers-0f1214?style=for-the-badge" alt="Controllers"></a>
<a href="#shortcuts"><img src="https://img.shields.io/badge/Shortcuts-0f1214?style=for-the-badge" alt="Shortcuts"></a>
<a href="#troubleshooting"><img src="https://img.shields.io/badge/Troubleshooting-0f1214?style=for-the-badge" alt="Troubleshooting"></a>
<a href="PATCHNOTES.md"><img src="https://img.shields.io/badge/Patch_notes-0f1214?style=for-the-badge" alt="Patch notes"></a>
<a href="docs/DEVELOPMENT.md"><img src="https://img.shields.io/badge/Build_it-0f1214?style=for-the-badge" alt="Build it"></a>
</p>

**Borderless Computing makes your PCs feel like one.** Push the mouse past the edge of a screen and it carries on to the next PC, with your keyboard, clipboard, files and game controller. The PCs can be on the same desk or on different networks: they connect directly to each other, with no account and no telemetry.

https://github.com/user-attachments/assets/9ef4293a-ce06-4935-82f3-9a4556072658

<p align="center"><sub>The debut advert. Also on <a href="https://www.youtube.com/watch?v=F73ULg5uCxI">YouTube</a>.</sub></p>

<p align="center">
<a href="#any-network"><img src="assets/readme/networks.svg" width="49%" alt="Any network. Direct links between PCs, even across the internet."></a>
<a href="#controllers"><img src="assets/readme/pads.svg" width="49%" alt="Controllers too. Your controller follows you, rumble and all."></a>
</p>
<p align="center">
<a href="#private"><img src="assets/readme/private.svg" width="49%" alt="Private by design. End to end encrypted with your own pairing code. No telemetry, no accounts."></a>
<a href="#no-locked-doors"><img src="assets/readme/signin.svg" width="49%" alt="No locked doors. Sign in, unlock, answer UAC and use administrator windows from another PC."></a>
</p>
<p align="center">
<a href="#arrange"><img src="assets/readme/look.svg" width="49%" alt="Brand new look. See-through glass, dark or light, with every monitor to scale."></a>
<a href="#everything-you-know"><img src="assets/readme/familiar.svg" width="49%" alt="Everything you know. Clipboard, files, edge switching and shortcuts, all of Mouse Without Borders."></a>
</p>

<p align="center">
<img src="https://raw.githubusercontent.com/k8se10/BorderlessComputing/readme-live/numbers.svg" width="100%" alt="Live totals: downloads, releases, commits, automated tests, known issues fixed, and days since the first beta">
</p>

<a id="get-started"></a>

## Get started

<p align="center">
<img src="assets/readme/setup.svg" width="100%" alt="Three steps. Install the setup on each PC. Pair by typing one PC's code into the other. Arrange the screens to match your desk.">
</p>

1. **Install** `BorderlessComputing-…-x64-setup.exe` on each PC. <a href="https://github.com/k8se10/BorderlessComputing/releases/latest"><img src="https://img.shields.io/badge/Download-ff8a00?style=flat-square&logo=github&logoColor=0f1214" alt="Download"></a>
2. **Add a PC:** click an open spot on the **Devices** page, then enter that PC's code here, or this PC's code there. PCs with the same code find each other and appear by themselves.
3. **Arrange** the other PCs' screens around yours, then push the mouse past a screen edge.

> [!NOTE]
> This is a beta for **Windows 11**, for up to **4 PCs**. It isn't code-signed yet, so SmartScreen may ask you to confirm: **More info**, then **Run anyway**.

<details>
<summary><b>What the setup installs</b></summary>

It asks for administrator rights, for updates too, and shows a notice about the security trade-offs first.

| Part | What it's for |
|---|---|
| **Borderless Computing** | The app, in Program Files. Starts with Windows for your user, and runs without administrator rights. A firewall rule lets PCs on your local network connect to it |
| **Secure Desktop service** | Lets your other PCs use the sign-in screen, the lock screen, UAC prompts and administrator windows |
| **ViGEmBus** | The virtual Xbox controller for controller sharing. Skipped if you have it |
| **HidHide** | Hides the real controller from games on its own PC, so they don't see two. Skipped if you have it. It may ask for a restart |
| **FakerInput** | A virtual mouse for games on the PC you're controlling. Optional: Windows may ask whether to install it. Skipped if you have it |

It also takes over from Mouse Without Borders: on a new install the app starts with the key, layout and settings of the one in PowerToys. The setup turns that one off, leaving your other PowerToys as they were, and uninstalls the old standalone version.

</details>

<a id="any-network"></a>

## Any network

<p align="center">
<img src="assets/readme/route.svg" width="100%" alt="First, both PCs contact a relay, which swaps their addresses. Then everything else goes straight from PC to PC: mouse, keys, controller, clipboard and files, encrypted with your pairing code.">
</p>

Mouse Without Borders stops at the edge of your local network. Borderless Computing doesn't. PCs with the same pairing code meet through a small relay that swaps their addresses. Then they open a direct link through both routers and talk to each other over QUIC.

On the same network they connect locally, as you'd expect.

> [!IMPORTANT]
> If **both** PCs are behind strict NATs, such as two phone hotspots, they can't link over the internet yet. One strict side is usually fine. Relaying through another of your own PCs is the planned fix.

<a id="private"></a>

### Private by design

- **Your input never touches a server.** Mouse, keys, clipboard and files only travel between your PCs.
- **The code stays with you.** The relay sees a one-way fingerprint of it, never the code itself.
- **No telemetry and no accounts.** There is nothing to sign up for.
- **The relay is open source too.** It's a Cloudflare Worker in [`relay/`](relay/), and you can [run your own](docs/DEVELOPMENT.md#internet-connection-settings).

<a id="arrange"></a>

## Your screens, your way

<p align="center">
<img src="assets/readme/arrange.svg" width="100%" alt="Three PCs' screens of different sizes, touching. The pointer crosses from the desktop to the laptop beside it, then up to the stream PC above.">
</p>

<p align="center">
<img src="assets/readme/screenshot-devices.png" width="49%" alt="The Devices page, with each PC as a card and every monitor in the screen arrangement">
<img src="assets/readme/screenshot-light.png" width="49%" alt="The Devices page in light mode">
</p>
<p align="center">
<img src="assets/readme/screenshot-connection.png" width="49%" alt="The Connection page, with the internet link, direct links and pairing code">
<img src="assets/readme/screenshot-settings.png" width="49%" alt="The Settings page, with edge switching, games, fullscreen apps and administrator windows">
</p>
<p align="center"><sub>Devices in dark and light, Connection, and Settings. Sample data, with a stand-in for the desktop behind the glass.</sub></p>

It works like Windows' own Display settings, but across PCs. A monitor that sits lower on your desk sits lower here, and the pointer doesn't jump as it crosses. **Identify** shows each screen's PC and number. Most settings follow you too: change one on any PC and the others catch up.

The window is see-through glass, in dark, light or whatever Windows uses. A slider under **Settings > Appearance** sets how clear it is.

<a id="controllers"></a>

## Controllers

<p align="center">
<img src="assets/readme/controllers.svg" width="100%" alt="One controller connects to three PCs. Each has its own virtual controller that stays plugged in. Only the PC you're on is playing; the others rest.">
</p>

Every PC gets a virtual Xbox controller that stays plugged in. Yours drives the one on the PC you're using, and rumble comes back to your hands. Switching PCs unplugs nothing, so games don't drop to a "reconnect controller" screen.

**Games keep the mouse, too.** While a game holds it, screen edges don't switch PCs. Press Alt+Tab to get out, as usual. Games on the other PC get raw mouse movement through a virtual mouse, whose driver comes with the setup. Without that driver the mouse may be less steady in some games.

| | |
|---|---|
| **Xbox-style controllers (XInput)** | <img src="https://img.shields.io/badge/Supported-35d07f?style=flat-square" alt="Supported"> |
| **Wheels, pedals and shifters** | <img src="https://img.shields.io/badge/Planned-4d9dff?style=flat-square" alt="Planned"> They need a signed driver |
| **Games that read controllers through raw input** | <img src="https://img.shields.io/badge/Limited-ffb52e?style=flat-square" alt="Limited"> They may still see the real controller next to its copy |

<a id="no-locked-doors"></a>

## No locked doors

<p align="center">
<img src="assets/readme/unlock.svg" width="100%" alt="Control the sign-in screen, the lock screen, UAC prompts and administrator windows from another PC. A small service carries only your mouse and keys.">
</p>

Restart a PC across the room and sign back in from the keyboard in front of you. Task Manager, installers and "do you trust this driver" questions work from there too. **Ctrl+Alt+End** sends Ctrl+Alt+Del to the PC you're controlling.

> [!NOTE]
> UAC prompts are confirmed between real PCs. Administrator windows and the lock screen in 0.5.6 still need a proper check, and the sign-in screen hasn't been tried on a real one yet. If you do, [say how it went](https://github.com/k8se10/BorderlessComputing/issues).

<details>
<summary><b>The security trade-off</b></summary>

With this on, a paired PC can approve UAC prompts, and so could any program on this PC that can read your pairing code. Only mouse and keyboard input runs with system rights; the rest of the app doesn't. The service takes input only from the installed app, but a malicious program already running as you may still be able to misuse that app.

FakerInput, the virtual mouse for games, is separate. It doesn't restrict which programs may use it, so a malicious program on the PC could probably use it to click where it shouldn't. It's optional: say no when Windows asks, or uninstall it later. A restricted version is planned ([issue #26](re_notes/known_issues.md)).

The service is on by default. To turn it off on a PC, use **Settings > Control UAC prompts, the lock screen and administrator windows**.

</details>

<a id="everything-you-know"></a>

## Everything you know

| | Mouse Without Borders | Borderless Computing |
|---|---|---|
| **Works across** | One local network | <img src="https://img.shields.io/badge/Any_network-ff8a00?style=flat-square" alt="Any network"> |
| **Shared mouse and keyboard, up to 4 PCs** | Yes | Yes |
| **Clipboard and files** | Yes | Yes |
| **Layout** | One block per PC | <img src="https://img.shields.io/badge/Every_monitor%2C_to_scale-ff8a00?style=flat-square" alt="Every monitor, to scale"> |
| **UAC, the lock screen and administrator windows** | In service mode | Yes, on by default |
| **Finding other PCs** | By name | By code on any network, or by name |
| **Its window** | In PowerToys Settings | <img src="https://img.shields.io/badge/Glass%2C_dark_or_light-ff8a00?style=flat-square" alt="Glass, dark or light"> |
| **Game controllers** | No | <img src="https://img.shields.io/badge/Yes%2C_with_rumble-ff8a00?style=flat-square" alt="Yes, with rumble"> |
| **Windows 10** | Yes | No, Windows 11 only |

Moving over from PowerToys? On a new install, your key, layout and settings come with you.

Copy text, an image or a file on one PC and paste it on another. Files can be up to 100 MB each.

<a id="shortcuts"></a>

### Shortcuts

<p align="center">
<img src="assets/readme/shortcuts.svg" width="100%" alt="Ctrl+Alt+F1 to F4 goes to PC 1 to 4. Ctrl+Alt+End is Ctrl+Alt+Del on the PC you're controlling. Win+Ctrl+Alt with L pressed twice locks every PC, with E turns edge switching on or off, and with R reconnects.">
</p>

Switching at the wrong moment? Under **Settings**, you can make edges work only while you hold Ctrl or Shift, ignore the corners, or turn them off. The shortcuts can be changed there too.

<a id="troubleshooting"></a>

## Troubleshooting

<details>
<summary><b>The PCs don't find each other</b></summary>

1. Check that both show the same pairing code on the **Connection** page, and that both run the latest version.
2. Check that **Connect over the internet** is on, and read the status line there. It says what's wrong in plain words.
3. If both are on phone hotspots or other strict networks, try one of them on a normal home network.
4. On one network without internet, give both PCs the same code, then use **Add by name** on one of them. If the name isn't found, add its address under **Settings > PC addresses**.
5. It can't run inside a Remote Desktop session.

</details>

<details>
<summary><b>The mouse won't cross to the other PC</b></summary>

1. In **Screen arrangement**, the two screens have to touch. Drag them together.
2. A game or fullscreen app may be holding the mouse. Press Alt+Tab, or make an exception for the app under **Settings > Fullscreen apps keep the mouse**.
3. Check that edge switching isn't off, or set to need Ctrl or Shift. **Win+Ctrl+Alt+E** toggles it.

</details>

<details>
<summary><b>A game sees two controllers</b></summary>

HidHide hides the real one, so check that it's installed, and restart the PC if its setup asked you to. Some games read controllers in a way HidHide can't cover yet.

</details>

<details>
<summary><b>The pointer jumps between PCs with different screens</b></summary>

Turn on **Settings > Relative mouse movement**.

</details>

<details>
<summary><b>Reporting a bug</b></summary>

Open an [issue](https://github.com/k8se10/BorderlessComputing/issues) with what you did, what you expected and what happened, along with your version and whether the PCs are on the same network. **About > Open logs folder** has the log. Read through it before posting, and leave out your pairing code.

</details>

## Where it's at

<p align="center">
<a href="re_notes/known_issues.md"><img src="https://raw.githubusercontent.com/k8se10/BorderlessComputing/readme-live/issues.svg" width="100%" alt="Live list of the known issues that are still open, partly fixed, deferred, or ideas for later"></a>
</p>

<a href="re_notes/known_issues.md"><img src="https://img.shields.io/badge/The_details-b04dff?style=for-the-badge" alt="The details"></a>

## Releases

<p align="center">
<a href="https://github.com/k8se10/BorderlessComputing/releases"><img src="https://raw.githubusercontent.com/k8se10/BorderlessComputing/readme-live/releases.svg" width="100%" alt="Live list of the newest releases, with their dates, headlines and downloads"></a>
</p>

<a href="https://github.com/k8se10/BorderlessComputing/releases/latest"><img src="https://img.shields.io/badge/Download-ff8a00?style=for-the-badge&logo=github&logoColor=0f1214" alt="Download"></a> <a href="PATCHNOTES.md"><img src="https://img.shields.io/badge/Patch_notes-0f1214?style=for-the-badge" alt="Patch notes"></a>

## Build it

You need Windows 11 and the .NET 10 SDK.

```powershell
dotnet build BorderlessComputing.slnx -c Debug -p:Platform=x64
```

| Path | What it is |
|---|---|
| [`src/BorderlessComputing`](src/BorderlessComputing) | The app, forked from Mouse Without Borders |
| [`src/BorderlessComputing.P2P`](src/BorderlessComputing.P2P) | The direct links: finding a route, hole punching, QUIC |
| [`src/BorderlessComputing.UI`](src/BorderlessComputing.UI) | The window, in WPF |
| [`src/BorderlessComputing.SecureDesktop`](src/BorderlessComputing.SecureDesktop) | The service for the sign-in screen, lock screen, UAC and administrator windows |
| [`src/BorderlessComputing.SimPeer`](src/BorderlessComputing.SimPeer) | A simulated second PC, so you can test with only one |
| [`relay/`](relay/) | The Cloudflare Worker that introduces PCs |

<a href="docs/DEVELOPMENT.md"><img src="https://img.shields.io/badge/Developer_guide-0f1214?style=for-the-badge" alt="Developer guide"></a>

## Credits

Built on [Mouse Without Borders](https://github.com/microsoft/PowerToys/tree/main/src/modules/MouseWithoutBorders) by Truong Do and Microsoft Garage, under the MIT licence (see [NOTICE.md](NOTICE.md)). It came out in 2011, it's still brilliant, and none of this would exist without it.

The setup includes [ViGEmBus](https://github.com/nefarius/ViGEmBus) (BSD-3-Clause) and [HidHide](https://github.com/nefarius/HidHide) (MIT), and the app uses [ViGEm.NET](https://github.com/nefarius/ViGEm.NET) (MIT), all by Nefarius Software Solutions. It also includes [FakerInput](https://github.com/Ryochan7/FakerInput) (MIT) by Ryochan7. Panels set in [Isotherm Sans](https://github.com/k8se10/isotherm-sans). The name was inspired by Borderless Gaming. Not affiliated with Microsoft, PowerToys or Borderless Gaming.

<p align="center">
<a href="https://www.youtube.com/@officialk8yt"><img src="https://img.shields.io/badge/OfficialK8-ff4b3e?style=for-the-badge&logo=youtube&logoColor=0f1214" alt="OfficialK8 on YouTube"></a>
<a href="https://www.youtube.com/@officialk8music"><img src="https://img.shields.io/badge/OfficialK8_Music-a78bfa?style=for-the-badge&logo=youtubemusic&logoColor=0f1214" alt="OfficialK8 Music on YouTube"></a>
<a href="https://ko-fi.com/officialk8"><img src="https://img.shields.io/badge/Support_on_Ko--fi-ffb52e?style=for-the-badge&logo=kofi&logoColor=0f1214" alt="Support on Ko-fi"></a>
</p>
