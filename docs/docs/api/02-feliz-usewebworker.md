---
title: Feliz.UseWebWorker
sidebar_position: 2
slug: feliz-usewebworker
description: The React.useWebWorker hook.
---

Namespace `Feliz`. The module `UseWebWorker` is auto-opened and adds one member to `React`. It needs `Fable.WebWorker`.

## React.useWebWorker

```fsharp
[<Hook>]
static member useWebWorker:
    def: WorkerDef<'Req, 'Res> -> WorkerDef<'Req, 'Res> * ('Req -> JS.Promise<'Res>)
```

Starts the worker of a definition while the component is mounted and returns the definition together with a function that sends one request. The effect that starts the client is keyed on `def`, and it terminates the client when the component unmounts or `def` changes. Pending requests then stay unsettled.

The returned function keeps its identity while `def` stays the same. A request that arrives before the effect has started the worker of the current definition, or after the client fell back to the main thread, runs the handler on the main thread. A handler that throws synchronously gives a rejected promise.

Pass a module-level value such as `Primes.Worker`. A definition created during rendering is a new value on every render and starts a new worker each time.

The hook returns no `InWorker` flag and no way to call `Terminate`. Use `WebWorker.start` when you need either, or a variable number of clients.
