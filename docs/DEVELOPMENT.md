# Developing Borderless Computing

Borderless Computing is a direct fork of Mouse Without Borders from Microsoft PowerToys
(`src/modules/MouseWithoutBorders`, MIT). Upstream code is kept and changed in place, and every change is marked
`// Borderless Computing:`. See [NOTICE.md](../NOTICE.md) for the pinned upstream commit.

## How it works

1. Each PC registers with a small **Cloudflare Worker** (`relay/`, free tier). The Worker only introduces PCs that
   share a pairing code: it swaps their addresses and setup messages, which are signed with a key derived from the
   pairing code.
2. The PCs try direct routes: same LAN, IPv6, then UDP hole punching (addresses found via `stun.cloudflare.com`,
   with port prediction for symmetric NATs).
3. A QUIC connection comes up over the path that works, with its certificate pinned through the signed setup.
   Mouse Without Borders' own connections run inside it unchanged, still encrypted with the pairing code, so the
   relay never sees input, clipboard or files.

Strict NATs on both sides can't punch through yet. Relaying through another of your own PCs is planned (see
[re_notes/known_issues.md](../re_notes/known_issues.md)).

## Repository layout

| Path | What it is |
| --- | --- |
| `src/BorderlessComputing` | The main app (forked from MWB `App`) |
| `src/BorderlessComputing.Helper` | Clipboard and drag-and-drop helper process |
| `src/BorderlessComputing.P2P` | Peer-to-peer transport: rendezvous client, NAT traversal, QUIC tunnel |
| `src/BorderlessComputing.P2P.Tests` | Transport tests (unit, loopback QUIC, end-to-end through a relay) |
| `src/BorderlessComputing.UI` | The app's interface (WPF, brand theme). Talks to the engine through `IEngine` |
| `src/BorderlessComputing.Tests` | Tests of the mouse capture, packet merging and wrap-around logic |
| `src/BorderlessComputing.UI.Preview` | Runs the interface with sample data, or renders each page to PNG (`--render <folder> [--light] [--tint 0-100]`, over a stand-in for the desktop) |
| `src/BorderlessComputing.SimPeer` | Test tool: a simulated second PC for testing the real app on one machine |
| `src/BorderlessComputing.SecureDesktop` | Secure Desktop service, helper and sign-in agent: lets other PCs answer UAC prompts and the lock screen, control administrator windows, and sign in while nobody is signed in (LocalSystem, Program Files) |
| `src/BorderlessComputing.SecureDesktop.Tests` | Tests for the sign-in agent, including over real connections |
| `src/BorderlessComputing.Service` | Upstream's service, forked but unused (replaced by SecureDesktop) |
| `installer/` | WiX 5: the app MSI and `SecureDesktop/` (per machine), `User/` (per user: Start menu, startup, first launch), `Bundle/` (the setup program with the prerequisites) |
| `src/Compat` | The few PowerToys pieces MWB needed, vendored or stubbed |
| `relay/` | Cloudflare Worker: rendezvous and signalling only (optional TURN credentials, off by default) |

## Build

```powershell
dotnet build BorderlessComputing.slnx -c Debug -p:Platform=x64
# output: artifacts\bin\Debug\BorderlessComputing.exe

./build-release.ps1   # setup.exe and SHA256SUMS in artifacts\release (inner MSIs in artifacts\installer)
```

## Internet connection settings

The internet transport is on by default (Connection page). The project's public relay is built in as the
default address, so there's nothing else to configure. To use your own relay, change the
address there, or in `%LOCALAPPDATA%\BorderlessComputing\p2p.json`:

```json
{ "enabled": true, "relayUrl": "https://borderless-computing-relay.officialk8.workers.dev" }
```

Use the same pairing code on every PC. PCs with the same code find each other through the relay, connect
directly and are added to the layout by themselves. Requires Windows 11 (.NET's QUIC refuses Windows 10).

## Tests

```powershell
dotnet test src/BorderlessComputing.P2P.Tests -c Debug -p:Platform=x64
dotnet test src/BorderlessComputing.SecureDesktop.Tests -c Debug -p:Platform=x64
# The end-to-end test needs a running relay, e.g. "npx cf dev --port 8787" in relay/:
$env:BC_TEST_RELAY_URL = "http://localhost:8787"; dotnet test src/BorderlessComputing.P2P.Tests -c Debug -p:Platform=x64
```

## Testing on one PC

`BorderlessComputing.SimPeer` acts as a second PC. It joins over the P2P transport, speaks MWB's protocol, and prints the mouse, keyboard and clipboard traffic it receives.

```powershell
cd relay; npx cf dev --port 8787            # local relay (leave running)
$key = "<16+ character test key>"
artifacts\bin\Debug\BorderlessComputing.SimPeer.exe --write-host-config --relay http://localhost:8787 --key $key
artifacts\bin\Debug\BorderlessComputing.exe
artifacts\bin\Debug\BorderlessComputing.SimPeer.exe --relay http://localhost:8787 --key $key --name SIM-PC
```

`--gamepad` adds a controller-sharing test script (a remote controller, then this PC's controllers sent to the simulated PC, then rumble). To test compatibility with an older release, build its SimPeer from a git worktree of its tag (for example `git worktree add <dir> v0.5.2-beta`) and run it against the current app.

`--write-host-config` only writes settings when none exist yet. Add `SIM-PC` to the layout (it's auto-added when the layout is empty), then push the mouse past the edge.

## Release

`./build-release.ps1` publishes the app self-contained for win-x64 (file version 0.5.6.<commit count>), the
Secure Desktop service as a single file, builds the app MSI (WiX 5, per machine, Program Files), the
per-user MSI (Start menu, starts with Windows; it has the upgrade code of the per-user app up to v0.5.5, so it removes
that copy), the Secure Desktop MSI (per machine) and the setup bundle, downloads and verifies (pinned SHA-256) the ViGEmBus, HidHide and FakerInput
installers with `gh`, and writes the one released file, `setup.exe`, plus `SHA256SUMS.txt` into `artifacts\release\`.
The inner MSIs go to `artifacts\installer\` for local testing; they aren't released. Rebuilt setups
with an unchanged version replace older files thanks to the per-commit file version. The relay is deployed with
`npx cf deploy` from `relay/`.

## README panels

Two scripts in `tools/readme/` draw the README's panels, in the same style as the OfficialK8 profile and with the
Isotherm Sans typeface (SIL OFL, see `tools/readme/fonts/OFL.txt`). Both need `pip install fonttools brotli`.

- **Explainers** (`assets/readme/`): run `python tools/readme/build_cards.py` after changing them, and commit the result.
  They must not hold versions, dates, counts or statuses.
- **Live panels** (hero, numbers, releases, issues): `tools/readme/live.py` draws them from GitHub Releases, the git
  history, `PATCHNOTES.md`, `re_notes/known_issues.md` and the repository's description. The `readme-live.yml` workflow
  runs it every hour, on every release and on every push to `main`, and publishes to the `readme-live` branch. Never edit
  that branch by hand. To preview: `python tools/readme/live.py --repo k8se10/BorderlessComputing --out live`.

Keep the `## vX.Y.Z — Stage (date) — Headline` form of the patch notes headings, and the table at the top of
`known_issues.md`, because the live panels read them. Screenshots come from
`BorderlessComputing.UI.Preview --render <folder>`.
