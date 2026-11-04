---
title: Getting started
slug: /getting-started
description: Requirements, installation, a first worker and the Vite configuration.
---

import Tabs from '@theme/Tabs';
import TabItem from '@theme/TabItem';

## Requirements

Fable 5.24.0 or newer (older versions do not load the plugin, 5.26.0 is the newest tested) with JavaScript or TypeScript output. The test suite covers Vite 8. Vite 7 and other bundlers are not in it, although this documentation site builds with [webpack 5](/guides/bundler-setup#webpack).

## Install

```sh
dotnet add package Fable.WebWorker          # runtime, brings the plugin package along
dotnet add package Feliz.UseWebWorker       # optional React hook
dotnet add package Fable.Ripple.WebWorker   # optional Fable.Ripple signals
```

The packages are not on nuget.org yet. `./build.sh pack` writes them to `artifacts/feed` and prints the version. Add them with `--version <version> --source <repository>/artifacts/feed` ([CONTRIBUTING.md](https://github.com/caroott/Fable.WebWorker/blob/main/CONTRIBUTING.md)).

## Your first worker

These are the files a worker involves:

<Tabs queryString={false}>
<TabItem value="existing" label="Existing app" default>

```text
MyApp/
├── MyApp.fsproj      add Fable.WebWorker; list Primes.worker.fs before App.fs
├── Primes.worker.fs  new: one module-level WebWorker.define
├── App.fs            add WebWorker.start Primes.Worker where you need it
├── ...               the rest of the app stays as it is
└── vite.config.js    add worker: { format: "es" }
```

</TabItem>
<TabItem value="minimal" label="Minimal app">

```text
MyApp/
├── MyApp.fsproj      Fable.WebWorker package; Primes.worker.fs listed before App.fs
├── Primes.worker.fs  one module-level WebWorker.define
├── App.fs            WebWorker.start Primes.Worker
├── index.html        loads App.fs.js with <script type="module">
├── package.json      vite; start script: dotnet fable && vite
└── vite.config.js    worker: { format: "es" }
```

</TabItem>
</Tabs>

Put one worker into a file named `*.worker.fs`, and add it to the `Compile Include` list before the files that use it. `define` must run at module level ([rules](/guides/rules)):

```fsharp title="Primes.worker.fs"
module MyApp.Primes

open Fable.Core
open Fable.WebWorker

let private countPrimesBelow (limit: int) =
    let mutable count = 0

    for n in 2 .. limit - 1 do
        let mutable d = 2

        while d * d <= n && n % d <> 0 do
            d <- d + 1

        if d * d > n then
            count <- count + 1

    count

let Worker =
    WebWorker.define (fun (limit: int) -> promise { return countPrimesBelow limit })
```

The handler takes the request and returns a `JS.Promise` of the result. The compiler plugin adds the worker URL and an ID to the call, so nothing names the file. Start the worker from any other module and send it requests:

```fsharp title="App.fs"
open Fable.WebWorker
open MyApp

let client = WebWorker.start Primes.Worker
client.Dispatch 10000000 |> Promise.iter (printfn "%d primes")
```

In a Feliz component, `React.useWebWorker` starts the worker with the component and stops it on unmount. In a Fable.Ripple component, `Signal.WebWorker.map` turns a request signal into a result signal:

```fsharp
// open Feliz
let _, dispatch = React.useWebWorker Primes.Worker

// open Fable.Ripple.WebWorker, where limit is a Signal<int> or a Var<int>
let primes = limit |> Signal.WebWorker.map Primes.Worker
```

When the worker cannot answer, the client runs the request on the main thread and logs why ([fallback](/guides/fallback-and-errors#fallback)). Fable loads the plugin from the package. If it prints "Skipping Fable plugins", the plugin did not run ([troubleshooting](/guides/troubleshooting)).

## Vite

```js title="vite.config.js"
import { defineConfig } from "vite";

export default defineConfig({ worker: { format: "es" } });
```

`.jsx` or `.tsx` output also needs the [Fast Refresh exclude](/guides/bundler-setup#fast-refresh). Electron, `NODE_ENV` and webpack are covered in [bundler setup](/guides/bundler-setup).

## Where to go next

* The [recipes](/recipes) are user stories with complete code, most with a live demo.
* The [Feliz component](/recipes/feliz-component) recipe shows `React.useWebWorker` in a React app, and the [Ripple component](/recipes/ripple-component) recipe shows `Signal.WebWorker.map` and `Signal.WebWorker.start` in a Fable.Ripple app.
