# Patch Notes

## Unreleased — Pre-alpha (2026-12-21) — Standalone fork

**Summary:** Borderless Computing starts as a direct fork of Mouse Without Borders from Microsoft PowerToys. It now builds and runs on its own, with no PowerToys install, runner or settings app. It can now also connect PCs on different networks directly, peer to peer, using a small Cloudflare Worker only to help them find each other. See the sections below for details.

### What's New
1. **Standalone build.** `BorderlessComputing.exe` and `BorderlessComputing.Helper.exe` build from `BorderlessComputing.slnx` with no PowerToys dependency.
2. **No telemetry.** All PowerToys telemetry calls are no-ops.
3. **Own identity.** Executable, named pipe, service and event names use Borderless Computing. Settings live in `%LOCALAPPDATA%\BorderlessComputing`. Received files go to `Desktop\Borderless Computing`.

### Groundwork
1. **Peer-to-peer transport (`src/BorderlessComputing.P2P`).** PCs on different networks can now connect directly. Each PC registers with the rendezvous Worker. Then the two PCs exchange their addresses in messages authenticated with the pairing key, hole-punch through their NATs (with port prediction when the other side's NAT is symmetric), and bring up a QUIC connection over the opened path. MWB's connections run inside that link unchanged, still protected by MWB's own pairing-key encryption. The QUIC certificate is pinned through the authenticated setup. Plain LAN use is unchanged. Off until `p2p.json` sets a relay URL. Covered by 13 tests, including a full run through a local copy of the relay. Not yet tested between two real PCs.
2. **Compatibility layer (`src/Compat`).** Trimmed copies of the PowerToys settings classes MWB uses, plus stand-ins for Group Policy (always "not configured"), telemetry and interop constants.
3. **Rendezvous Worker (`relay/`).** A Cloudflare Worker with one Durable Object per paired group. Devices connect over a hibernating WebSocket, see each other's presence and observed public IPs, and pass signalling messages to each other. Nothing else goes through it: input, clipboard and files never touch Cloudflare. Idle connections cost nothing (keep-alive pings are answered without waking the object). Cloudflare TURN is supported but off by default. Covered by 6 tests that run in the Workers runtime. Not deployed yet.

### Investigated, Not Yet Resolved
1. **Strict NATs on both sides.** Direct links fail when both PCs are behind symmetric NATs that pick random ports. The reference mobile-hotspot setup measured exactly that. Relaying through another of your own PCs is the planned fix (issue #3).
2. **Mouse movement over lossy links.** The tunnel carries all MWB traffic on reliable QUIC streams, so a lost packet briefly delays the mouse movements queued behind it (issue #4).

### Documentation
1. **README, NOTICE and LICENSE.** Upstream attribution (MIT, Microsoft), the pinned upstream commit, and a note that the project isn't affiliated with Borderless Gaming, Microsoft or PowerToys.
