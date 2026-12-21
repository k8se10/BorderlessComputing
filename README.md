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
| `src/BorderlessComputing.Service` | Optional Windows service (forked, not wired up yet) |
| `src/Compat` | The few PowerToys pieces MWB needed, vendored or stubbed |
| `relay/` | Cloudflare Worker: rendezvous and signalling only (optional TURN credentials, off by default) |

## Build

```powershell
dotnet build BorderlessComputing.slnx -c Debug -p:Platform=x64
# output: artifacts\bin\Debug\BorderlessComputing.exe
```

## Using the internet connection

The internet transport is off by default. To turn it on, deploy the relay Worker, then on each PC edit
`%LOCALAPPDATA%\BorderlessComputing\p2p.json`:

```json
{ "enabled": true, "relayUrl": "https://your-relay.workers.dev" }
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

## Status

Pre-alpha. The standalone fork and the peer-to-peer transport build and pass their automated tests. The
internet path has not yet been verified between two real PCs. Known limits are tracked in
[re_notes/known_issues.md](re_notes/known_issues.md).

## License and credits

MIT. Based on Mouse Without Borders by Microsoft (see [NOTICE.md](NOTICE.md)).
The name was inspired by Borderless Gaming. This project is not affiliated with Borderless Gaming,
Microsoft or PowerToys.
