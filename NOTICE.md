# Notices

Borderless Computing is a fork of **Mouse Without Borders**, as published in
[Microsoft PowerToys](https://github.com/microsoft/PowerToys) under `src/modules/MouseWithoutBorders`.

- Upstream: microsoft/PowerToys @ `934ac25413d5caa0c9130085f10544e74e304e2d`
- License: MIT. See [LICENSE](LICENSE). Copyright (c) Microsoft Corporation.

Files under `src/Compat/Settings` and `src/Compat/Shims/ManagedCommonLogger.cs` are copied from
PowerToys (`src/settings-ui/Settings.UI.Library`, `src/common/ManagedCommon`) and trimmed. The other
files under `src/Compat/Shims` replace PowerToys components (Group Policy, telemetry, interop).

The Borderless Computing logo and icon (`assets/`) are this project's own artwork, not part of the upstream MIT-licensed code.

## Libraries

- **Nefarius.ViGEm.Client 1.21.256** (NuGet), Copyright (c) Nefarius Software Solutions e.U. MIT License.
  Source: https://github.com/nefarius/ViGEm.NET. Used for controller sharing (virtual Xbox controllers).

## Bundled third-party installers

The setup program (`BorderlessComputing-<version>-x64-setup.exe`) includes these official, signed installers,
unmodified. It installs each one only if it's missing. They're needed for sharing game controllers across PCs.

- **ViGEmBus 1.22.0**, Copyright (c) 2016-2020, Nefarius Software Solutions e.U. BSD 3-Clause License.
  Source: https://github.com/nefarius/ViGEmBus. License text: [installer/licenses/ViGEmBus-LICENSE.txt](installer/licenses/ViGEmBus-LICENSE.txt).
- **HidHide 1.5.230**, Copyright (c) 2020 Eric Korff de Gidts, Copyright (c) 2021-2024 Benjamin Höglinger-Stelzer. MIT License.
  Source: https://github.com/nefarius/HidHide. License text: [installer/licenses/HidHide-LICENSE.txt](installer/licenses/HidHide-LICENSE.txt).
- **FakerInput 0.1.1**, Copyright (c) 2021 Travis Nickles. MIT License.
  Source: https://github.com/Ryochan7/FakerInput. License text: [installer/licenses/FakerInput-LICENSE.txt](installer/licenses/FakerInput-LICENSE.txt).

Borderless Computing collects **no telemetry**. The PowerToys telemetry calls are no-ops.

The name "Borderless Computing" was inspired by Borderless Gaming. This project is **not affiliated**
with Borderless Gaming, Microsoft, or PowerToys.
