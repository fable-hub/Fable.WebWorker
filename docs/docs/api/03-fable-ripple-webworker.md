---
title: Fable.Ripple.WebWorker
sidebar_position: 3
slug: fable-ripple-webworker
description: Signal.WebWorker.start, Signal.WebWorker.map and Signal.WebWorker.mapLatest.
---

Namespace `Fable.Ripple.WebWorker`. It needs `Fable.WebWorker` and `Fable.Ripple`. `Signal.WebWorker` merges into Fable.Ripple's `Signal` module: with both namespaces open, `Signal.map` and `Signal.WebWorker.map` resolve.

[`WorkerResult`](/api/fable-webworker#workerresult) is in the core package.

## Signal.WebWorker.start

```fsharp
val start: def: WorkerDef<'Req, 'Res> -> WorkerClient<'Req, 'Res>
```

`WebWorker.start` that terminates the worker when the current Fable.Ripple scope is disposed. Outside a scope nothing disposes it, so call `Terminate` on the returned client.

## Signal.WebWorker.map

```fsharp
val map: def: WorkerDef<'Req, 'Res> -> request: Signal<'Req> -> Signal<WorkerResult<'Res>>
```

Sends the current value of `request` (a `Signal` or a `Var`), and the new value after each change, to a worker and returns the state of the latest request as a signal. Results of overtaken requests are dropped. The worker and the subscription stop when the current scope is disposed. Outside a scope nothing stops them, so call `map` inside one, for example `Signal.root`.

`Signal.root` returns the value of its function and a handle that disposes the scope:

```fsharp
open Fable.Ripple
open Fable.Ripple.WebWorker
open Fable.WebWorker

let _, scope =
    Signal.root (fun () ->
        let limit = Var.create 1000
        let primes = limit |> Signal.WebWorker.map Primes.Worker

        Signal.subscribe
            (fun state ->
                match state with
                | WorkerResult.Loaded reply -> printfn $"{reply.count} primes"
                | WorkerResult.Failed message -> printfn $"failed: {message}"
                | _ -> ())
            primes
        |> ignore

        limit.Value <- 2000
    )

// Terminates the worker and drops the subscription.
scope.Dispose()
```

After a fallback `map` keeps sending every change, now to the main thread. A synchronous handler then blocks the page while it runs, so `Loading` may never become visible. The request in flight when the fallback began runs a second time.

## Signal.WebWorker.mapLatest

```fsharp
val mapLatest: def: WorkerDef<'Req, 'Res> -> request: Signal<'Req> -> Signal<WorkerResult<'Res>>
```

Like `map`, with one request at the worker at a time. An input that arrives while a request runs waits, and a newer input replaces it, so only the latest input that arrives during one request is sent. When each request finishes before the next input arrives, every input is sent. The signal shows the outcome of the latest input only, with the same transitions as `map`.

Disposing the scope leaves the signal as it was, because the running and the waiting request reject with the termination error, which `mapLatest` ignores. With `Ctor = None` or after a fallback, a handler that already runs on the main thread cannot be cancelled, so it finishes and, with nothing waiting, `mapLatest` writes its outcome into the signal.

`mapLatest` is built on [`WebWorker.latestOnly`](/api/fable-webworker#latestonly): a waiting input starts when the active request settles, and never if that request never settles. `map` sends every input at once.
