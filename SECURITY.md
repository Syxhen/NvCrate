# Security policy

## Security model

- **Read-only by default**: scanning local NGX folders, installed games, shader caches, GPU/DriverStore metadata, and querying NVIDIA's OTA catalog run with standard user privileges.
- **On-demand elevation**: administrator privileges are requested only when writing updates or restoring backups in `C:\ProgramData\NVIDIA\NGX\models`, cleaning `ProgramData\NVIDIA Corporation\NV_Cache` or telemetry/crash logs, toggling `HKLM\...\NGXCore\ShowDlssIndicator` or `HKLM\...\Dwm\OverlayTestMode`, or modifying Windows services and scheduled tasks.
- **Official source & integrity checks**: NGX payloads are downloaded exclusively from `https://ngx.download.nvidia.com/`, validated against `.sha256` sidecars or S3 MD5 ETags, and staged before replacing local files. Optional NvCrate app updates query GitHub stable releases (`/releases/latest`) and verify downloaded archives against `SHA256SUMS.txt` before extracting and replacing app files.
- **Reversible game DLL swaps**: before replacing any game DLL, NvCrate preserves the original file as `<name>.nvcrate.bak` and warns when anti-cheat folders are detected.
- **No DriverStore writes**: files inside `C:\Windows\System32\DriverStore` are inspected read-only and never modified.

## Reporting a vulnerability

If you find a security issue (for example, path traversal during archive extraction, hash verification bypass, or unsafe privilege handling), please report it privately using GitHub Security Advisories on this repository instead of opening a public issue.
