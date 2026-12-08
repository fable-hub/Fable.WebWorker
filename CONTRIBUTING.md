# Contributing

## Requirements

* .NET SDK 10 (`global.json` sets 10.0.100 with `rollForward` `latestMinor`, which accepts any 10.x from 10.0.100)
* Node.js 22 and npm
* The local dotnet tools: run `dotnet tool restore` once. They are Fable 5.26.0 and fantomas.
* The Playwright Chromium browser for the integration tests: run `cd tests/integration && npm ci && npx playwright install chromium` once. The component tests in `tests/Fable.Ripple.WebWorker.ComponentTests` launch the same Chromium, so keep the `playwright` version in both `package.json` files equal.
* On Linux, the Electron tests need a display. Run `xvfb-run -a ./build.sh test` there. Without a display the runner skips them.

## Build commands

The build runner is an F# console project in `build/`. `build.sh` (Linux and macOS) and `build.cmd` (Windows) start it from the repository root.

```
./build.sh test
./build.sh pack
./build.sh pack --timestamp 20261027T093012
./build.sh pack --version 0.0.0-test --output some/folder
./build.sh format
./build.sh format-check
```

`test` runs `dotnet test` for every `tests/**/*.Tests.fsproj`. It also runs `npm test` in every folder under `tests/` whose `package.json` has a `scripts.test` entry (after `npm ci` when a `package-lock.json` exists, otherwise `npm install`). The runner skips the folders `node_modules` and `fixtures`. The command exits with a non-zero code when any of them fails.

## Local feed

`pack` builds `Fable.WebWorker.Pack.slnx` in Release mode and writes the packages to `artifacts/feed`, or to the folder given with `--output`. A relative `--output` path starts at the repository root.

Every pack gets a new version, `0.1.0-local.<yyyyMMdd>.t<HHmmss>` from the current UTC time. The `t` before the time part is required, because SemVer rejects a numeric prerelease part with a leading zero (`093012`). `--timestamp yyyyMMddTHHmmss` fixes the time. `--version` replaces the whole version, which must be a normalized SemVer version with three numeric parts, such as `1.2.3`. CI uses `0.1.0-ci.<run number>` and the package tests use `0.0.0-test`.

NuGet caches a package by ID and version in the global packages folder, so a repacked version would give consumers the old content. The runner prints an error and exits with code 1 when the output folder already holds a package with the requested version. Pack again without `--timestamp` to get a new version. The last line of a successful run is `Packed version <version> to <folder>`.

Git ignores `artifacts/`.

## Releases

Each package takes its version from the first `## <version> - <yyyy-MM-dd>` heading in its `CHANGELOG.md`. Every push to `main` publishes the packages whose version is not on nuget.org yet.

## Formatting

fantomas formats `src`, `tests`, `build`, the `.fs` files under `docs/examples` (without `fableoutput`, `bin` and `obj`) and the `.fs` files directly in `playground/feliz/src` and `playground/ripple/src` (the build lists them at run time and skips `src/fableoutput` of each app, where a Fable run writes the `.fs` files of packages). The settings are in `.editorconfig`. CI runs `./build.sh format-check`, so run `./build.sh format` before you push.

## Documentation

The site in `docs/` is Docusaurus with F# examples in `docs/examples`: run `cd docs && npm install && npm start` to compile them with Fable and serve the site, and `npm run build` for the production build that CI runs. A recipe is a page in `docs/docs/recipes` plus a folder `docs/examples/<Recipe>/`, listed in its `ItemGroup` of `docs/examples/Examples.fsproj`. The `docs` workflow publishes the site to GitHub Pages on every push to `main`.

## Lock files

`src/*`, `build/` and `tests/Fable.WebWorker.CompilerPlugins.Tests` restore with a `packages.lock.json`. Commit changes to these files together with the change in package versions. `Directory.Packages.props` sets the versions.

## Fable watch and plugin changes

The playground apps, the docs examples and the test projects in this repository run Fable against the packages' sources, so they load the plugin from the plugin project. These points apply to such projects:

* `fable watch` keeps the plugin it loaded at startup. After a change to the plugin source, restart watch. The restart rebuilds the plugin, so no separate build step is needed.
* Watch uses the plugin from `bin/Debug`. A one-shot `dotnet fable` run uses `bin/Release`.
* On Windows, a rebuild while watch is running fails because `fable.exe` locks the DLL. Linux does not lock it, but watch still keeps the old plugin.
* A renamed worker file leaves its old output file behind until you clean the output folder.
* Fable must never compile the plugin project. Pass `--exclude Fable.WebWorker.CompilerPlugins` to every Fable command of a project that references the plugin project from source in this repository (the playground apps, the docs examples and the test projects). For the same reason the plugin package contains a DLL only and has no `fable/` folder, so a consumer of the NuGet package needs no `--exclude`.
