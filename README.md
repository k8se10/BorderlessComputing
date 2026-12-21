<p align="center">
  <img src="assets/logo.png" alt="Borderless Computing logo" width="320">
</p>

# Borderless Computing

Use one mouse and keyboard across several PCs, **even when they're on different networks**.

Borderless Computing is a fork of Microsoft's Mouse Without Borders (from PowerToys) that is being
modernised and expanded. Upstream only works between PCs on the same LAN. Borderless Computing connects
them **peer-to-peer over the internet**:

1. Each PC registers with a small **Cloudflare Worker** (free tier). The Worker only acts as a rendezvous
   point: it swaps each paired PC's addresses so they can find each other.
2. The PCs try direct routes in order: same LAN, then IPv6, then UDP hole punching (via `stun.cloudflare.com`).
3. Hard NAT (carrier-grade NAT, mobile hotspots, Internet Connection Sharing chains) is handled on the
   PCs themselves: router port mapping, smarter hole punching, and relaying through another of your own
   PCs. Cloudflare Realtime TURN exists only as an opt-in last resort, off by default. Traffic stays
   end-to-end encrypted either way.

## Layout

| Path | What it is |
| --- | --- |
| `src/BorderlessComputing` | The main app (forked from MWB `App`) |
| `src/BorderlessComputing.Helper` | Clipboard and drag-and-drop helper process |
| `src/BorderlessComputing.P2P` | Peer-to-peer transport: rendezvous client, NAT traversal, QUIC tunnel |
| `src/BorderlessComputing.P2P.Tests` | Transport tests (unit, loopback QUIC, end-to-end through a relay) |
| `src/BorderlessComputing.UI` | The app's interface (WPF, brand theme). Talks to the engine through `IEngine` |
| `src/BorderlessComputing.UI.Preview` | Runs the interface with sample data, or renders each page to PNG (`--render <folder>`) |
| `src/BorderlessComputing.SimPeer` | Test tool: a simulated second PC for testing the real app on one machine |
| `src/BorderlessComputing.Service` | Optional Windows service (forked, not wired up yet) |
| `src/Compat` | The few PowerToys pieces MWB needed, vendored or stubbed |
| `relay/` | Cloudflare Worker: rendezvous and signalling only (optional TURN credentials, off by default) |

## Install

Download `BorderlessComputing-0.5.0-beta-x64.msi` from the releases and run it. It installs for your user only (no
admin prompt), includes everything it needs, and starts with Windows. Requires Windows 11 (x64). The beta isn't
code-signed yet, so Windows SmartScreen may ask you to confirm ("More info", then "Run anyway").

To link a second PC: install it there too. On the first PC, copy the security key (Devices page). On the second PC,
paste it under Connection, Security key, "Use this key". Turn on "Connect over the internet" on both if they're on
different networks.

## Build

```powershell
dotnet build BorderlessComputing.slnx -c Debug -p:Platform=x64
# output: artifacts\bin\Debug\BorderlessComputing.exe

./build-release.ps1   # self-contained MSI + portable zip + SHA256SUMS in artifacts\release
```

## Using the internet connection

The internet transport is off by default. Turn it on from the Connection page. The project's public relay
is built in as the default address, so there's nothing else to configure. To use your own relay, change the
address there, or in `%LOCALAPPDATA%\BorderlessComputing\p2p.json`:

```json
{ "enabled": true, "relayUrl": "https://borderless-computing-relay.officialk8.workers.dev" }
```

Use the same security key on every PC and add each PC's name to the machine layout, as with Mouse Without
Borders. PCs with the same key find each other through the relay and connect directly. Requires Windows 11
(QUIC).

## Testing

```powershell
dotnet test src/BorderlessComputing.P2P.Tests -c Debug -p:Platform=x64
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

`--write-host-config` only writes settings when none exist yet. Add `SIM-PC` to the layout (it's auto-added when the layout is empty), then push the mouse past the edge.

## Status

**Beta (v0.5.0).** The standalone fork, the peer-to-peer transport and the new interface build and pass their automated tests. The
real app has been verified end to end against a simulated second PC on one machine. It has not yet been
verified between two real PCs. Known limits are tracked in
[re_notes/known_issues.md](re_notes/known_issues.md).

## License and credits

MIT. Based on Mouse Without Borders by Microsoft (see [NOTICE.md](NOTICE.md)).
The name was inspired by Borderless Gaming. This project is not affiliated with Borderless Gaming,
Microsoft or PowerToys.
