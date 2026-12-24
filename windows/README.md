# Vallo for Windows

C# port of the macOS layout switcher.

- `src/Vallo.Core` - cross-platform logic (net10.0)
- `src/Vallo.Platform` - Windows-only P/Invoke (net10.0-windows)
- `tools/DumpLayouts` - dumps Windows layouts (US, RU) to JSON: `DumpLayouts <outDir>`
- `tests/Vallo.Core.Tests` - xUnit tests; `Data/` is copied to the output folder

Build/test: `dotnet test windows/Vallo.sln` (works on macOS too; Windows-only projects compile but do not run).

## Test the Figma shortcut

In desktop Figma, import **Vallo Typograph** via **Plugins → Development → Import plugin from manifest** using `%LOCALAPPDATA%\Vallo Switcher\Figma Plugin\manifest.json` and run it once so Vallo can establish a connection. Select a frame or layer, then press Right Shift twice. Vallo opens Figma's Actions menu and launches the plugin. When you're editing text, the shortcut still formats the text selection.
