# Fable.WebWorker

Fable.WebWorker lets F# code start a web worker without writing the path of the worker file. A Fable compiler plugin adds the `new Worker(new URL(...))` constructor to each worker definition at compile time, and a small runtime answers requests in the worker and falls back to the main thread when it cannot.

A worker file that passes its own path as a string breaks silently when someone renames the file, and Vite only bundles a worker that is written as `new Worker(new URL("<literal>", import.meta.url))`. The plugin writes that literal from the real output path of the worker file, so a rename needs no F# edit.

## Packages

| Package | Contents |
|---|---|
| `Fable.WebWorker` | The runtime (F# sources that Fable compiles). It depends on `Fable.WebWorker.CompilerPlugins`. |
| `Fable.WebWorker.CompilerPlugins` | The Fable compiler plugin, shipped as a DLL without Fable sources. |
| `Feliz.UseWebWorker` | A React hook for Feliz. It depends on `Fable.WebWorker`. |

```sh
dotnet add package Fable.WebWorker
dotnet add package Feliz.UseWebWorker
```

`Fable.WebWorker` brings the plugin package along. Add `Fable.WebWorker.CompilerPlugins` on its own only when your project ships a runtime of its own (see [Projects with their own runtime](#projects-with-their-own-runtime)).

The packages are not on nuget.org yet. Build them into a local feed with `./build.sh pack` and install from that folder:

```sh
./build.sh pack
dotnet add package Fable.WebWorker --version <printed version> --source <repository>/artifacts/feed
```

The last line of the pack output names the version. [CONTRIBUTING.md](CONTRIBUTING.md) describes the feed and the version scheme.

Requirements:

* Fable 5.24.0. Older Fable versions are not supported and the plugin does not load on them. Newer versions are untested.
* Vite 8. The tests run on Vite 8. Vite 7 is untested. The facts in [Fast Refresh](#fast-refresh) are for Vite 8 with `@vitejs/plugin-react` 6.
* Fable's JavaScript or TypeScript output.

## Usage

The worker file defines the worker at module level. By convention its name ends in `.worker.fs`, which lets one bundler pattern match every worker entry.

```fsharp
// Primes.worker.fs
module MyApp.Primes

open Fable.Core
open Fable.WebWorker

let private countPrimesBelow (limit: int) =
    let composite = Array.zeroCreate<bool> (max limit 2)
    let mutable count = 0

    for n in 2 .. limit - 1 do
        if not composite.[n] then
            count <- count + 1

            if n <= limit / n then
                for m in n * n .. n .. limit - 1 do
                    composite.[m] <- true

    count

let Worker = WebWorker.define (fun (limit: int) -> promise { return countPrimesBelow limit })
```

A caller refers to the definition by its module and value name. The file name never appears, so a typo or a rename is a compile error.

```fsharp
open Fable.Core
open Fable.WebWorker
open MyApp

let client = WebWorker.start Primes.Worker

promise {
    let! count = client.Dispatch 10000000
    printfn "%d primes" count
}
|> Promise.start
```

`WebWorker.start` returns a `WorkerClient<'Req, 'Res>` with these members:

| Member | Meaning |
|---|---|
| `Dispatch: 'Req -> JS.Promise<'Res>` | Sends one request. The promise rejects when the handler throws or rejects, when the request cannot be cloned (`postMessage` throws a `DataCloneError`), and when the result cannot be cloned in the worker (it arrives as an error reply). |
| `Terminate: unit -> unit` | Stops the worker. Later requests run on the main thread. |
| `mutable InWorker: bool` | True while requests go to a worker. It turns false after a fallback or a call to `Terminate`. |

The other functions are `WebWorker.isWorkerScope ()` (true inside a dedicated worker) and `WebWorker.warmUp` (see [Runtime behaviour](#runtime-behaviour)).

### React hook

`Feliz.UseWebWorker` adds `React.useWebWorker` to Feliz:

```fsharp
open Fable.Core
open Feliz
open MyApp

[<ReactComponent>]
let PrimeCounter () =
    let _, dispatch = React.useWebWorker Primes.Worker
    let count, setCount = React.useState 0

    Html.button [
        prop.text $"Primes below one million: {count}"
        prop.onClick (fun _ -> dispatch 1000000 |> Promise.iter setCount)
    ]
```

The hook has the signature `useWebWorker (def: WorkerDef<'Req,'Res>) : WorkerDef<'Req,'Res> * ('Req -> JS.Promise<'Res>)`. It starts the client in an effect keyed on the definition and terminates it when the component unmounts. The returned `dispatch` is stable between renders. A request that arrives before the effect has started the worker for the current definition (also right after the definition changed), or after a fallback, runs on the main thread.

Pass a module-level value such as `Primes.Worker`. A definition created during rendering is a new value on every render and would start a new worker each time.

## What the plugin emits

The attribute `[<WorkerFactory>]` sits on `WebWorker.define`. When a call leaves out the optional constructor argument, the plugin appends one. For JavaScript output compiled without `-o`, the expression is (formatted here over several lines):

```js
Object.assign(
  () => new Worker(new URL("./Primes.worker.fs.js", import.meta.url), { type: 'module', name: "<id>" }),
  { workerId: "<id>", file: "Primes.worker.fs.js", moduleUrl: import.meta.url, dev: import.meta.env?.DEV }
)
```

TypeScript output differs in two places. The dev flag reads `(import.meta as any).env?.DEV`, because `import.meta.env` is not on TypeScript's `ImportMeta` type without Vite's client types. The whole expression is wrapped as `(Object.assign(...) as any)`, because under `strictNullChecks` its intersection type does not fit the optional constructor parameter. The `new Worker(new URL(...))` part is the same text in both languages. The example below is for output compiled with `-o` and `--lang typescript`, so the file name ends in `.ts`.

```ts
(Object.assign(
  () => new Worker(new URL("./Primes.worker.ts", import.meta.url), { type: 'module', name: "<id>" }),
  { workerId: "<id>", file: "Primes.worker.ts", moduleUrl: import.meta.url, dev: (import.meta as any).env?.DEV }
) as any)
```

The URL is the file name of the output file and never contains a folder. The URL is relative to the module that contains it, and that module sits next to the worker file. The extension follows Fable's output settings. Without `-o` Fable writes `.fs.js` (`.fs.ts` for TypeScript), as in the JavaScript example. With `-o` it writes `.js` (`.ts`), as in the TypeScript example, and `-e` replaces the extension in both cases. A worker file that comes from a NuGet package always gets `.fs.js` (or `.fs.ts` for TypeScript), because Fable writes package sources with the default extension whatever `-e` and `-o` say.

The worker ID has this form:

```
<project name>/<path in the project>:<line>:<column>:<hash>
```

The project name is the name of the nearest project file above the source file (`.fsproj` or `.fableproj`, without the extension). The path is relative to the folder of that project file and uses `/` as separator. This also works for referenced projects and for NuGet packages, where Fable renames the project file to `.fableproj`. The hash is the first eight hex digits of the SHA-256 of the source file, with line endings normalized to LF.

The hash exists because every edit of the file then changes all IDs in it. A page that still holds an old constructor after a hot reload cannot match a different `define` that moved to the old line and column. That page gets a "no handler" reply and falls back to the main thread until it reloads.

The ID goes into the page code and the worker code from the same emitted expression. The worker receives it as its `name`.

## Rules for worker definitions

Call `WebWorker.define` at module level of the worker file. A call inside a function, a `lazy` value, a class, a component or after an `await` registers its handler too late or not at all, and the plugin cannot see this. The runtime catches the result: the worker answers "no handler" and the client falls back.

One call site is one worker. These shapes are not supported:

* A wrapper function around `define` that is called more than once.
* A loop or `List.map WebWorker.define` over several handlers.
* An `inline` helper that contains the call.

What happens depends on the shape. A call site that runs more than once produces duplicate IDs on the page. `define` marks the ID, and `WebWorker.start` logs a console error and runs that definition on the main thread. An `inline` helper copies the call into the module of each caller. The dev server catches this (the emitted `file` differs from the module that runs the code) and runs the definition on the main thread with a console error. A production build cannot compare the names, so test inline helpers in the dev server. A wrapper that is used once receives the URL of the file that contains the wrapper. That file starts a worker without a handler for this ID, and the client ends in "no handler" and falls back.

At compile time the plugin warns when the handler argument is a parameter or a local value, which is the usual sign of a wrapper.

A worker bundle contains everything the worker file imports. Keep React and DOM code out of that graph. A worker file that references another worker file pulls the other file's code into its bundle, so put shared types into a module without a `define`.

The plugin rejects these inputs with a build error:

* An output file name with characters outside `A-Z a-z 0-9 . _ -`. A `#` would start a URL fragment, and quotes, spaces and `%` need escaping.
* A call without a source range.
* A `[<WorkerFactory>]` member of the wrong shape.

Non-JS targets (Python, Rust, Dart, Beam, PHP) get a warning, and the plugin leaves the call alone.

### Projects with their own runtime

The attribute `WorkerFactory` lives in `Fable.WebWorker.CompilerPlugins` and is public. A project that wants a different runtime can put it on its own member. The member must be static and must have exactly one optional parameter. That parameter must come last and must have the type `unit -> 'T`:

```fsharp
open Fable.Core
open Fable.WebWorker.CompilerPlugins

type MyWorkers =
    [<WorkerFactory>]
    static member define(handle: 'Req -> JS.Promise<'Res>, ?ctor: unit -> MyInstance) : MyDef<'Req, 'Res> =
        // read ctor?workerId, ctor?file, ctor?moduleUrl and ctor?dev if needed
        failwith "build the definition here"
```

The plugin counts the arguments of each call against the member's parameters. A second optional parameter would break that count, so a module function, an instance member, a member without an optional parameter, one with two of them, and one whose last parameter has another type all fail the build.

### Explicit constructors and main-thread definitions

A call that passes a constructor is left alone, and the definition takes its ID from a `workerId` property of the constructor function. A plain function has none. The definition then has an empty ID, the worker registers no handler for it, and requests end in "no handler" and run on the main thread. Passing `?ctor = None` is the same as leaving the argument out, so the plugin still adds a constructor.

To get a definition that always runs on the main thread, change the result:

```fsharp
let MainThread = { Primes.Worker with Ctor = None }
```

## Runtime behaviour

Requests and replies are tagged messages. A request is `{ fableWebWorker: 1, id, target, req }`, where `target` is the definition's ID, and a reply carries `kind` `"ok"`, `"error"`, `"noHandler"` or `"ambiguous"`. The worker answers each request with the handler registered under its `target`, so a client only receives answers from its own definition. Messages without the `fableWebWorker` key are ignored on both sides, so a worker can run its own message protocol next to the runtime.

The client falls back to the main thread in these cases:

* The definition has no constructor. `define` logs a console warning when it runs without the plugin.
* The page has no `Worker` global.
* `define` ran more than once on the page for one worker ID, for example in a loop, in `List.map WebWorker.define` or through a function value used twice (the duplicate-ID check). A hot-reload rerun of the same module does not count.
* The dev server inlined `define` into another module (the inlining check, which runs only when `import.meta.env.DEV` is true).
* The constructor throws.
* The worker reports a script error.
* The worker answers "no handler" or "ambiguous".
* A reply carries a protocol version the page does not speak.
* A reply cannot be deserialized (the worker's `onmessageerror` event).

The first four cases are decided in `WebWorker.start`, before any worker exists, so every request of that client runs on the main thread. A missing `Worker` global logs nothing. The other cases log a console message that names the likely cause. A fallback after the start terminates the worker, then runs the request that triggered it, all other pending requests and every later request on the main thread.

`Dispatch` rejects its promise when the handler throws or rejects. It also rejects when `postMessage` throws a `DataCloneError` for the request, and when the worker cannot clone the result. A fallback does not reject a promise, and neither does a worker that fails to start.

Notes on what a handler may assume:

* Execution is at least once. A request that was already running in the worker when a fallback began runs again on the main thread, and the worker's late result is ignored. Handlers should be pure.
* Requests and results cross the boundary by structured clone, so use plain data: records, arrays, primitives and unions. Fable lists, maps, sets and class instances lose their prototype in worker mode. The main-thread fallback passes the original object, so the same code can see different values in the two modes.
* Do not change a request until its promise settles. The worker gets a copy at dispatch time, and a replay on the main thread uses your object.
* `Terminate` leaves pending requests unsettled. Components that unmount would otherwise log rejected promises.
* An explicit constructor must start a fresh worker that runs this runtime. A script without the runtime sends neither a reply nor an error, and its requests wait.
* There is no timeout. The first worker script can take several seconds behind a dev server, and a timeout would trigger a fallback on a healthy worker. A worker that the browser kills without an event is not detected.

### Warm-up

`WebWorker.warmUp (def: WorkerDef<'Req, 'Res>, req: 'Req, ?timeoutMs: int) : JS.Promise<unit>` starts the definition's worker once, sends it one request and terminates it. It is meant for Storybook and vitest-browser loaders, where the first worker script waits behind the transform of every story. The handler runs once with `req`. The promise never rejects. It resolves after the first reply, after a script error, when the constructor throws, and after the timeout (60000 ms by default). It resolves at once when the definition has no constructor or the page has no `Worker`. A "no handler" or "ambiguous" reply is logged with the worker ID.

TypeScript callers cannot import `warmUp` from the package, because the output path of the package carries its version. Re-export it from an F# module of your own and import that module:

```fsharp
module MyApp.Warm

open Fable.WebWorker

let warmUp (def: WorkerDef<'Req, 'Res>) (req: 'Req) = WebWorker.warmUp (def, req)
```

## Vite setup

Set the worker format explicitly. Both `'es'` and `'iife'` produce one self-contained worker file for this plugin's output.

```js
// vite.config.js
import { defineConfig } from "vite";

export default defineConfig({
  worker: { format: "es" },
});
```

An Electron app that loads the production build from `file://` also needs `base: './'`.

Build the production bundle with `NODE_ENV` unset or set to `production`. A build with `NODE_ENV=development` or `NODE_ENV=test` is a Vite development build, so `import.meta.env.DEV` is true in it. The runtime then reports every definition as inlined and runs it on the main thread.

### Fast Refresh

The facts in this section are for Vite 8 with `@vitejs/plugin-react` 6. Vite 7 with plugin-react 5 is untested here.

`@vitejs/plugin-react` wraps modules for Fast Refresh. A wrapped module in a worker's import graph fails inside the worker with `Uncaught ReferenceError: window is not defined`, and the client falls back to the main thread with a console error.

With Vite 8 and `@vitejs/plugin-react` 6, only output with the extension `.jsx` or `.tsx` receives the transform. A project that emits `.fs.js` or `.fs.ts` needs no exclude. A project that emits `.fs.jsx` or `.fs.tsx` must exclude two kinds of module:

* The worker entries, which the pattern `/\.worker\.(fs\.)?(jsx|tsx)$/` covers.
* Every project module that a worker imports and that exports a PascalCase name (types, records, components).

```js
// vite.config.js
import { defineConfig } from "vite";
import react from "@vitejs/plugin-react";

export default defineConfig({
  plugins: [
    react({
      exclude: [
        /\.worker\.(fs\.)?(jsx|tsx)$/,
        /Shared\.fs\.(jsx|tsx)$/, // a module that a worker imports
        /fable_modules[\\/]Fable\.WebWorker/, // optional
      ],
    }),
  ],
  worker: { format: "es" },
});
```

A module whose exports are all lowercase is not wrapped. The runtime package pattern is optional, because the runtime is emitted as `.js` or `.ts` and never wrapped today. It guards against toolchains that wrap more files.

Editing a module in a worker's import graph makes Vite reload the page. This holds with the exclude in place, because the worker's copy of the module has no hot-update boundary.

### Other bundlers

webpack 5 supports the same `new Worker(new URL(...))` form, but the plugin's output is untested there. Other bundlers are untested.

## Troubleshooting

The messages below start with `Fable.WebWorker:` in the console.

| Message | Meaning |
|---|---|
| the compiler plugin did not run, so the worker runs on the main thread | The definition has no constructor. Fable skipped the plugin (it prints "Skipping Fable plugins" in environments that cannot load them). |
| the worker ... has no handler registered for this definition | The worker started but holds no handler for this ID. Common causes: `define` is not at module level, `define` sits in a wrapper or `inline` helper from another file, or the worker file changed after the page loaded (reload the page). |
| the worker ... has one call site that ran WebWorker.define more than once | Duplicate IDs. Look for a wrapper, a loop, `List.map WebWorker.define` or an `inline` helper that is used twice. |
| WebWorker.define for the worker ... was inlined into another module by an inline helper | The dev server found an `inline` helper around `define`. Call `define` directly. A production bundle built with `NODE_ENV=development` or `NODE_ENV=test` reports every definition this way (see [Vite setup](#vite-setup)). |
| worker script error | The worker file failed to load or threw while loading. The message that follows has the reason. A Fast Refresh wrapper gives `window is not defined`. |
| the worker constructor threw | `new Worker` failed, for example because of a content security policy. |
| protocol version mismatch | The page and the worker use different copies of the runtime with different protocol versions. |
| a worker reply could not be deserialized | The reply failed to decode on the page. |
| another copy of the runtime with protocol version | An earlier copy of the runtime with another protocol version is loaded in the same realm. This copy keeps its own state and installs no worker listener, so its definitions run on the main thread. |
| a request without an id was ignored | The worker received a message with the `fableWebWorker` key and no `id`. Another script on the page posted it. |
| warm-up of the worker ... got the reply | `WebWorker.warmUp` received a "noHandler" or "ambiguous" reply. The two rows about a missing handler and a repeated `define` list the causes. |

Build-time messages come from the plugin. They start with `Fable.WebWorker:` and name the member, the file name or the argument count that caused them.

Fable's incremental cache hides plugin errors. A run after a failed one can skip an unchanged file and pass, because Fable does not report a plugin error for a file again. Use `--noCache` in CI, or run `dotnet fable clean` after a failed build.

`fable watch` keeps the plugin it loaded at startup. After a change to the plugin source, restart watch. [CONTRIBUTING.md](CONTRIBUTING.md) has the details.

A Fable run that deletes and rewrites `fable_modules` while the Vite dev server runs, for example a run with `--noCache`, can leave the server unable to resolve the runtime (`Failed to resolve import "./fable_modules/Fable.WebWorker..."`). Restart the dev server.

Fable leaves the old output file in place when you rename a worker file. Delete the stale `.fs.js` (or `.jsx`, `.ts`, `.tsx`) file by hand or clean the output folder.

## Migration from a string path

A worker module that builds its own URL from a string looks like this:

```fsharp
// PrimesWorker.fs
let Worker = makeWorker ("./PrimesWorker" + extension) (fun (limit: int) -> promise { return countPrimesBelow limit })
```

The replacement drops the path and the extension:

```fsharp
// Primes.worker.fs
let Worker = WebWorker.define (fun (limit: int) -> promise { return countPrimesBelow limit })
```

Steps:

1. Rename the file to `*.worker.fs` and update its `Compile Include`.
2. Replace the creation call with `WebWorker.define`. The handler returns a `JS.Promise`.
3. Code that started workers from the old value now calls `WebWorker.start Primes.Worker` and `Dispatch`.
4. Update the Fast Refresh exclude as described above.
5. Delete the old output file of the renamed worker.

## Development

Build, test and pack instructions are in [CONTRIBUTING.md](CONTRIBUTING.md).

## License

MIT. See [LICENSE](LICENSE).
