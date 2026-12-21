# Contributing to NvCrate

Contributions, bug reports, and translations are welcome.

## Prerequisites

- Windows 10 (19041+) or Windows 11 (`x64` or `ARM64`)
- [.NET 11 SDK](https://dotnet.microsoft.com/)
- Visual Studio with the WinUI / Windows App SDK workload (optional if building from the CLI)

## Build and test

```powershell
dotnet restore NvCrate.slnx -p:Platform=x64
dotnet test tests/NvCrate.Core.Tests/NvCrate.Core.Tests.csproj --no-restore -p:Platform=x64
dotnet build NvCrate.slnx --no-restore -p:Platform=x64
```

Keep changes focused and make sure all unit tests pass with zero warnings before opening a pull request.

## UI and code conventions

- **Sentence case**: use Windows 11 sentence case for labels, buttons, headings, and messages (capitalize only sentence starts and proper nouns or acronyms like `NVIDIA`, `NGX`, `DLSS`, `RTX Video`, `OTA`, `DriverStore`, and `Streamline`).
- **Plain labels**: avoid exposing raw internal hex IDs, installer GUIDs, or opaque profile codes in user-facing UI text.
- **Theme resources**: use semantic WinUI 3 `{ThemeResource ...}` brushes in XAML instead of hardcoded hex or RGB colors so Light, Dark, and High Contrast themes work automatically.
- **Read-only by default**: keep scanning and inspection free of elevation prompts, and request administrator privileges only for write actions.
- **Modular files**: keep Core logic in `src/NvCrate.Core` and UI code in `src/NvCrate.App`, with unit tests for new parsing or state-handling logic.

## Adding a translation

All user-facing strings live in `src/NvCrate.App/Strings/en-US/Resources.resw`.

1. Copy `en-US/Resources.resw` to `src/NvCrate.App/Strings/<locale>/Resources.resw` (for example, `it-IT/Resources.resw`).
2. Translate the `<value>` entries while preserving placeholders like `{0}` and `{1}` and XML escaping such as `&amp;`.
3. Open a pull request noting the language code you added.

## License

By contributing to NvCrate, you agree that your contributions are licensed under the [GNU General Public License v3.0 or later](LICENSE) (`GPL-3.0-or-later`).

