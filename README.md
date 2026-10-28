# Fable.WebWorker

Start a web worker from F# without a string path to the worker file. A Fable compiler plugin adds `new Worker(new URL("<file>", import.meta.url))` to each worker definition, which is the form Vite bundles, and the URL follows renames. A small runtime answers requests in the worker and falls back to the main thread when the worker cannot answer.

## Quick start

```sh
dotnet add package Fable.WebWorker          # runtime, brings the plugin package along
dotnet add package Feliz.UseWebWorker       # optional React hook
dotnet add package Fable.Ripple.WebWorker   # optional Fable.Ripple signals
```

The packages are not on nuget.org yet. `./build.sh pack` writes them to `artifacts/feed` and prints the version. Add them with `--version <version> --source <repository>/artifacts/feed` ([CONTRIBUTING.md](https://github.com/caroott/Fable.WebWorker/blob/main/CONTRIBUTING.md)).

Requirements: Fable 5.24.0 (older versions do not load the plugin, newer ones are untested) with JavaScript or TypeScript output. The tests run on Vite 8. Vite 7 and other bundlers are untested.

```fsharp
// Primes.worker.fs: one worker per module-level define
module MyApp.Primes

open Fable.Core
open Fable.WebWorker

// countPrimesBelow: any F# function of the request
let Worker = WebWorker.define (fun (limit: int) -> promise { return countPrimesBelow limit })
```

```fsharp
// any other module
open Fable.WebWorker
open MyApp

let client = WebWorker.start Primes.Worker
client.Dispatch 10000000 |> Promise.iter (printfn "%d primes")

// or in a Feliz component (open Feliz)
let _, dispatch = React.useWebWorker Primes.Worker

// or in a Fable.Ripple component (open Fable.Ripple.WebWorker), where limit is a Signal<int>
let primes = limit |> Signal.WebWorker.map Primes.Worker
```

```js
// vite.config.js
import { defineConfig } from "vite";

export default defineConfig({ worker: { format: "es" } });
```

`.jsx` or `.tsx` output also needs the [Fast Refresh exclude](#fast-refresh). The [Feliz playground](https://github.com/caroott/Fable.WebWorker/blob/main/playground/feliz/README.md) shows the worker, fallback and hook behaviour in a React app, and the [Ripple playground](https://github.com/caroott/Fable.WebWorker/blob/main/playground/ripple/README.md) shows `Signal.WebWorker.map` and `Signal.WebWorker.start` in a Fable.Ripple app.

## Good to know

* Call `define` once per worker at module level. Helpers and loops around the call break this. Name worker files `*.worker.fs`, the pattern the Fast Refresh exclude matches ([rules](#rules-for-worker-definitions)).
* Requests and results are structured clones: send records, arrays, unions and primitives ([handlers](#handler-assumptions)).
* When the worker cannot answer, the client runs the request on the main thread and logs why ([fallback](#fallback)). A handler can then run twice, so keep handlers pure.
* Everything the worker file imports ends up in the worker bundle: keep React, Fable.Ripple and DOM code out.
* Build production bundles with `NODE_ENV` unset or `production` ([bundler setup](#bundler-setup)).

## API

| Member | Meaning |
|---|---|
| `WebWorker.define (handle: 'Req -> JS.Promise<'Res>, ?ctor)` | Returns a `WorkerDef` (`Id`, `Ctor`, `Handle`). The plugin supplies `ctor` and the ID. Without the plugin `Ctor` is `None` and `define` logs a warning. The definition then runs on the main thread. |
| `WebWorker.start def` | Returns a `WorkerClient`. |
| `client.Dispatch req` | Sends one request and returns a promise of the result ([rejections](#rejections)). |
| `client.Terminate ()` | Stops the worker. Pending requests stay unsettled, and later ones run on the main thread. |
| `client.InWorker` | True while requests go to a worker, false after a fallback or `Terminate`. |
| `WebWorker.isWorkerScope ()` | True inside a dedicated worker. |
| `WebWorker.warmUp (def, req, ?timeoutMs)` | Starts the worker, sends `req` once and terminates it. For Storybook and vitest-browser loaders, where the first worker script waits behind the transform of every story. Never rejects: it resolves after the first reply, a script error, a throwing constructor or the timeout (60 s), and at once without a constructor or `Worker` global. |
| `React.useWebWorker def` | Returns `def` and a `dispatch` that keeps its identity while `def` stays the same. Starts the client in an effect keyed on `def` and terminates it on unmount or when `def` changes. Requests before the effect has started the current definition's worker, or after a fallback, run on the main thread. Pass a module-level value: a definition created during render starts a new worker on every render. |
| `Signal.WebWorker.start def` | `WebWorker.start` that terminates the worker when the current Fable.Ripple scope is disposed. Outside a scope, call `Terminate` yourself. |
| `Signal.WebWorker.map def request` | Sends the current value of `request`, and the new value after each change, and returns a `Signal<WorkerResult<'Res>>`: `Loading` (no result since the start or the last failure), `Reloading of 'Res` (the last loaded result while a newer request runs), `Loaded of 'Res` or `Failed of string` (the error message). Results of overtaken requests are dropped. The worker and the subscription stop when the current scope is disposed. Outside a scope nothing stops them. |

`Signal.WebWorker` merges into Fable.Ripple's `Signal` module: with both namespaces open, `Signal.map` and `Signal.WebWorker.map` resolve.

TypeScript cannot import `warmUp` from the package, because the package's output path contains its version. Re-export it from your own F# module: `let warmUp def req = WebWorker.warmUp (def, req)`.

`{ Primes.Worker with Ctor = None }` is a definition that always runs on the main thread.

## Rules for worker definitions

`define` must run at module level of the worker file. Inside a function, `lazy`, a class, a component or after an `await` it registers its handler too late or not at all: the worker answers "noHandler" and the client falls back.

One call site is one worker:

* A wrapper called more than once or a loop (`List.map WebWorker.define` included) gives duplicate IDs. `start` logs an error and runs the definition on the main thread.
* An `inline` helper copies the call into each caller's module. The dev server detects this and falls back with an error. A production build cannot, so try inline helpers in the dev server.
* A wrapper used once gets the URL of the wrapper's file, which has no handler for the ID, so the client falls back on "noHandler".

The plugin warns when the handler is a parameter or a local value, the usual sign of a wrapper. A worker file that references another worker file pulls that file's code into its bundle, so put shared types into a module without a `define`.

The build fails on an output file name with characters outside `A-Z a-z 0-9 . _ -`, a call without a source range, an argument count that matches neither form of the member, a source file with no `.fsproj` or `.fableproj` above it, and a `[<WorkerFactory>]` member of the [wrong shape](#custom-runtimes). Targets other than JavaScript and TypeScript get a warning and no constructor.

## Runtime behaviour

A request is `{ fableWebWorker: 1, id, target, req }`, where `target` is the definition's ID. A reply has a `kind` of "ok", "error", "noHandler" or "ambiguous" (two handlers for one ID). Both sides ignore messages without the `fableWebWorker` key, so a worker can run its own protocol next to the runtime.

### Fallback

The client runs requests on the main thread when:

* the definition has no constructor, or the page has no `Worker` global,
* `define` ran twice on the page for one ID (a hot-reload rerun of the same module does not count),
* the dev server inlined `define` into another module (checked only when `import.meta.env.DEV` is true),
* the constructor throws,
* the worker reports a script error, answers "noHandler" or "ambiguous", or replies with another protocol version,
* a reply cannot be deserialized (`onmessageerror`).

`start` decides the first four. A later fallback terminates the worker, reruns every pending request on the main thread and sends every later request there too. Each case logs a [message](#troubleshooting), except a missing `Worker` and a `Ctor` set to `None` by hand.

### Rejections

`Dispatch` rejects when the handler throws or rejects, and when the request or the result cannot be cloned (`DataCloneError`). A fallback never rejects.

### Handler assumptions

* Execution is at least once: a request that was running in the worker during a fallback runs again on the main thread, and the page ignores the worker's late result.
* Fable lists, maps, sets and class instances lose their prototype in the worker. The main-thread fallback gets the original object, so the two modes can see different values.
* Do not change a request before its promise settles. The worker gets a copy. A main-thread rerun gets your object.
* There is no timeout, because the first worker script can take seconds behind a dev server. A worker the browser kills without an event is not detected.

## Bundler setup

Set `worker.format` to `'es'` or `'iife'`. Both give one self-contained worker file. An Electron app that loads the build from `file://` also needs `base: './'`.

`NODE_ENV=development` or `test` turns `vite build` into a development build. `import.meta.env.DEV` is then true and the runtime reports every definition as inlined.

### Fast Refresh

`@vitejs/plugin-react` wraps modules for Fast Refresh, and a wrapped module fails in a worker with `window is not defined`. plugin-react 6 transforms only `.jsx` and `.tsx`, so `.fs.js` and `.fs.ts` output needs nothing. For `.fs.jsx` and `.fs.tsx`, exclude the worker entries and every project module a worker imports that exports a PascalCase name:

```js
react({
  exclude: [
    /\.worker\.(fs\.)?(jsx|tsx)$/,
    /Shared\.fs\.(jsx|tsx)$/, // a module that a worker imports
    /fable_modules[\\/]Fable\.WebWorker/, // optional: the package's runtime is .fs.js and never wrapped
  ],
}),
```

A runtime compiled from a project reference with `-e .fs.jsx` lands in your output folder as `.fs.jsx` and needs a pattern for that path instead.

Editing a module in a worker's import graph reloads the page, because the worker's copy has no hot-update boundary.

## What the plugin emits

For a `define` call without a constructor (JavaScript, no `-o`):

```js
Object.assign(
  () => new Worker(new URL("./Primes.worker.fs.js", import.meta.url), { type: 'module', name: "<id>" }),
  { workerId: "<id>", file: "Primes.worker.fs.js", moduleUrl: import.meta.url, dev: import.meta.env?.DEV }
)
```

TypeScript output reads `(import.meta as any).env?.DEV` and wraps the expression in `(... as any)`, so it type-checks without Vite's client types and under `strictNullChecks`.

The URL is the output file name. Without `-o` Fable writes `.fs.js` (`.fs.ts`), and with `-o` it writes `.js` (`.ts`). `-e` replaces either. Worker files from NuGet packages always get `.fs.js` (`.fs.ts`).

The ID is `<project>/<path>:<line>:<column>:<hash>`. Project and path come from the nearest `.fsproj` or `.fableproj` above the source file, and the hash is the first 8 hex digits of the file's SHA-256 with line endings normalized to LF. Every edit changes all IDs in the file, so a page that holds an old constructor after a hot reload gets "noHandler" and cannot reach a `define` that moved to the old position.

## Custom runtimes

`[<WorkerFactory>]` from `Fable.WebWorker.CompilerPlugins` works on any static member whose last parameter is the only optional one and has the type `unit -> 'T`. The plugin appends the constructor there, and the member reads `ctor?workerId`, `ctor?file`, `ctor?moduleUrl` and `ctor?dev`. Install `Fable.WebWorker.CompilerPlugins` on its own for this.

A call that passes its own constructor is left alone and takes the ID from the constructor's `workerId` property. A plain function has none, so its requests end in "noHandler" on the main thread. `?ctor = None` counts as no argument. A custom constructor must start a fresh worker that runs this runtime, or its requests never settle.

## Troubleshooting

Runtime and build messages start with `Fable.WebWorker:`.

| Message | Cause |
|---|---|
| the compiler plugin did not run | Fable skipped the plugin (it prints "Skipping Fable plugins"). |
| ... has no handler registered for this definition | `define` breaks a [rule](#rules-for-worker-definitions), or the worker file changed after the page loaded. |
| ... ran WebWorker.define more than once | Duplicate IDs, see [rules](#rules-for-worker-definitions). |
| ... was inlined into another module by an inline helper | An `inline` helper around `define`, or a [development build](#bundler-setup). |
| worker script error | The worker file failed to load. The text after it names the reason (`window is not defined`: [Fast Refresh](#fast-refresh)). |
| the worker constructor threw | `new Worker` failed, for example under a content security policy. |
| protocol version mismatch | Page and worker run different runtime copies. |
| another copy of the runtime with protocol version | A second runtime copy is loaded in the realm. It keeps its own state and installs no worker listener, so its definitions run on the main thread. |
| a worker reply could not be deserialized | The reply failed to decode on the page. |
| a request without an id was ignored | Another script posted a message with the `fableWebWorker` key. |
| warm-up of the worker ... got the reply | `warmUp` got "noHandler" or "ambiguous": same causes as the "no handler" and "more than once" rows. |

Fable's cache does not report a plugin error for an unchanged file again: use `--noCache` in CI or `dotnet fable clean` after a failed build. A Fable run that rewrites `fable_modules` under a running Vite dev server can end in `Failed to resolve import "./fable_modules/Fable.WebWorker..."`: restart Vite. A renamed worker file leaves its old output file behind.

## Migration from a string path

Replace `makeWorker ("./PrimesWorker" + extension) handler` with `WebWorker.define handler`, rename the file to `*.worker.fs` (and its `Compile Include`), make the handler return `JS.Promise`, start it with `WebWorker.start`, update the Fast Refresh exclude and delete the old output file.

## Development

[CONTRIBUTING.md](https://github.com/caroott/Fable.WebWorker/blob/main/CONTRIBUTING.md) covers building, testing and packing. MIT license, see [LICENSE](https://github.com/caroott/Fable.WebWorker/blob/main/LICENSE).
