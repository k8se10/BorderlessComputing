# Patch Notes

## Unreleased — Pre-alpha (2026-12-21) — Standalone fork

**Summary:** Borderless Computing starts as a direct fork of Mouse Without Borders from Microsoft PowerToys. It now builds and runs on its own, with no PowerToys install, runner or settings app. Work on connecting PCs across different networks has begun. See the sections below for details.

### What's New
1. **Standalone build.** `BorderlessComputing.exe` and `BorderlessComputing.Helper.exe` build from `BorderlessComputing.slnx` with no PowerToys dependency.
2. **No telemetry.** All PowerToys telemetry calls are no-ops.
3. **Own identity.** Executable, named pipe, service and event names use Borderless Computing. Settings live in `%LOCALAPPDATA%\BorderlessComputing`. Received files go to `Desktop\Borderless Computing`.

### Groundwork
1. **Compatibility layer (`src/Compat`).** Trimmed copies of the PowerToys settings classes MWB uses, plus stand-ins for Group Policy (always "not configured"), telemetry and interop constants.
2. **Rendezvous Worker (`relay/`).** A Cloudflare Worker with one Durable Object per paired group. Devices connect over a hibernating WebSocket, see each other's presence and observed public IPs, and pass signalling messages to each other. Nothing else goes through it: input, clipboard and files never touch Cloudflare. Idle connections cost nothing (keep-alive pings are answered without waking the object). Cloudflare TURN is supported but off by default. Covered by 6 tests that run in the Workers runtime. Not deployed yet.

### Documentation
1. **README, NOTICE and LICENSE.** Upstream attribution (MIT, Microsoft), the pinned upstream commit, and a note that the project isn't affiliated with Borderless Gaming, Microsoft or PowerToys.
