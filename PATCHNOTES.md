# Patch Notes

## v0.5.6 — Beta (2026-12-24) — Administrator windows, connecting by name, liquid glass

**Summary:** Your other PCs can now control administrator windows: Task Manager, installers, driver questions. Much of what Mouse Without Borders could do and this app had lost is back: adding a PC by name without internet, PC addresses, fullscreen exceptions, changing shortcuts. The app moves to Program Files, the window becomes glass with a light mode, and the mouse in games on the other PC is steady, confirmed in a real game with the new virtual mouse driver. Most of the rest hasn't been checked between two real PCs yet.

### What's New
1. **Liquid glass.** The window is see-through: Windows blurs what's behind it, and the same cards, buttons and switches lie on it as softly lit glass. Nothing has moved or changed shape. Needs Windows 11 22H2 with transparency effects on; otherwise, and in contrast themes, it's solid.
2. **Light mode.** Settings > Appearance (this PC only): Windows, Dark or Light, and a **Glass tint** slider from clear to solid. The default follows Windows. The tray menu matches.
3. **A title bar** with the app's icon, its name and this PC's name, in the empty strip above the page.
4. **Wrap around works with the screen arrangement.** Past the outermost screen, the pointer comes back in at the far side: left and right, top and bottom. It only wraps from one PC to another, and not where another screen lies further that way. It was already switched on by default but did nothing, so it now starts working for anyone who left it on.
5. **Virtual mouse for games.** While a game holds the mouse, movement, buttons and the wheel go through a virtual HID mouse instead of injected input, like shared controllers do. The setup now includes the driver, FakerInput 0.1.1 (MIT), unless some version is already installed. It's signed by its publisher rather than Microsoft, so Windows may ask whether to install it. It's optional: without it, input is injected as before. Buttons held on it are released when you leave the PC or the app closes.
6. **Control administrator windows from other PCs.** Windows ignores mouse and keyboard input from a normal app over windows with more rights: Task Manager, installers, "do you trust this driver" questions. The Secure Desktop service now carries input there too, as Mouse Without Borders' service mode did. The same setting covers it: **Control UAC prompts, the lock screen and administrator windows** (issue #23). The service's helper follows whichever screen has the input, and releases anything still held if the app goes away.
7. **The app is in Program Files.** Only administrators can change it there, and the service takes input from no other copy. Installing and updating need administrator rights; the app itself still runs without them. The setup removes the old copy from your user folder and keeps your settings.
8. **Add a PC by name.** For PCs on one network without internet: give both the same code, then enter one PC's name on the other. It shows up in both layouts, unless you removed it there before (issue #24).
9. **Settings that were missing since Mouse Without Borders:** fixed addresses for PCs that can't be found by name, exceptions for fullscreen apps, status messages, and all keyboard shortcuts, including Ctrl+Alt+F1 to F4 or 1 to 4.
10. **Moving from PowerToys keeps your setup.** On a new install, the app starts with the key, layout and settings of PowerToys' Mouse Without Borders.
11. **Firewall rule for the app,** so PCs on the local network can connect without Windows asking. It only allows the local network.
12. **On a PC several people use,** only the person who set up control of the sign-in screen can change it. Before, the last one to run the app decided which PCs could reach the sign-in screen.

### Fixed
1. **Mouse in games on the other PC jittered and jumped back.** Upstream draws its own pointer whenever the real one is hidden. Over a game that hides its pointer, that window made Windows show the pointer again, which closed the window, and so on with every movement. Each round also made this PC think the game had let go of the mouse, so the controlling PC switched between movement and old positions. The drawn pointer now appears only on PCs with no mouse, never over a game, and can't take the focus or a click. A game's hold on the mouse no longer flickers (issue #8).
2. **Mouse froze for 10 ms or more at each key release** in games on the other PC, for example when letting go of W.
3. **Late bursts of old movement over the internet.** Movement is now sent at most every 4 ms, like controllers, with everything since the last packet added up.
4. **Pointer jumped when a game let go of the mouse.** The controlled PC now says where its pointer is.
5. **Pointer thrown to the middle of a screen** when crossing between PCs twice within a tenth of a second.
6. **Games that recentre the pointer are noticed** even on a PC with no mouse of its own.
7. **Keys stuck after a UAC prompt or the lock screen.** Ctrl, Alt, Shift and Win are reset when the secure desktop opens and closes, and keys held for the other PC are released.
8. **PCs on different ports connect on the local network.** A PC whose normal ports were taken moved to others, but PCs next to it kept calling the old ones. They now try the other ports, also for the clipboard (issue #24).
9. **Two rows work before you arrange any screens.** The pointer treated a two-row layout as one row.
10. **Clipboard and drag and drop with Mouse Without Borders still running.** Both apps' helper windows had the same title, so messages could reach the wrong one.
11. **Clipboard over the internet** when only the other PC's connection was up.
12. **Settings changed in the window are saved at once,** and layout changes connect right away.
13. **The drawn pointer on a PC with no mouse** also appears when Windows reports a virtual mouse, and its setting now belongs to each PC instead of syncing.
14. **Older security keys keep their letter case** when typed in. Only this app's own codes ignore it.
15. **The Secure Desktop service and the app check each other** before passing any input: each confirms who is at the other end of the connection. The app and the service also no longer load extra code named in a .NET environment variable.
16. **Control of the lock screen no longer has a time limit.** The service's helper used to stop after 30 minutes.
17. **Every package in the setup has the release's version.** They still said 0.5.3, and a rebuilt setup could contain an older package.
18. **HidHide keeps working after the move to Program Files.** The app registers its new location, and uninstalling removes the one it registered.
19. **"Pairing code doesn't match" stays on the PC's card** while its other ports are tried.
20. **Turning Transfer files back on** offers what's already copied again.
21. **A service setting left over from Mouse Without Borders is ignored.** It could make the app look for a service that doesn't exist here.
22. **The message for a PC that can't be found** now names the setting that helps: Settings > PC addresses.

### Documentation
1. **README rebuilt** around animated panels and live ones: the current release, downloads, releases and open issues update by themselves. New screenshots show the glass window in dark and light, Connection and Settings. The text and panels cover administrator windows, the new setup parts, adding by name, moving from PowerToys and what FakerInput means for security.
2. **The setup's notice** covers the move to Program Files, the firewall rule, administrator windows, and what FakerInput means for security.
3. **FakerInput credited** in NOTICE.md and the README, with its licence in the repository.
4. **Known issues #23 to #26 added,** and #8 updated.
5. **Developer guide** updated for the three installer packages.

### Groundwork
1. **More automated tests.** A new test project covers the mouse in games, wrapping, ports, pairing codes, two-row layouts, importing settings and spotting administrator windows (40 tests). The Secure Desktop tests now also check who may connect and that held keys are released.
2. **Installer split in two for the app:** one package for Program Files, and a small one per user for the Start menu, starting with Windows and the first launch, so the app never starts with administrator rights.
3. **The release script always rebuilds every package** and pins FakerInput by its checksum.
4. **The design preview** renders light mode, any glass tint and the whole Settings page.
5. **Live README panels** are drawn by a GitHub workflow into their own branch, `readme-live`.

### Investigated, Not Yet Resolved
1. **The setup's upgrade paths haven't been checked one by one.** Check a fresh install, an upgrade, a PC that already has FakerInput, answering no to its prompt, and that upgrading on a second PC works like on the first. Upgrading from v0.5.5 is confirmed on one PC: the app moved to Program Files, the old copy is gone, there's one entry each in the Start menu and startup apps, and the app runs without administrator rights.
2. **The mouse in games is confirmed in one report, with the FakerInput driver installed** (issue #8). Without the driver, and in other games, it still needs a check. Both PCs need this version for the game fixes. Games that read raw input without recentring the pointer are still missed on a PC with no mouse.
3. **UAC prompts from another PC are confirmed with the rewritten service.** Administrator windows and the lock screen seem to work but aren't confirmed yet, and adding by name still needs a check on two PCs (issues #23 and #24).
4. **An administrator window in front on the PC you're sitting at** may stop switching and shortcuts until you click another window, because Windows doesn't show its input to normal apps (issue #25).
5. **A malicious program already running as you** may still be able to misuse the app to reach administrator windows. The setup's notice says so.
6. **FakerInput doesn't restrict who may use it,** so any program running on the PC could probably send mouse and keyboard input through it that Windows treats as real. The setup's notice says so, and it's optional. Its repository was archived in August 2026; a fork, [k8se10/FakerInput](https://github.com/k8se10/FakerInput), is where a restricted version will be made (issue #26).

## v0.5.5 — Beta (2026-12-23) — Sign in from your other PCs, Ctrl+Alt+End after upgrades

**Summary:** A PC at its sign-in screen can now be controlled from your other PCs, so you can sign in to it after a boot or restart without its own keyboard, like Mouse Without Borders' service allowed. Ctrl+Alt+End works again on PCs that were upgraded. Both are tested against the simulated PC; the sign-in screen hasn't been tried on a real one yet.

### What's New
1. **Sign in to a PC from your other PCs.** At the sign-in screen after a boot, a restart or signing out, the app isn't running yet, so nothing on that PC could connect. The Secure Desktop service now runs a small sign-in agent while nobody is signed in: it joins your other PCs with your pairing code, on the local network or over the internet, takes mouse and keyboard input only, and hands over to the app when you sign in. Ctrl+Alt+End raises Ctrl+Alt+Del there too. It works from the first start after the app has run once with this version, and follows **Control UAC prompts and the lock screen**. The setup adds a firewall rule for paired PCs on the local network. See issue #22.

### Fixed
1. **Ctrl+Alt+End works again after an upgrade.** Windows only lets a service raise Ctrl+Alt+Del when the `SoftwareSASGeneration` policy allows it. The setup set that policy only if it wasn't set already, so upgrading skipped it and removing the old version deleted it, and Ctrl+Alt+End did nothing. The setup now keeps it across upgrades, and if the policy is missing the service refuses and the app's log says why, instead of reporting success (issue #16).

### Documentation
1. **Tested between two PCs.** Answering a UAC prompt on the other PC with the connection staying up (issue #12), and v0.5.4's sounds, switch glow and tray icon.

### Groundwork
1. **Sign-in agent tested against the simulated PC.** A new test starts the real sign-in agent (with a recording input target) and the simulated PC on a local relay with a throwaway pairing code. The simulated PC hole-punches to the agent, pairs, and sends mouse moves, a click, a key and Ctrl+Alt+End: the agent injects them, raises Ctrl+Alt+Del instead of typing End, and says goodbye when it stops. `SimPeer --input` sends that input script; `--cad` sends only Ctrl+Alt+End.

### Investigated, Not Yet Resolved
1. **Not yet tested at a real sign-in screen.** The agent builds and its 15 tests pass on Windows, including one through the internet tunnel against the simulated PC. Running as SYSTEM on the sign-in screen after a boot, the installer's firewall rule, and links between two real PCs still need a check (issue #22).

## v0.5.4 — Beta (2026-12-22) — Sound and motion, settings that stay put, UAC that stays connected

**Summary:** The app has sound and motion: short original sounds for connections, switching, clipboard and files and the window, a glow where the pointer arrives, a livelier tray icon and animation throughout the window. Settings can no longer be wiped by an unlucky read, the window no longer gets stuck on "Engine not ready" after an upgrade, and a UAC prompt no longer drops the connection. Releases are now one setup.exe.

### What's New
1. **Sounds.** Short sounds made for the app: a rising chime when a PC connects and a falling one when it leaves (quiet through quick reconnects), a soft tick when the pointer crosses to another PC, a pop when clipboard data or a file arrives on the PC you're using, and clicks, switch blips and success or error tones in the window. They're generated by the app, play on the PC you're at, and never run inside the input hooks. Turn them off under Settings > Sound and motion (this PC only).
2. **A glow where the pointer arrives.** When control comes to a PC, a brief brand-coloured glow shows the screen edge the pointer came in through, or a ring around it after a hotkey switch. It's click-through, never takes focus, and isn't shown over fullscreen apps or games. Its own switch is under Sound and motion (this PC only).
3. **A livelier tray icon.** An arc circles the icon while a PC is being reached, a numbered badge shows which PC you're controlling, and the tooltip names it.
4. **More animation in the window.** Buttons press in and spring back, switches squish, cards lift on hover, a PC that connects pings and its monitor pops, the Controlling badge pops in, the status chip fades between colours and its text rises in, nav items slide, setting rows fade their highlight, and dragged screens glide into their snapped place and flash as they land.
5. **One download: the setup.** Releases now ship only `setup.exe`, which installs everything. The separate MSI and the portable zip are gone.

### Fixed
1. **A UAC prompt no longer drops the connection to the PC showing it.** Mouse movement that arrived in the instant the prompt opened, before the Secure Desktop helper took over, was refused by Windows, and that error closed every connection to the PC controlling it. That movement is now dropped and the connection stays up (issue #12).
2. **Settings can't be wiped by a read during a save.** Settings were rewritten in place, and anything reading the file mid-write (the app's own file watcher, or a second copy) failed to parse it and replaced every setting, including the PCs and the pairing code, with defaults. Saves now write a new file and swap it in, a file that doesn't parse is retried, and a really broken one is kept as `settings.json.broken-<time>` before defaults are used (issue #21).
3. **No more "Engine not ready" after an upgrade.** Started by the installer while Windows Installer was still finishing, the app could fail to load part of .NET, and that failure lasted until it was restarted by hand. The app now waits for Windows Installer to finish before starting, and if part of it still fails to load it restarts itself once. The window's error is now logged too (issue #20).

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
