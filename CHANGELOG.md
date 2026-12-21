# Changelog

## [1.0.0] - 2026-12-21

### Added
- Full local audit and non-destructive OTA sync of `C:\ProgramData\NVIDIA\NGX\models` against `ngx.download.nvidia.com`, including Streamline plugin unpacking, lossless `nvngx_config.txt` merging, `.sha256` / MD5 ETag verification, and automatic pre-sync backups with one-click rollback.
- Per-game DLSS and Streamline scanner for Steam, Epic Games, GOG, and custom folders with anti-cheat detection and `.nvcrate.bak` swap/restore.
- In-game DLSS HUD indicator toggle (`ShowDlssIndicator`) and global NVIDIA Driver Settings (NVAPI DRS) DLSS model and render preset override controls.
- Shader cache cleaner covering NVIDIA `DXCache`, `GLCache`, `PerDriverVersion\DXCache`, `ComputeCache`, Windows `D3DSCache`, and legacy `NV_Cache`.
- Services & fixes section for toggling NVIDIA telemetry scheduled tasks, inspecting and safely restarting NVIDIA background services, toggling Windows Multi-Plane Overlay (MPO), and cleaning telemetry and crash dump logs.
- Expanded GPU and DriverStore inspector showing VRAM, Resizable BAR status, PCIe link state, VBIOS, driver date, CUDA/Vulkan loaders, and read-only Authenticode signature verification (`WinVerifyTrust`).
- WinUI 3 Fluent interface (.NET 11, Windows App SDK 2.7) with Mica backdrop, Light/Dark/High Contrast theme support, custom icon, and localized string resources.
- Self-contained `win-x64` and `win-arm64` Inno Setup installers, portable archives, SHA-256 checksums, and GitHub build provenance attestations.
- Built-in self-updater in Settings → About targeting GitHub stable releases with configurable startup/interval checks, SHA-256 verification, in-place file replacement, and automatic restart.
