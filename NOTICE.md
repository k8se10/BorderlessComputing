# Notices

Borderless Computing is a fork of **Mouse Without Borders**, as published in
[Microsoft PowerToys](https://github.com/microsoft/PowerToys) under `src/modules/MouseWithoutBorders`.

- Upstream: microsoft/PowerToys @ `934ac25413d5caa0c9130085f10544e74e304e2d`
- License: MIT. See [LICENSE](LICENSE). Copyright (c) Microsoft Corporation.

Files under `src/Compat/Settings` and `src/Compat/Shims/ManagedCommonLogger.cs` are copied from
PowerToys (`src/settings-ui/Settings.UI.Library`, `src/common/ManagedCommon`) and trimmed. The other
files under `src/Compat/Shims` replace PowerToys components (Group Policy, telemetry, interop).

The Borderless Computing logo and icon (`assets/`) are this project's own artwork, not part of the upstream MIT-licensed code.

Borderless Computing collects **no telemetry**. The PowerToys telemetry calls are no-ops.

The name "Borderless Computing" was inspired by Borderless Gaming. This project is **not affiliated**
with Borderless Gaming, Microsoft, or PowerToys.
