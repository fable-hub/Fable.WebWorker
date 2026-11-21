---
title: Rules for worker definitions
sidebar_position: 1
slug: rules
description: Where WebWorker.define may be called, and what breaks when it is not.
---

`define` must run at module level of the worker file. Inside a function, `lazy`, a class, a component or after an `await` it registers its handler too late or not at all: the worker answers "noHandler" and the client falls back.

Name worker files `*.worker.fs`, the pattern the [Fast Refresh exclude](/guides/bundler-setup#fast-refresh) matches.

One call site is one worker:

* A wrapper called more than once or a loop (`List.map WebWorker.define` included) gives duplicate IDs. `start` logs an error and runs the definition on the main thread.
* An `inline` helper copies the call into each caller's module. The dev server detects this and falls back with an error. A production build cannot, so try inline helpers in the dev server.
* A wrapper used once gets the URL of the wrapper's file, which has no handler for the ID, so the client falls back on "noHandler".

The plugin warns when the handler is a parameter or a local value, the usual sign of a wrapper. A worker file that references another worker file pulls that file's code into its bundle, so put shared types into a module without a `define`.

The page imports the worker module as well, so the handler and everything it imports are in the page bundle, and module-level code of a worker file runs on the main thread when the page loads ([search while typing](/recipes/search-while-typing#watch-out)). Guard such code with `WebWorker.isWorkerScope ()`, and keep a heavy dependency behind a dynamic import inside the handler ([shared code](/recipes/shared-code#keep-a-heavy-dependency-out-of-the-page-bundle)).

The build fails on an output file name with characters outside `A-Z a-z 0-9 . _ -`, a call without a source range, an argument count that matches neither form of the member, a source file with no `.fsproj` or `.fableproj` above it, and a `[<WorkerFactory>]` member of the [wrong shape](/guides/how-it-works#custom-runtimes). Targets other than JavaScript and TypeScript get a warning and no constructor.

## Task handlers

`WebWorker.defineTask` takes a handler that returns a `Task<'Res>`, so the handler can be a `task { }` block. It follows the rules above. `client.Dispatch` and the dispatch function of `React.useWebWorker` return promises, and `Signal.WebWorker.map` returns a signal, for either kind of definition.

Use `defineTask` for code that also runs on .NET, and for handlers written in the .NET style. Use `define` with `promise { }` for handlers that await JS APIs or Fable libraries that return promises.

```fsharp
let Worker = WebWorker.defineTask (fun (n: int) -> task {
    do! Task.Delay 10
    return n * 2
})
```

* In Fable a `Task<'T>` is a JS promise at runtime, and `task { }` starts eagerly like `promise { }`. F# `async` is cold.
* Inside `task { }`, `let!` of a `JS.Promise` does not compile. Cast it with `unbox<Task<_>> p` or use `Async.AwaitPromise`. Inside `promise { }`, `let!` of a `Task` does not compile.
* fable-library 5.24 to 5.27 implements `TaskCompletionSource`, `Task.FromResult`, `Task.Delay` and the awaiter. `Task.WhenAll`, `Task.WhenAny`, `Task.Run`, `Task.Yield`, `Task.CompletedTask` and `.ContinueWith` compile and fail at runtime. `Task.Delay(ms, ct)` works and cancels with `OperationCanceledException`.
* Fable 5.26 and 5.27 emit `task { }` in a form that `tsc` rejects with TS2347, so a TypeScript target needs `define`. JavaScript output works. This repository's tests cover 5.26.0.
* On .NET a `task { }` handler runs, and a `promise { }` handler throws "You've hit dummy code used for Fable bindings". Touching a `WorkerDef` value on .NET throws, because the runtime installs its message listener when the module initializes. A file that .NET compiles therefore holds the handler without `define`, `JS.Promise`, `Emit` or `Fable.Promise`, and only the `*.worker.fs` file calls `defineTask` ([test the handler on .NET](/recipes/testing#test-the-handler-on-net)).
