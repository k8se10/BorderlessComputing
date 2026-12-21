# Known Issues

| Issue | Title | Status |
|---|---|---|
| #1 | Service mode not wired up | Open |
| #2 | Peer pipe signing check falls back to "unsigned is fine" | Open |

---

## issue #1 — Service mode not wired up

**Status:** Open

`src/BorderlessComputing.Service` (forked MWB service, used for the logon and secure desktop) is copied but has no project file in the solution and isn't built. Until it is, `UseService` mode falls back to normal mode, as upstream does when the service is missing.

## issue #2 — Peer pipe signing check falls back to "unsigned is fine"

**Status:** Open

`src/Compat/Settings/NamedPipePeerVerification.cs` accepts unsigned peers when our own executable is unsigned, which is the case for every build today. That matches upstream's behaviour for unsigned dev builds. When release builds are code-signed, the policy must check for our own signer, not Microsoft's (a TODO is in place).
