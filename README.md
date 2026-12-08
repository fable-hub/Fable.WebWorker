# Fable.WebWorker

Start a web worker from F# without a string path to the worker file. A Fable compiler plugin adds `new Worker(new URL("./<file>", import.meta.url), { type: 'module', name: '<name>' })` to each worker definition, which is the form Vite bundles, and the URL follows renames. A small runtime answers requests in the worker and falls back to the main thread when the worker cannot answer.

## Quick start

```sh
dotnet add package Fable.WebWorker          # runtime, brings the plugin package along
dotnet add package Feliz.UseWebWorker       # optional React hook
dotnet add package Fable.Ripple.WebWorker   # optional Fable.Ripple signals
```

The packages are not on nuget.org yet. `./build.sh pack` writes them to `artifacts/feed` and prints the version. Add them with `--version <version> --source <repository>/artifacts/feed` ([CONTRIBUTING.md](https://github.com/fable-hub/Fable.WebWorker/blob/main/CONTRIBUTING.md)).

Requirements: Fable 5.24.0 or newer (older versions do not load the plugin, 5.26.0 is the newest tested) with JavaScript or TypeScript output. The tests run on Vite 8. Vite 7 and other bundlers are untested.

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
let result, run = React.useWebWorkerResult Primes.Worker // state of the latest request, coalesces
React.useEffect ((fun () -> run 10000000), [||]) // result is None until the first run

// or in a Fable.Ripple component (open Fable.Ripple.WebWorker), where limit is a Signal<int> or a Var<int>
let primes = limit |> Signal.WebWorker.map Primes.Worker
```

```js
// vite.config.js
import { defineConfig } from "vite";

export default defineConfig({ worker: { format: "es" } });
```

`.jsx` or `.tsx` output also needs the [Fast Refresh exclude](https://fable-hub.github.io/Fable.WebWorker/guides/bundler-setup#fast-refresh).

The [documentation](https://fable-hub.github.io/Fable.WebWorker/) has recipes with live demos, guides and the API reference. The [Feliz playground](https://github.com/fable-hub/Fable.WebWorker/blob/main/playground/feliz/README.md) shows the worker, fallback and hook behaviour in a React app, and the [Ripple playground](https://github.com/fable-hub/Fable.WebWorker/blob/main/playground/ripple/README.md) shows `Signal.WebWorker.map` and `Signal.WebWorker.start` in a Fable.Ripple app.

## Good to know

* Call `define` once per worker at module level. Helpers and loops around the call break this. Name worker files `*.worker.fs`, the pattern the Fast Refresh exclude matches ([rules](https://fable-hub.github.io/Fable.WebWorker/guides/rules)).
* Requests and results are structured clones: send records, arrays, unions and primitives ([handlers](https://fable-hub.github.io/Fable.WebWorker/guides/fallback-and-errors#handler-assumptions)).
* When the worker cannot answer, the client runs the request on the main thread and logs why ([fallback](https://fable-hub.github.io/Fable.WebWorker/guides/fallback-and-errors#fallback)). A handler can then run twice, so keep handlers pure.
* Everything the worker file imports ends up in the worker bundle: keep React, Fable.Ripple and DOM code out.
* The page imports the worker module too, so the handler and its imports are in the page bundle, and module-level code of a worker file runs on the main thread when the page loads. A heavy dependency belongs behind a dynamic import inside the handler ([shared code](https://fable-hub.github.io/Fable.WebWorker/recipes/shared-code#keep-a-heavy-dependency-out-of-the-page-bundle)).
* Build production bundles with `NODE_ENV` unset or `production` ([bundler setup](https://fable-hub.github.io/Fable.WebWorker/guides/bundler-setup)).

## Development

[CONTRIBUTING.md](https://fable-hub.com/fable-hub/Fable.WebWorker/blob/main/CONTRIBUTING.md) covers building, testing and packing. MIT license, see [LICENSE](https://github.com/fable-hub/Fable.WebWorker/blob/main/LICENSE).
