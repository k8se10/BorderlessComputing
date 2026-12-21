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
| `src/BorderlessComputing.Service` | Optional Windows service (forked, not wired up yet) |
| `src/Compat` | The few PowerToys pieces MWB needed, vendored or stubbed |
| `relay/` | Cloudflare Worker: rendezvous and signalling only (optional TURN credentials, off by default) |

## Build

```powershell
dotnet build BorderlessComputing.slnx -c Debug -p:Platform=x64
# output: artifacts\bin\Debug\BorderlessComputing.exe
```

## Status

Early fork. MWB builds and runs standalone without PowerToys, and the rendezvous Worker is built and tested. Next up is the peer-to-peer transport in the app.

## License and credits

MIT. Based on Mouse Without Borders by Microsoft (see [NOTICE.md](NOTICE.md)).
The name was inspired by Borderless Gaming. This project is not affiliated with Borderless Gaming,
Microsoft or PowerToys.
