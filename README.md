# Fable.WebWorker

A Fable compiler plugin and a small runtime for web workers that need no string paths. At compile time the plugin writes the `new Worker(new URL("./<own file>", import.meta.url))` expression that Vite needs into each worker file, so F# code never names a file.

Status: work in progress. The packages contain placeholder code only and have no public API yet.

## Packages

| Package | Contents |
|---|---|
| `Fable.WebWorker` | Runtime sources for Fable. Depends on `Fable.WebWorker.CompilerPlugins`. |
| `Fable.WebWorker.CompilerPlugins` | The Fable compiler plugin, shipped as a DLL without Fable sources. |
| `Feliz.UseWebWorker` | React hook for Feliz. Depends on `Fable.WebWorker`. |

## Requirements

* .NET SDK 10 (see `global.json`)
* Node.js 22
* Fable 5.24.0, restored from `.config/dotnet-tools.json`

## Build

```
dotnet tool restore
./build.sh test
./build.sh pack
./build.sh pack --timestamp 20261027T093012
```

On Windows use `build.cmd` instead of `./build.sh`. `pack` writes the three packages to `artifacts/feed`. See [CONTRIBUTING.md](CONTRIBUTING.md) for the details.
