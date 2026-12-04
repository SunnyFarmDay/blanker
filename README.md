# Blanker

Windows tray utility that blacks out selected monitors when the mouse leaves them, then fades them back in when the mouse returns.

## Features

- Pick one or more monitors to blank
- Configurable blank delay (timer resets when the mouse re-enters)
- Fade duration control
- Global hotkey to enable / disable blanking
- Dark Blitz-inspired settings UI
- Active / inactive tray icons + short two-tone toggle sound

## Requirements

- Windows 10/11
- [.NET 8](https://dotnet.microsoft.com/download/dotnet/8.0) (for building from source; release zips are self-contained)

## Run from source

```powershell
dotnet run --project Blanker.csproj -c Release
```

### Dev test loop (`make`)

Requires [GNU Make](https://winget.run/pkg/ezwinports/make) (`winget install ezwinports.make`).

```powershell
make dev        # close Blanker if running, build Debug, launch
make launch     # build + launch
make stop       # kill running Blanker
```

Use `CONFIG=Release make dev` for a Release build.

## Build portable release locally

```powershell
dotnet publish Blanker.csproj -c Release -r win-x64 --self-contained true `
  -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true `
  -o .\artifacts\Blanker
```

Output: `artifacts\Blanker\Blanker.exe`

## Releases

CI builds a portable Windows zip on:

- push of a `v*` tag (e.g. `v0.1.0`) → GitHub Release
- manual `workflow_dispatch`

See [`.github/workflows/release-windows.yml`](./.github/workflows/release-windows.yml).

## License

Proprietary — personal self-use clone/download allowed. See [`LICENSE`](./LICENSE).
