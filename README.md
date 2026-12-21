<p align="center">
  <img src="docs/banner@2x.png" alt="NvCrate" width="820" />
</p>

<p align="center">
  <a href="https://github.com/Syxhen/NvCrate/releases/latest"><img src="https://img.shields.io/github/v/release/Syxhen/NvCrate?style=for-the-badge&amp;logo=github&amp;label=Release&amp;color=4c9a00" alt="Latest release" /></a>
  <a href="https://github.com/Syxhen/NvCrate/actions/workflows/ci.yml"><img src="https://img.shields.io/github/actions/workflow/status/Syxhen/NvCrate/ci.yml?branch=main&amp;style=for-the-badge&amp;logo=githubactions&amp;label=CI" alt="CI status" /></a>
  <img src="https://img.shields.io/badge/Windows-10%20%2F%2011-0078D4?style=for-the-badge&amp;logo=windows11&amp;logoColor=white" alt="Windows 10 / 11" />
  <img src="https://img.shields.io/badge/.NET%2011-WinUI%203-512BD4?style=for-the-badge&amp;logo=dotnet&amp;logoColor=white" alt=".NET 11 and WinUI 3" />
  <a href="LICENSE"><img src="https://img.shields.io/badge/License-GPL--3.0--or--later-2e7d32?style=for-the-badge" alt="License: GPL-3.0-or-later" /></a>
</p>

**NvCrate** is an open-source Windows 10/11 utility (WinUI 3 / .NET 11) that brings everyday NVIDIA driver maintenance into one lightweight app.

Beyond manually auditing and repairing `C:\ProgramData\NVIDIA\NGX\models` against NVIDIA's live OTA servers, it lets you swap per-game DLSS and Streamline DLLs with automatic backups, toggle the in-game DLSS HUD and global driver presets, clear NVIDIA and DirectX shader caches, manage telemetry tasks, background services, and Windows MPO, and inspect GPU hardware details and DriverStore signatures without hunting through folders or editing registry keys by hand.

## Modules

- **NGX OTA updater & backups:** Compares `ProgramData\NVIDIA\NGX\models` against NVIDIA's live S3 OTA catalog (`ngx.download.nvidia.com`), verifies `.sha256` sidecars or MD5 ETags, unpacks Streamline suites (`sl_sdk_0`, `sl_sdk_override_0`), merges `nvngx_config.txt` without dropping existing entries, and snapshots replaced files under `%LocalAppData%\NvCrate\Backups` for one-click rollback.
- **Game library (DLSS & Streamline swapper):** Scans Steam (`libraryfolders.vdf`), Epic Games (`.item` manifests), GOG (`goggame-*.info`), and custom folders. Swaps `nvngx_dlss*.dll` and Streamline DLLs from your local NGX cache or DriverStore while keeping `<file>.nvcrate.bak` for restoration, and warns before modifying games with detected anti-cheat folders.
- **DLSS HUD & global overrides:** Toggles NVIDIA's on-screen DLSS verification overlay (`HKLM\SOFTWARE\NVIDIA Corporation\Global\NGXCore\ShowDlssIndicator`) and configures global NVAPI DRS DLSS Super Resolution, Ray Reconstruction, and Frame Generation model/preset overrides (`Recommended`, `M`, `L`, `K`, `J`, `F`, `E`, `D`, `C`) directly via `nvapi64.dll`.
- **Shader caches:** Inspects and clears NVIDIA `DXCache`, `GLCache`, `PerDriverVersion\DXCache`, `ComputeCache`, Windows `D3DSCache`, and legacy `ProgramData\NVIDIA Corporation\NV_Cache`, safely skipping files locked by running apps.
- **Services, telemetry & fixes:** Enables/disables NVIDIA telemetry scheduled tasks, inspects and safely restarts NVIDIA background services (blocking disable on `NVDisplay.ContainerLocalSystem`), toggles Windows Multi-Plane Overlay (`HKLM\SOFTWARE\Microsoft\Windows\Dwm\OverlayTestMode`), and cleans telemetry and crash dump logs.
- **GPU & DriverStore inspector:** Displays VRAM, Resizable BAR status, PCIe link generation/width, VBIOS, driver date, and CUDA/Vulkan loaders (`nvidia-smi -q -x` + PE metadata), and runs read-only Windows `WinVerifyTrust` Authenticode checks on DriverStore NGX binaries.

## Security & privacy

- **No analytics or telemetry:** Connects only to `ngx.download.nvidia.com` when checking/downloading NGX models, and to `api.github.com` / `github.com` for optional stable app updates (configurable or fully disabled in **Settings → About**).
- **Read-only by default:** Launches as a standard user and prompts for UAC elevation only when performing write operations to `ProgramData`, `HKLM`, scheduled tasks, or Windows services.
- **Integrity verification:** Checks SHA-256 sidecars / MD5 ETags on NGX packages and `SHA256SUMS.txt` on in-app self-updates, with Zip Slip path validation during extraction.
- **Read-only DriverStore:** Never modifies anything under `C:\Windows\System32\DriverStore`.

See [SECURITY.md](SECURITY.md) for the full security model and vulnerability reporting.

## Download & verify

Requires **Windows 10 (19041 / 2004+)** or **Windows 11** and an installed NVIDIA display driver.  
Download either the **Inno Setup installer** (`*-setup.exe`, supports per-user or all-users install) or the **portable archive** (`*-portable.zip`) for `win-x64` or `win-arm64` from [GitHub Releases](https://github.com/Syxhen/NvCrate/releases/latest). Both are self-contained, so no separate .NET 11 or Windows App Runtime download is required.

Verify downloaded release files with `SHA256SUMS.txt` or GitHub build provenance attestation:

```powershell
Get-FileHash .\NvCrate-v1.0.0-win-x64-setup.exe -Algorithm SHA256
gh attestation verify .\NvCrate-v1.0.0-win-x64-setup.exe --owner Syxhen
```

NvCrate also includes a built-in stable-release updater under **Settings → About** (manual, on startup, or on an hourly/12-hour/daily/weekly schedule) that verifies `SHA256SUMS.txt`, replaces app files in place, and restarts while preserving `%LocalAppData%\NvCrate`.

## Project structure & building from source

| Path | Description |
| --- | --- |
| `src/NvCrate.Core` | Core auditing, OTA client, backup/extraction, NVAPI DRS, game scanner, cache, service, and self-updater logic (UI-independent) |
| `src/NvCrate.App` | WinUI 3 Fluent desktop client, ViewModels, localized `en-US` resources, and app update coordinator |
| `tests/NvCrate.Core.Tests` | xUnit test suite covering parsers, audit/sync, game scanning, shader caches, services, and self-updater verification |
| `installer/NvCrate.iss` | Inno Setup 6 script used by GitHub Actions to build `win-x64` and `win-arm64` installers |

Requires the [.NET 11 SDK](https://dotnet.microsoft.com/) on Windows (see [CONTRIBUTING.md](CONTRIBUTING.md) for coding guidelines and translations):

```powershell
dotnet restore NvCrate.slnx -p:Platform=x64
dotnet test tests/NvCrate.Core.Tests/NvCrate.Core.Tests.csproj --no-restore -p:Platform=x64
dotnet build NvCrate.slnx --no-restore -p:Platform=x64
```

To create a self-contained release build locally:

```powershell
dotnet publish src/NvCrate.App/NvCrate.App.csproj -c Release -p:Platform=x64 -r win-x64 --self-contained true -o publish/win-x64
```

## License

Independent open-source project, not affiliated with NVIDIA Corporation.  
Licensed under [GNU GPL-3.0-or-later](LICENSE) (with a Section 7 additional permission for linking and self-contained distribution alongside the Microsoft Windows App SDK and WebView2 runtime). See [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md) for all bundled dependencies and licenses.

## Author's note

I built NvCrate myself, with the assistance of AI for debugging, layout, and a few tweaks.
