# Known Issues

| Issue | Title | Status |
|---|---|---|
| #1 | Service mode not wired up | Resolved |
| #2 | Peer pipe signing check falls back to "unsigned is fine" | Open |
| #3 | No direct path when both NATs are symmetric with random ports | Open |
| #4 | Mouse moves share a reliable stream with everything else | Open |
| #5 | P2P transport not yet verified between two real PCs | Resolved |
| #6 | Settings saves silently lost; own saves re-read and raced | Resolved |
| #7 | Respect mouse capture: games shouldn't switch PCs at the edge (v0.5.1) | Partially Resolved |
| #8 | Game input on the controlled PC (v0.5.1) | Partially Resolved |
| #9 | v0.5.0: pairing appeared to do nothing | Resolved |
| #10 | Stuck offline when another app holds ports 15100/15101 | Resolved |
| #11 | Controller sharing: limits and verification | Partially Resolved |
| #12 | UAC prompt on a controlled PC disconnects it | Resolved |
| #13 | Drag windows across PCs | Roadmap Idea |
| #14 | Your PCs as one modular computer | Roadmap Idea |
| #15 | Virtual monitor and screen streaming | Roadmap Idea |
| #16 | Ctrl+Alt+Del can't be sent to another PC | Partially Resolved |
| #17 | Special keys stayed on the controlling PC | Resolved |
| #18 | Layout by monitors, like Windows display settings | Resolved |
| #19 | Windows 10: no internet links | Deferred |
| #20 | "Engine not ready" after an upgrade | Resolved |
| #21 | Settings reset to defaults | Resolved |
| #22 | No control at the sign-in screen after a boot | Partially Resolved |
| #23 | Administrator windows couldn't be controlled from another PC | Partially Resolved |
| #24 | PCs on one network couldn't pair without the relay, or on different ports | Partially Resolved |
| #25 | Switching while an administrator window is in front on the controlling PC | Investigating |
| #26 | FakerInput accepts input from any program | Open |

---

## issue #1 — Service mode not wired up

**Status:** Resolved

**Resolved in v0.5.3 by replacement:** the much smaller Secure Desktop service (`src/BorderlessComputing.SecureDesktop`, issue #12) handles UAC prompts and the lock screen; it only injects input on the secure desktop instead of running the whole app as SYSTEM. The forked `src/BorderlessComputing.Service` stays unused.

**Gap found (2026-12-23):** that replacement only covered a session with someone signed in. The sign-in screen after a boot is issue #22.

**History:** `src/BorderlessComputing.Service` (forked MWB service, used for the logon and secure desktop) was copied without a project file and never built; `UseService` mode fell back to normal mode, as upstream does when the service is missing.

## issue #2 — Peer pipe signing check falls back to "unsigned is fine"

**Status:** Open

`src/Compat/Settings/NamedPipePeerVerification.cs` accepts unsigned peers when our own executable is unsigned, which is the case for every build today. That matches upstream's behaviour for unsigned dev builds. When release builds are code-signed, the policy must check for our own signer, not Microsoft's (a TODO is in place).

## issue #3 — No direct path when both NATs are symmetric with random ports

**Status:** Open

Hole punching needs at least one side whose NAT keeps the same public port for every destination ("cone"), or whose port changes predictably. The reference test setup (phone hotspot over Wi-Fi → PC → Internet Connection Sharing) measured a symmetric NAT with random port allocation (STUN port deltas of -37404 and -54914 between two probes on 2026-12-21). From there, a direct link only forms toward a peer whose NAT accepts packets from new ports (full-cone or address-restricted). Two such strict NATs can't punch at all.

Planned fixes, all on the peers (Cloudflare stays rendezvous-only):
1. Relaying through another of the user's own PCs that has better connectivity.
2. Router port mapping (UPnP IGD / NAT-PMP / PCP) where the router supports it.
3. Birthday-style punching (many sockets on the strict side) toward port-restricted cone peers.
4. Cloudflare TURN only as the opt-in last resort.

## issue #4 — Mouse moves share a reliable stream with everything else

**Status:** Open

The tunnel carries each MWB connection as one reliable, ordered QUIC stream. On a lossy link (the reference hotspot setup), a lost packet holds back the mouse packets behind it for about one round trip. The planned fix is a separate loss-tolerant, latest-wins path for mouse movement. `System.Net.Quic` doesn't expose QUIC datagrams yet, so this needs either a side channel or a newer API.

## issue #5 — P2P transport not yet verified between two real PCs

**Status:** Resolved

**2026-12-21, single-PC test with a simulated peer.** The real `BorderlessComputing.exe` ran on the dev PC against `BorderlessComputing.SimPeer`, a headless second PC that speaks MWB's real protocol (it compiles MWB's own packet and `AuthenticatedStream` sources), through a local `cf dev` relay. Verified: relay discovery, authenticated hole punch (about 0.1 s), QUIC link (about 0.25 s), MWB's encrypted handshake in both directions (about 50 ms), switching at the screen edge in both directions, mouse moves and clicks reaching the peer, `ReleaseAllKeys` on switching back, clipboard text push, and automatic reconnect after an app restart (about 0.5 s). Still to verify: keyboard input, a second real PC, a real internet path (the test used a same-machine LAN candidate), and the reference hotspot setup.

The transport passes 13 automated tests: unit tests, a real hole punch plus QUIC loopback, certificate-pinning rejection, and a full two-manager run through a local copy of the relay that tunnels a socket end to end. The app-level path (MWB dialling a peer through the tunnel, switching machines, clipboard) has not run between two real machines yet. Per the production-readiness rules, it isn't done until it has, including on the reference hotspot setup.

**To test:** deploy the relay, then on both PCs set `%LOCALAPPDATA%\BorderlessComputing\p2p.json` to `{"enabled": true, "relayUrl": "https://<relay>"}`. Use the same security key on both and add each PC's name to the other's machine matrix, as with normal MWB.

## issue #6 — Settings saves silently lost; own saves re-read and raced

**Status:** Resolved

**Root cause (upstream).** `Settings.SaveSettingsToJson` retries a failed write up to 5 times, but it called `SettingsUtils.SaveSettings`, which logs and swallows `IOException`. The retry loop never ran, and a save that hit a sharing violation was lost. MWB's settings watcher also re-read the file after every one of its own saves. With heartbeats saving every couple of seconds, that read kept colliding with the next write (41 failures in 40 s), and a reload could restore an older layout (seen as an empty machine matrix).

**Fix (2026-12-21, `Class/Setting.cs`, marked `// Borderless Computing:`).** Saves use `SaveSettingsOrThrow`, so the existing retries work. The watcher skips reloading when the file matches the JSON we last wrote, and still reloads external edits. Result: 2 transient failures in 40 s, both retried. A candidate to propose upstream.

## issue #7 — Respect mouse capture: games shouldn't switch PCs at the edge (v0.5.1)

**Status:** Partially Resolved

**Implemented (v0.5.1, `Class/MouseCapture.cs`).** Edge switching out of this PC is blocked while the foreground app (not this app, the desktop or the shell) holds the mouse: either the cursor is confined (`GetClipCursor` smaller than the virtual screen), or it has stayed hidden while a mouse is present (`GetCursorInfo`; at least 300 ms, or 100 ms in Gaming mode, so Windows' hide-while-typing doesn't count). Holding the edge-switch key (Ctrl/Shift mode) still forces a switch. The hotkeys are unaffected. Setting: "Games keep the mouse" (`RespectMouseCapture`, default on). Verified with a real confined cursor and the typing-hide case on the dev PC. **Not yet tried with real games** (exclusive fullscreen, raw input).

**Problem (inherited from upstream MWB).** MWB treats every screen edge as a place to switch PCs, even when the foreground app has captured or confined the mouse. Games (relative/raw input, confined cursor) switch to the other PC mid-game when the cursor reaches an edge.

**Wanted behaviour (user's direction, 2026-12-21): "make it just like a normal mouse."** If an app has captured the mouse, edge switching is off. The user leaves the game the normal Windows way (Alt+Tab, Win key, the game releasing the cursor), and switching works again as soon as the capture ends. The switch hotkeys still work while captured. Never trap the mouse: the moment capture ends, normal behaviour returns.

**Likely signals to check (verify each before relying on it):** `GetClipCursor` returning a rectangle smaller than the virtual screen (the cursor is confined); the foreground GUI thread's capture window (`GetGUIThreadInfo` `hwndCapture`); the cursor being hidden (`GetCursorInfo`) while the foreground app is active. Upstream's existing `DisableEasyMouseWhenForegroundWindowIsFullscreen` (fullscreen-only, with an excluded-apps list) is the natural place to extend.

## issue #8 — Game input on the controlled PC (v0.5.1)

**Status:** Partially Resolved

**Implemented (v0.5.1).** The controlled PC reports its capture state to the controlling PC with a new package type (`PackageType.CaptureState` = 60, `Md.X` 1 or 0) whenever it changes, and every second while you control it (every 333 ms in Gaming mode). While it's "held", the controlling PC sends relative movement (the existing `MOVE_MOUSE_RELATIVE` encoding) and leaves edge decisions to the controlled PC, which doesn't switch away while captured. A 0.5.0 PC ignores the unknown package. **Not yet tried with real games.** Known gap: when the game lets go, the cursor may jump to where the controlling PC thinks it is, because absolute and relative positions aren't synced.

**Round 2 (2026-12-23), user report: jitter, draw/undraw, backtracking.** Found by reading the code; not reproduced here. `CustomCursor.ShowFakeMouseCursor` ran after every mouse packet and drew a topmost, focus-taking window 1 pixel from any hidden pointer. Over a game: pointer hidden, window shown under it, Windows shows the pointer, window closed, pointer hidden. `MouseCapture.Detect` saw the same flicker, so `CaptureState` flipped and the controlling PC alternated relative movement with stale absolute positions. Also found: `HookSender` slept 10 ms after each key release on the thread that sends movement. Fixes: `MouseCaptureLogic.cs` (hold with a 250 ms release, recentre detection, packet merging), `CustomCursor`, `HookSender`, `ScreenLayout.SyncPosition`, optional `VirtualMouse` (FakerInput, MIT). **To test:** a mouse-look game on the other PC, with and without FakerInput, on both the local network and the internet.

**Round 3 (2026-12-24, v0.5.6), user report: "great in game now with the new mouse driver".** Confirmed in a real game with FakerInput installed. Still to check: games without FakerInput, other games (raw input without recentring), and a controlled PC with no mouse.

**Problem.** Playing a game on the *other* PC through Borderless Computing works poorly. MWB sends absolute positions by default, while games read relative/raw motion. "Relative mouse movement" exists but isn't tuned for games. Needs investigation: how injected input reaches raw-input games, whether relative mode should switch on automatically when the controlled PC's foreground app captures the mouse (the same signals as issue #7), and the latency of the reliable stream (issue #4).

## issue #9 — v0.5.0: pairing appeared to do nothing

**Status:** Resolved

Two bugs together. 1) "Connect over the internet" defaulted to off, so PCs on different networks never met at the relay. 2) MWB only dials PCs listed in its layout, and the new UI had no way to add one (upstream's wizard asked for the other PC's name), so even linked PCs never connected. Fixed in v0.5.1: internet on by default (with a one-time migration of 0.5.0 configs), entering a code turns it on, linked PCs are added to the layout automatically (`P2PIntegration.OnPeerLinked`), and removed PCs are remembered (`p2p.json` `ignoredPeers`).

## issue #10 — Stuck offline when another app holds ports 15100/15101

**Status:** Resolved

**Symptom (user report, 2026-12-21, second PC on 0.5.1):** the Connection page showed "Internet connection is off", the Add a PC dialog sat on "Looking for your PC", and the Worker's logs showed that PC never reached the relay. The installer bundles every dependency (checked: all native imports, msquic included, resolve to bundled files or core Windows DLLs).

**Cause:** upstream retries a busy port forever. With PowerToys' MWB (or the original) on 15100/15101, `SocketStuff` never opened, and P2P only started after it did.

**Fix (v0.5.2):** `P2PIntegration.ChooseTcpPort` picks the next free pair (step 100). P2P starts whether or not the local sockets open. `LocalProblem` (port failure, Remote Desktop) and `TunnelStatus.Problem` (no QUIC, i.e. Windows 10) are shown in the UI. Reproduced on the dev PC by holding 15100/15101: 0.5.2 switched to 15200/15201 and reached the relay 0.4 s after start.

**Round 2 (2026-12-21):** confirmed by the user: Mouse Without Borders was running on the second PC. After installing 0.5.2 the two PCs connected. Follow-up in v0.5.3: the installer runs `BorderlessComputing.exe --replace-mwb` (`Class/MwbTakeover.cs`) to turn off PowerToys' MWB (`enabled.MouseWithoutBorders` in `%LOCALAPPDATA%\Microsoft\PowerToys\settings.json`, with the PowerToys runner stopped first and restarted after, since it rewrites that file from memory) and to uninstall the standalone Garage MWB (`msiexec /x`, elevated, after this install releases the Windows Installer lock).

## issue #11 — Controller sharing: limits and verification

**Status:** Partially Resolved

Built in v0.5.3 (`Class/GamepadShare.cs`, `Class/HidHideControl.cs`, packets 61-63). Works for Xbox-style (XInput) controllers.

Still open:
- **Wheels, pedals, shifters and other DirectInput/HID devices** aren't shared yet. They need a virtual HID device on the receiving PC, which needs our own signed driver (planned through OSSign).
- **Raw input isn't hidden by HidHide.** Games that read controllers through raw input (some SDL-based ones) can still see the real controller next to its copy.
- **Peers on 0.5.2 or older** log "Invalid package received!" for the new packets. Harmless, and it stops once every PC runs 0.5.3.
- **Without HidHide,** games on the controller's own PC also see the real controller while another PC is active. Settings says so.

**Round 1 (2026-12-21, dev PC, SCUF controller, SimPeer --gamepad over the live relay):** a remote controller appeared to games as a virtual pad 0.3 s after its first state, with exact values (A held, right trigger 200, moving stick). It rested 1.5 s after the remote went silent. With the simulated PC active, 1,678 states in 6 s went there, and games here saw the local copy at exact rest within 50 ms of the switch and live again within 20 ms of the switch back. HidHide hid all three levels of the SCUF (HID, its USB interface, its XUSB device), so games saw only the copy. Every hidden device was restored on exit, after a forced close (on the next start), and by the uninstaller. Bugs found and fixed before release: the app copied its own virtual controllers (their XInput slots weren't yet known as ours), only the HID side was hidden (XInput reads the XUSB device two levels up), and the setup cached already-installed prerequisites, which needed admin rights for nothing.

## issue #12 — UAC prompt on a controlled PC disconnects it

**Status:** Resolved

**Symptom (user report, 2026-12-21):** a UAC prompt on the remote PC (k8streampc, 0.5.2) disconnected it from Borderless Computing altogether.

**Cause:** upstream MWB closes every connection when its desktop stops being the active one (`frmScreen.HelperTimer_Tick`, detected by `GetCursorPos` failing on the secure desktop), so the service can start a copy on the secure desktop that uses the same ports. Service mode isn't built in this fork (issue #1, `Program.cs` forces `UseService` off), so nothing took over and every PC dropped until the prompt closed. Our 0.5.2 port fallback made it worse: on reopen, MWB's own just-closed connections could still hold 15100, the exclusive bind test read that as another app, and the app moved to 15200, which restarts the internet link.

**Fix (v0.5.3):** without service mode, the app keeps its connections while another desktop is active, and the port is chosen once per run with a non-exclusive bind test. Not yet verified on the remote PC.

**Round 2 (v0.5.3):** the Secure Desktop service (`src/BorderlessComputing.SecureDesktop`, LocalSystem, Program Files) starts a helper on the secure desktop; the app forwards input to it over a local pipe. Installed and running on the dev PC; not yet tested against a real UAC prompt on a controlled PC.

**Still open:** verifying it on the stream PC.

**Round 2 (2026-12-21, two real PCs):** the user tested a controller shared from the dev PC to their stream PC in a real game: "awesome low latency and practically seamless".

**Round (2026-12-22, two real PCs): still dropped.** The stream PC's log: "Staying connected" at the prompt, then 160 ms later `InputInjector.InjectMouseInput` threw `UnauthorizedAccessException` for a mouse move from the other PC, before the Secure Desktop helper connected (20 ms later). The exception escaped `Receiver.ProcessPackage` into `RunTcpConnection`, which closed both connections to the controlling PC. Fix: `InputSimulation.SendInputEx` catches it, drops that movement (logged at most every 10 s) and falls back to SendInput. Not yet re-tested between two PCs.

**Round (2026-12-22, v0.5.4, two real PCs): verified.** With v0.5.4 on both PCs, a UAC prompt on the controlled PC is answered from the other PC and the connection stays up (user: works).

## issue #13 — Drag windows across PCs

**Status:** Roadmap Idea

Suggested by the user (2026-12-21): drag a window off one PC's screen and have it carry on on the next PC, "within reason". Each PC runs its own apps, so the window can't literally move. Possible shapes: stream the window's pixels to the other PC and send input back (a remote window), or reopen the same document or URL there (handoff) for apps that support it. Builds on the existing P2P link.

## issue #14 — Your PCs as one modular computer

**Status:** Roadmap Idea

Suggested by the user (2026-12-21): consolidate all your PCs into one large, modular "mega PC". Each keeps its own OS, but together they act as one machine, as long as they're on and networked. Building blocks this project already has or plans: one mouse, keyboard and clipboard (done), shared game controllers (v0.5.3), file transfer, windows across PCs (issue #13). Later layers could include shared audio, a launcher that runs an app on whichever PC suits it, and shared storage. Each layer stays peer-to-peer, per the locked architecture.

**Design note (user, 2026-12-21):** Windows already has much of the plumbing (network drives, SMB shares, RDP and RemoteApp, audio redirection). Prefer using it over rebuilding it. Borderless Computing's part is making it work across networks over the direct link, and setting it up automatically. To verify before relying on it: SMB client alternative ports on Windows 11 (to route SMB through the tunnel), and RemoteApp on client editions (unofficial).

## issue #15 — Virtual monitor and screen streaming

**Status:** Roadmap Idea

Suggested by the user (2026-12-22): a "better Moonlight". A PC with no working screen (for example a laptop with a broken display, or a headless PC) gets a virtual monitor, and its picture is shown on another of your PCs. You keep using it with the shared mouse, keyboard and controllers. It gives hardware a purpose again even when its screen is gone.

Pieces to check before building:
- **Virtual monitor:** Windows' Indirect Display Driver model (IddCx) creates a monitor with no hardware. That needs a signed driver: ours via OSSign, or an existing open-source one (license to read first).
- **Capture and encode:** Windows.Graphics.Capture or DXGI Desktop Duplication, with hardware video encoding (NVENC, AMF, Quick Sync through Media Foundation).
- **Transport:** the existing direct P2P link, with a loss-tolerant video path (related to issue #4).
- **Relation to issues #13 and #14:** the same streaming could later show single windows (#13).

**Issue #1 update (2026-12-22):** upstream's service (`src/BorderlessComputing.Service`) is replaced by the much smaller Secure Desktop service (issue #12), which only injects input on the secure desktop instead of running the whole app as SYSTEM.

## issue #16 — Ctrl+Alt+Del can't be sent to another PC

**Status:** Partially Resolved

Ctrl+Alt+Del is Windows' secure attention sequence. No app can intercept it, so it always acts on the PC the keyboard is on, and injected keystrokes can't raise it on another PC. Only a SYSTEM service can, through `SendSAS`. Mouse Without Borders used Ctrl+Alt+End on the controlling PC for this; upstream's code for it (`InputSimulation.InputProcessKeyEx`, `VK.END`) still starts the old, uninstalled service, so it does nothing. **Fix (v0.5.3):** on Ctrl+Alt+End, the controlled PC asks the Secure Desktop service (issue #12) to call `SendSAS`. Windows only honours that from a service when the `SoftwareSASGeneration` policy allows services, so the Secure Desktop MSI sets it to 1 (Services) if it isn't configured, and removes it on uninstall. The setup's notice page says so. Not yet tested on a controlled PC.

**Round (2026-12-23, v0.5.5): no-op after upgrading.** The user found Ctrl+Alt+End did nothing on the upgraded stream PC, while it worked on the dev PC against the simulated PC. Cause: Windows ignores `SendSAS` from a service unless `SoftwareSASGeneration` allows services, and the Secure Desktop MSI set it only when it wasn't set, so an upgrade skipped it and removing the old version deleted it. Fix: the policy component also installs on upgrades (`WIX_UPGRADE_DETECTED`), and the service checks the policy first, refusing with a logged reason (the app logs it too) instead of reporting success. Not yet re-tested between two PCs.

## issue #17 — Special keys stayed on the controlling PC

**Status:** Resolved

**Symptom (user, 2026-12-21/22):** Win, Ctrl, Alt and Alt+Tab acted on the controlling PC while another PC was active. Ordinary keys sometimes did too.

**Cause:** Windows silently removes a low-level hook that misses its deadline. Upstream sent each packet from inside the hook (`SkSend`: a lock plus a socket write). Over the P2P tunnel that write can stall, and the controller-sharing thread sends through the same lock. Once removed, nothing reinstalled the hooks while the link stayed up. A separate probe hook confirmed Windows (build 26300) still delivers these keys to low-level hooks.

**Fix (v0.5.3):** `Class/HookSender.cs`: the hooks queue packets for one sender thread, and a watchdog (`GetLastInputInfo` against the hook call count) reinstalls removed hooks. Verified with synthesized keys: after Ctrl+Alt+F1, every Win, Ctrl, Alt and Alt+Tab event was sent to the stream PC and swallowed locally. The key trace (`InputHook.TraceSpecialKey`, first 200 events) stays in the beta for now.

## issue #18 — Layout by monitors, like Windows display settings

**Status:** Resolved

**Request (user, 2026-12-22):** a proper layout setup showing every connected PC and its monitor setup, so you define exactly where each other PC's screens go, not just left or right. "Exactly how Windows settings does it but for multiple PCs."

**Design (agreed):**
- Each PC reports its monitors (bounds, scaling, primary) and resends on display changes.
- The layout editor draws every monitor of every PC to scale, labelled and coloured by PC. You drag a PC's monitor group anywhere; on release it snaps edge-to-edge like Windows, so screens always touch. An Identify button shows monitor numbers on every PC.
- A PC's own monitor arrangement comes from its Windows settings; the editor only places PCs relative to each other.
- Switching is by geometry: leaving a monitor edge goes to whichever monitor (any PC) touches that edge at that point, at the matching position, adjusted for scaling.
- One layout shared by all PCs. MWB's machine matrix stays as the fallback for peers on older versions.

**Decisions:** keep MWB's 4 PCs for now; ship in v0.5.3.

**Built (v0.5.3):** `Class/ScreenLayout.cs` (monitor reports, packet 64; shared offsets, packet 65, revisioned; one canvas cursor clamped to every PC's monitors; Don't switch at corners honoured), `Class/IdentifyOverlay.cs` (packet 66), `Controls/ScreenLayoutEditor.cs` (drag, snap edge-to-edge; this PC's screens fixed). All three packets are 32 bytes so older versions skip them (a 64-byte first version disconnected them; fixed and tested against the v0.5.2 SimPeer). Falls back to the grid while a connected PC hasn't reported monitors.

**Round 2 (2026-12-22): verified between two real PCs.** The dev PC and the stream PC, with the stream PC's monitor placed lower: the pointer crosses at the arranged position like one PC, with no jump up or down (user: "its perfect").

## issue #19 — Windows 10: no internet links

**Status:** Deferred

.NET's QUIC refuses to run on Windows 10 (`System.Net.Quic` checks for a minimum Windows build and for Schannel TLS 1.3), so direct internet links need Windows 11. Same-network use over MWB's TCP is unaffected. A fallback transport (KCP over the hole-punched UDP path) was proposed; the user decided to drop Windows 10 support for now (2026-12-22).


## issue #20 — "Engine not ready" after an upgrade

**Status:** Resolved

**Symptom (user, 2026-12-22):** after installing an update, the window said "Engine not ready", showed empty pages and no version, and the settings looked missing.

**Cause:** the window's state read (`UiEngineAdapter.GetSnapshot`) threw, and the view model swallowed it without logging. With logging added, the next upgrade showed it: `TypeInitializationException` for `GamepadShare`, from `FileNotFoundException: System.Security.Cryptography`. The app was started (`--show`) while Windows Installer was still finishing, a .NET library was briefly unavailable, and a type that fails to initialise stays failed for the process's lifetime. Same family as the PresentationFramework error after upgrades (`UiHost`).

**Fix (v0.5.4):** with `--show`, `Program` waits (up to 60 s) for the `Global\_MSIExecute` mutex to go away before starting. If a snapshot still fails with a load error, `UiHost.RestartAfterLoadFailure` restarts the app once (`--restarted` stops a loop). Snapshot failures are logged at most once a minute. Verified that the failure is now logged; the wait and restart are new.

## issue #21 — Settings reset to defaults

**Status:** Resolved

**Cause (found 2026-12-22 while checking issue #20):** `SettingsUtils` (vendored from PowerToys) wrote `settings.json` in place, and `GetSettingsOrDefault` treated a file that didn't parse as corrupt: it wrote defaults over it. A read that caught a save mid-write (the app's own file watcher, or the installer's `--replace-mwb` copy starting at the same moment as the app) could therefore wipe the PCs, options and pairing code. The repeated "file is being used by another process" save errors in the log were the visible side of the same race; those saves retry and were harmless on their own.

**Fix (v0.5.4):** saves write a temporary file and move it over `settings.json`, so readers see the old or the new file, never half of one. A parse failure is retried 5 times, and a file that's really broken is copied to `settings.json.broken-<time>` before defaults are written. Verified on the dev PC that an upgrade keeps every setting and leaves no temporary files.

**Issue #5, round 2 (2026-12-21/22):** verified between two real PCs over a real internet path: the dev PC, behind the reference hotspot chain (symmetric NAT), links directly with the stream PC ("Connecting QUIC to k8streampc over a direct internet path ... Direct link is up"), with switching, keyboard, mouse and controller sharing in daily use.

## issue #22 — No control at the sign-in screen after a boot

**Status:** Partially Resolved

**Symptom (user, 2026-12-23):** on first boot the PC can't be signed in to from another PC, as it can with the original Mouse Without Borders.

**Cause:** all networking is in the app, and the app starts from `HKCU\...\Run`, after sign-in. The Secure Desktop service starts at boot, but only acted when the app asked it to, and refused when no user was signed in. The setup also removes Mouse Without Borders, whose service covered this.

**Why not upstream's service:** PowerToys registers it as a manual-start service; the app would run as SYSTEM from `%LOCALAPPDATA%`, which any program running as the user can change; and as SYSTEM the app only accepts a pairing code encrypted for SYSTEM and needs a signed-in user to read settings.

**Fix:**
- `SignInProfilePublisher` (app) sends the service what an agent needs whenever it changes: pairing code, PC name and ID, port, layout, name-to-address mappings, relay. The pipe's server must be in session 0.
- `ProfileStore` (service) keeps it encrypted with DPAPI for LocalSystem in `Secure Desktop\Data`, which only SYSTEM and administrators can open.
- `SignInSupervisor` (service) runs the agent on the console session's Winlogon desktop only while Windows reports that nobody is signed in (`WTSQueryUserToken` fails with `ERROR_NO_TOKEN`), and stops it at sign-in so the app gets its port.
- `SignInAgent` accepts and makes connections with the app's own `AuthenticatedStream` and packets, reports monitors for the layout, and injects mouse and keyboard only. It uses the app's machine ID, and its own P2P identity.
- The setup adds a firewall rule (TCP, local subnet) and ships `msquic.dll`, which .NET leaves out of single-file apps.

**Tested:** `src/BorderlessComputing.SecureDesktop.Tests` (profile checks, encrypted store, input mapping, and the agent over real sockets: pairing, wrong code, duplicates, held keys, reconnecting, handing over the port). All pass on Windows (2026-12-23).

**Round (2026-12-23): against the simulated PC.** `SimPeerTests` runs the real agent with a recording input target and `SimPeer --input` on a local relay (throwaway pairing code, so no real PC joins). The simulated PC hole-punched to the agent, paired (`MWB handshake OK with 'SIGNIN-AGENT'`), got its monitor reports, and sent 5 moves, a click, A and Ctrl+Alt+End: all injected, Ctrl+Alt+Del raised once, End not typed, and `ByeBye` arrived when the agent stopped. Run with `BC_TEST_RELAY_URL` and `BC_SIMPEER_EXE` set. Not covered: SYSTEM on the real sign-in screen, the firewall rule, a cross-network path.

**To verify between two PCs:** cold boot; restart; sign out; Switch user; a wrong password; that the pointer crosses by the arranged layout; an internet-only link; that the app takes over on the usual port after sign-in; and the service's log for each.

**Known limits:**
- For a few seconds after signing in there's no control, until Windows starts the app.
- Wi-Fi must connect before sign-in (Windows' normal behaviour for networks saved for all users). BitLocker's PIN screen and the BIOS come before Windows and can't be reached.
- A PC at its sign-in screen can be controlled but can't control others.
- One profile per PC: with several Windows users, the last one whose app sent its settings counts, and one turning the setting off turns it off for all.

**v0.5.6 (2026-12-24):** the stored profile now belongs to the Windows user who set it up; the service refuses changes from other users of the same PC. If that user turns the setting off, the profile is deleted and another user can set it up.

## issue #23 — Administrator windows couldn't be controlled from another PC

**Status:** Partially Resolved

**Reported (2026-12-24):** a driver question on the other PC couldn't be clicked from this one. Windows (UIPI) drops input that a normal app injects over a window with more rights. Mouse Without Borders' service mode ran the whole app as SYSTEM, so it wasn't affected; ours only used its service on the secure desktop.

**Round 1 (2026-12-24, v0.5.6):** the Secure Desktop helper now follows whichever desktop has the input and also serves the normal one. The app compares integrity levels (`ElevatedWindow`): when the window in front, or under the pointer for the mouse, has more rights than the app, the input goes to the helper (`SecureDesktopClient.TryForward`). The service and helper take input only from the app in Program Files run by the signed-in user (`AppCheck`), and the app checks that the pipes belong to SYSTEM.

**Round 2 (2026-12-24), user report:** answering a UAC prompt from the other PC works with the rewritten helper. Administrator windows and the lock screen seem to work too, but aren't confirmed yet.

**Still to check:** two real PCs with Task Manager, an installer and a driver question, and the lock screen. A malicious program already running as the user could still tamper with the running app.

## issue #24 — PCs on one network couldn't pair without the relay, or on different ports

**Status:** Partially Resolved

A PC only joined the layout after a link through the relay, so a network without internet had no way to pair. And each PC called others on its own port, so a PC that had moved off 15100/15101 (issue #10) couldn't be reached locally.

**Round 1 (2026-12-24, v0.5.6):** "Add by name" follows upstream's `ConnectToMachine` steps, and a PC that connects with our code joins the layout on the other side too (`P2PIntegration.OnLanPeer`). `LanPorts` tries the normal port and the fallbacks, skips one where something else answers, and remembers the one that worked.

**Still to check:** two real PCs with the internet connection off, and one of them on fallback ports.

## issue #25 — Switching while an administrator window is in front on the controlling PC

**Status:** Investigating

Windows doesn't call a normal app's keyboard and mouse hooks for input that goes to a window with more rights. So with Task Manager in front on the PC you're sitting at, edge switching and shortcuts may do nothing until another window is in front. Found by reading the code (2026-12-24), not yet confirmed on a PC. If it's real, the hooks would have to run in the Secure Desktop helper.

## issue #26 — FakerInput accepts input from any program

**Status:** Open

FakerInput 0.1.1 is the virtual mouse for games (issue #8). It also has a virtual keyboard, and its source and INF contain no check on who opens its control device; our own app uses it without administrator rights. Windows treats its input as real hardware, so another program could probably reach administrator windows with it, and possibly UAC prompts, past the checks added for issue #23. Found by reading the source (2026-12-24), not tested. The setup's notice says so, and the driver is optional.

**Plan:** upstream was archived in August 2026, so work goes on in a fork, https://github.com/k8se10/FakerInput (created 2026-12-24, no changes yet):
1. Only the Secure Desktop service may open it, and the app sends game mouse input through the service.
2. Remove the virtual keyboard, which isn't used.
3. Its own name and device ID, so it can sit beside the FakerInput other apps use.
4. Later, a base for wheels, pedals and shifters (issue #11).

**Signing:** a fork needs none, but any changed build does, since a change breaks the original signature. It's a user-mode (UMDF) driver, so the kernel driver rules don't apply. The original's catalog carries only its publisher's EV certificate, not Microsoft's, and installs. OSSign is the planned route; whether it covers this, and whether a non-EV certificate is enough, isn't confirmed. Until then the setup keeps shipping the original, whose certificate has expired but whose signature is timestamped and still valid.
