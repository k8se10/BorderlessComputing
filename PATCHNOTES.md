# Patch Notes

## v0.5.4 — Beta (in progress) — Sounds, animation and a UAC fix

**Summary:** In progress.

### What's New
1. **One download: the setup.** Releases now ship only `setup.exe`, which installs everything. The separate MSI and the portable zip are gone.

### Fixed
1. **A UAC prompt no longer drops the connection to the PC showing it.** Mouse movement that arrived in the instant the prompt opened, before the Secure Desktop helper took over, was refused by Windows, and that error closed every connection to the PC controlling it. That movement is now dropped and the connection stays up (issue #12).

### Documentation

### Groundwork
1. **UAC test on the simulated PC.** `SimPeer --uac` controls this PC and streams mouse movement at a UAC prompt the moment it opens, then reports whether the connection survived. It reproduced the drop on v0.5.3 and passes with the fix.

### Investigated, Not Yet Resolved

## v0.5.3 — Beta (2026-12-22) — Screens arranged like Windows, controllers follow you, UAC from any PC

**Summary:** Arrange every PC's screens like Windows' Display settings, and the pointer crosses exactly where screens touch. Game controllers follow you between PCs with rumble, settings sync across PCs, and UAC prompts and the lock screen can be answered from another PC. The setup now includes everything these need, takes over from Mouse Without Borders, and many bugs are fixed, including special keys staying on the wrong PC and UAC prompts disconnecting PCs. Debut advert: https://www.youtube.com/watch?v=F73ULg5uCxI

### What's New
1. **Settings sync across your PCs.** Change a setting on any PC and every connected PC follows: edge switching, wrap, corners, parking the pointer, relative movement, games keep the mouse, Gaming mode, clipboard and files, the pointer on mouseless PCs, keeping PCs awake, and controller sharing. The newest change wins, and a PC that was off catches up when it reconnects. A few stay per PC on purpose and are marked "This PC only": control of UAC prompts and the lock screen, the local network checks, and keyboard shortcuts.
2. **Arrange screens like Windows Display settings, across PCs.** Devices now shows every PC's monitors to scale. Drag another PC's screens anywhere around yours (above, below, beside, half along an edge); they snap so they touch, like Windows. The pointer crosses exactly where screens touch, and Identify shows each screen's PC and number on every PC. The arrangement is shared by all your PCs. It never changes any PC's Windows display settings: your own screens are fixed (lock icon) and arranged in Windows as usual; only other PCs' screens move. PCs on older versions keep the old left/right layout. See issue #18.
3. **Share controllers.** A controller plugged into one PC works on whichever PC your keyboard and mouse are on. Every PC that uses it has a virtual Xbox controller that stays plugged in. Only the active PC's copy moves; the others rest. Switching moves nothing, so games never see a controller unplug. Rumble goes back to the real controller. On the controller's own PC, HidHide hides the real one from games, so they only see the copy, and is put back when the app exits or is uninstalled. When you switch away, the previous PC's copy is set to rest, and a copy that hears nothing for 1.5 s rests by itself. On by default (Settings, Game controllers). Xbox-style (XInput) controllers only for now. Tested between two PCs in a real game. See issue #11.
4. **Control UAC prompts and the lock screen from other PCs.** A small Secure Desktop service, installed in Program Files by the setup, starts a helper on Windows' secure desktop while a UAC prompt or the lock screen is showing, so the mouse and keyboard keep working there, like Mouse Without Borders' service mode. Only input runs with system rights; everything else stays in the normal app. Press **Ctrl+Alt+End** while controlling another PC to raise Ctrl+Alt+Del on it (Ctrl+Alt+Del itself always acts on the PC your keyboard is on). On by default; the setup states the security trade-off, and the Windows policy it turns on for Ctrl+Alt+End, on a notice page before installing. Settings: Control UAC prompts and the lock screen. See issues #12 and #16.
5. **The installer replaces Mouse Without Borders.** It turns off PowerToys' Mouse Without Borders (restarting PowerToys, whose other tools stay as they were) and uninstalls the standalone Microsoft Garage version (Windows asks for admin rights once). On a silent install the standalone version is stopped but not removed.
6. **One setup program with every prerequisite.** `BorderlessComputing-<version>-x64-setup.exe` installs ViGEmBus (virtual controllers) and HidHide (hides a shared controller from games on its own PC) if they're missing, then the app. It asks for admin rights once, only when it installs them, and skips them when they're already present (for example from DSX or DS4Windows). HidHide may ask for a restart. The plain `.msi` is still available.

### Fixed
1. **Clearer, accurate wording throughout.** The PC you're controlling now says "Controlling" (it said "In control"); this PC no longer claims your keyboard and mouse are on it; "security key" and "code" are now one thing, the pairing code; Settings no longer claims every setting applies everywhere; Gaming mode no longer claims "3x faster"; wrap-around and controller sharing say what they cover; "Don't switch at corners" now also works with the screen arrangement; the tray's Help & Questions (which did nothing) opens the project page; the log menu item says where the log goes.
2. **An error dialog right after updating ("Could not load PresentationFramework").** The installer could start the app while Windows was still replacing its files; the window's components then failed to load for the rest of that run, and the error escaped as a crash dialog. The app now catches this and restarts itself once with its window open.
3. **Older versions disconnected from this one.** The new screen-layout messages were 64-byte packages, which an older version reads as 32 bytes, so the rest of each message corrupted its connection. They're now 32-byte packages that older versions simply skip. Tested against the v0.5.2 code.
4. **The app opens its window after installing.** It used to start silently in the tray. Starting with Windows still goes straight to the tray.
5. **Win, Ctrl, Alt, Alt+Tab and other keys acted on this PC while you controlled another.** Windows silently removes a keyboard or mouse hook that answers too slowly, and the hooks sent every key and mouse move over the network from inside the hook, which can stall over the internet link (and controller sharing used the same lock). The hooks now only queue input for a separate sender, and the app reinstalls them if Windows removes them anyway. The relay connection also no longer stops silently on an unexpected error.
6. **A UAC prompt or the lock screen disconnected every PC.** Without service mode, the app closed all its connections whenever another desktop became active, and reopening could then move to a different port and restart the internet link. It now stays connected, and the new Secure Desktop service lets you answer the prompt from another PC (see What's New). See issue #12.
7. **"Engine not ready" now logs its cause.** When the window can't read the app's state, the reason is written to the log (at most once a minute) instead of being dropped, so a report can include it.

### Groundwork
1. **Release builds are numbered per commit** (file version 0.5.3.N), so rebuilt setups always replace older files, and the MSI accepts upgrades within the same version.
2. **Compatibility test against v0.5.2.** The v0.5.2 simulated PC, built from its git tag, stays connected to this version and skips the new message types.
3. **Controller sharing feasibility (this PC, SCUF controller).** The app can read controllers in the background without taking them away from games (XInput and raw input). A ViGEmBus virtual controller appeared to games in 13 ms, read back exactly through XInput, and passed rumble back. HidHide hid the real controller from XInput and Windows.Gaming.Input apps while the app still saw it. Raw input isn't hidden by HidHide.

### Documentation
1. **Roadmap ideas recorded:** dragging windows across PCs (issue #13), your PCs as one modular computer, built on Windows' own network drives, RDP and similar where possible (issue #14), and a virtual monitor with screen streaming, so a PC without a working screen stays useful (issue #15). Windows 10 support was investigated and deferred: .NET's QUIC needs Windows 11 (issue #19).
2. **Wording audit.** Every on-screen claim checked against what the code does (see Fixed).
3. **Issue #10 confirmed.** On the second PC, the original Mouse Without Borders holding ports 15100/15101 was the cause. With 0.5.2 the PCs connected.
4. **Screen arrangement tested between two PCs.** The pointer crosses between two real PCs at the arranged positions, including onto a monitor that sits lower, with no jump (issue #18).
5. **Settings sync tested between two PCs.** A change on one real PC is followed by the other.

### Investigated, Not Yet Resolved
1. **Strict NATs on both sides.** Still no direct link when both PCs are behind symmetric NATs with random ports (for example two phone hotspots). One strict side, like the reference setup, connects fine. Relaying through another of your own PCs is the planned fix (issue #3).
2. **Mouse movement over lossy links.** Input still travels on reliable QUIC streams, so a lost packet briefly delays what's queued behind it (issue #4).
3. **Wheels, pedals and shifters.** Controller sharing covers Xbox-style controllers only; other devices need a signed virtual-device driver. Games that read controllers through raw input can still see the real controller (issue #11).
4. **Not yet tested between two PCs:** answering UAC prompts and the lock screen from another PC, and Ctrl+Alt+End (issues #12, #16). Each works on this PC against the simulated second PC or by its own checks.
5. **Uninstalling** removes the Secure Desktop service (verified); removing the Ctrl+Alt+End policy and the service's folder is fixed but not yet verified.

## v0.5.2 — Beta (2026-12-21) — Connects even when another app holds the ports

**Summary:** Fixes PCs stuck on "Internet connection is off" or "Looking for your PC". If another app (typically PowerToys' Mouse Without Borders, or the original) was using ports 15100/15101, Borderless Computing never opened its connections and never went online. It now moves to a free port pair, and it says on screen whenever something stops it from connecting.

### What's New
1. **The status is always visible.** The Add a PC dialog shows a live line: online and waiting, connecting, or what's wrong in plain words (for example "Another app may be using the ports", "Can't run in a Remote Desktop session", or "Direct links need Windows 11"). The Connection page shows the same.

### Fixed
1. **Stuck offline when ports 15100/15101 are taken.** The app now uses the next free pair (15200/15201, then 15300/15301, and so on). Linked PCs don't need matching ports.
2. **Internet connection silently never started.** It used to start only after the local connection ports opened. It now starts regardless, and the reason is recorded if something is wrong.


## v0.5.1 — Beta (2026-12-21) — Pairing that works, games that keep the mouse

**Summary:** Adding a PC is now one click: choose an open spot, then enter a code. PCs with the same code find each other on any network and join your layout by themselves. This fixes 0.5.0, where pairing could appear to do nothing. Games now keep the mouse: while a game has captured it, screen edges don't switch PCs, and games on the PC you're controlling get raw mouse movement. A new Gaming mode makes all of that react 3x faster.

### What's New
1. **Add a PC from an open spot.** Click an empty spot in your layout to open "Add a PC". It shows this PC's code to enter on the other one, a box for the other PC's code, and one-click buttons for PCs already found with your code. It closes by itself when the new PC appears.
2. **Easy codes.** New codes are 16 letters and digits, without look-alike characters, shown in groups of four. Spaces, dashes and lower case are fine when typing them. Existing keys keep working.
3. **Games keep the mouse (on by default).** While a game or app has confined or hidden the cursor, screen edges don't switch PCs, just like a normal mouse. Alt+Tab out, or hold your edge-switch key, to move on. Turn it off in Settings, Switching.
4. **Raw mouse movement for games on the other PC.** When a game on the PC you're controlling captures the mouse, that PC tells this one, which then sends raw relative movement (what games read) instead of screen positions. That PC also won't switch away at its edges until the game lets go.
5. **Gaming mode.** Runs the game-capture checks 3x as often (every 40 ms instead of 120, with 3x faster updates between PCs), so Alt+Tab and capture changes take effect sooner. Shown in the status chip when on.

### Fixed
1. **Pairing could appear to do nothing.** The internet connection was off by default, so PCs on different networks never found each other. And two PCs that did find each other never connected, because a PC was only dialled once it was in the layout and nothing added it. The internet connection is now on by default (0.5.0 installs are switched on once), entering a code turns it on, and PCs that link with your code are added to the layout automatically. A PC you remove stays removed until you add it back.

### Investigated, Not Yet Resolved
1. **Game handling not yet tried with real games.** The capture checks were verified with a confined cursor and the typing-hide case. Real games, especially exclusive-fullscreen and raw-input titles, still need testing (issues #7 and #8).


## v0.5.0 — Beta (2026-12-21) — First beta: across networks, new look

**Summary:** Borderless Computing starts as a direct fork of Mouse Without Borders from Microsoft PowerToys. It now builds and runs on its own, with no PowerToys install, runner or settings app. It can now also connect PCs on different networks directly, peer to peer, using a small Cloudflare Worker only to help them find each other. See the sections below for details.

### What's New
1. **All-new interface.** The 2009-era WinForms windows (layout grid, setup wizard, about box) are replaced by a modern WPF window in the Borderless Computing brand: dark navy with purple and orange, a custom title bar, Windows 11 rounded corners and smooth animations. **Devices** shows your PCs as cards you drag to arrange, with live status (connected, connecting, offline), how each one is reached, and a glow on the PC you're controlling. **Connection** turns the internet link on or off and shows relay, network and per-PC link status. It also holds the security key: copy, show, create new, or enter a key from another PC. **Settings** has every option in plain language, with animated switches. The tray menu uses the same dark styling. First run opens the Devices page with the key and three steps to add another PC, instead of the old wizard.
2. **Remove PCs from your layout.** Hover a PC card and a small round × appears in its corner, iOS-style. Clicking it asks "Remove …?" in a dialog that springs in, and explains that creating a new key blocks a removed PC for good.
3. **Installer.** `BorderlessComputing-0.5.0-beta-x64.msi` installs for the current user (no admin prompt) with the .NET runtime included, adds a Start menu shortcut, starts with Windows, launches when setup finishes, and closes a running copy before upgrading. A portable zip is also provided.
4. **Standalone build.** `BorderlessComputing.exe` and `BorderlessComputing.Helper.exe` build from `BorderlessComputing.slnx` with no PowerToys dependency.
5. **No telemetry.** All PowerToys telemetry calls are no-ops.
6. **Logo and app icon.** New Borderless Computing logo (`assets/logo.png`). The app and helper executables use the "BC" mark as their icon. The tray icon is a tight BC tile (`assets/tray.ico`, readable at 16 px), drawn at the system's tray size, with brand-coloured state markers: an orange outline while controlling all PCs, and purple, orange or red corner dots for clipboard activity and errors.
7. **Own identity.** Executable, named pipe, service and event names use Borderless Computing. Settings live in `%LOCALAPPDATA%\BorderlessComputing`. Received files go to `Desktop\Borderless Computing`.

### Fixed
1. **Settings saves could be silently lost.** Upstream's save retries never ran because the save helper swallowed the error, and MWB re-read its own saves, which collided with the next save. Saves now retry properly and our own writes aren't reloaded (issue #6).
2. **Clipboard and drag-and-drop helper didn't start.** The app still launched the PowerToys helper executable by name. It now starts `BorderlessComputing.Helper`.
3. **5-second delay on every tunnelled connection.** Tunnel addresses arrive as IPv4-mapped IPv6 on MWB's dual-stack listener and weren't recognised, so MWB waited on a reverse-DNS lookup.

### Groundwork
1. **Peer-to-peer transport (`src/BorderlessComputing.P2P`).** PCs on different networks can now connect directly. Each PC registers with the rendezvous Worker. Then the two PCs exchange their addresses in messages authenticated with the pairing key, hole-punch through their NATs (with port prediction when the other side's NAT is symmetric), and bring up a QUIC connection over the opened path. MWB's connections run inside that link unchanged, still protected by MWB's own pairing-key encryption. The QUIC certificate is pinned through the authenticated setup. Plain LAN use is unchanged. Off until `p2p.json` sets a relay URL. Covered by 13 tests, including a full run through a local copy of the relay, and verified with the real app against a simulated second PC. Not yet tested between two real PCs.
2. **Compatibility layer (`src/Compat`).** Trimmed copies of the PowerToys settings classes MWB uses, plus stand-ins for Group Policy (always "not configured"), telemetry and interop constants.
3. **Rendezvous Worker (`relay/`).** A Cloudflare Worker with one Durable Object per paired group. Devices connect over a hibernating WebSocket, see each other's presence and observed public IPs, and pass signalling messages to each other. Nothing else goes through it: input, clipboard and files never touch Cloudflare. Idle connections cost nothing (keep-alive pings are answered without waking the object). Cloudflare TURN is supported but off by default. Covered by 6 tests that run in the Workers runtime. Deployed to the Workers free tier at `https://borderless-computing-relay.officialk8.workers.dev`, and it is the app's built-in default relay (an empty relay setting falls back to it too). Verified with the end-to-end transport test and with the real app linking to a simulated PC through it.
4. **Simulated peer for single-PC testing (`src/BorderlessComputing.SimPeer`).** A headless second PC that joins over the P2P transport and speaks MWB's real wire protocol, logging the input it receives. The real app was tested against it end to end: switching, mouse, clicks, clipboard and reconnect (issue #5).
5. **UI library and preview tool.** `BorderlessComputing.UI` talks to the app only through a small engine interface (`IEngine`). `BorderlessComputing.UI.Preview` runs it with sample data, or renders every page to PNG for design review.

### Investigated, Not Yet Resolved
1. **Strict NATs on both sides.** Direct links fail when both PCs are behind symmetric NATs that pick random ports. The reference mobile-hotspot setup measured exactly that. Relaying through another of your own PCs is the planned fix (issue #3).
2. **Mouse movement over lossy links.** The tunnel carries all MWB traffic on reliable QUIC streams, so a lost packet briefly delays the mouse movements queued behind it (issue #4).

### Documentation
1. **README, NOTICE and LICENSE.** Upstream attribution (MIT, Microsoft), the pinned upstream commit, and a note that the project isn't affiliated with Borderless Gaming, Microsoft or PowerToys.
