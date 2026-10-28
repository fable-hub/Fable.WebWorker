---
title: Fable.Ripple.WebWorker
sidebar_position: 3
slug: fable-ripple-webworker
description: Signal.WebWorker.start, Signal.WebWorker.map and WorkerResult.
---

Namespace `Fable.Ripple.WebWorker`. It needs `Fable.WebWorker` and `Fable.Ripple`. `Signal.WebWorker` merges into Fable.Ripple's `Signal` module: with both namespaces open, `Signal.map` and `Signal.WebWorker.map` resolve.

## WorkerResult

```fsharp
[<RequireQualifiedAccess>]
type WorkerResult<'Res> =
    | Loading
    | Reloading of 'Res
    | Loaded of 'Res
    | Failed of string
```

The state of the latest request of `Signal.WebWorker.map`. The cases need the type name (`WorkerResult.Loading`), so a `RemoteData` type of your own with the same case names, as in Fable.Ripple's async data guide, cannot shadow them.

* `WorkerResult.Loading`: a request is running and no result has loaded since the start or since the last failure.
* `WorkerResult.Reloading`: a newer request is running. The value is the last result that loaded.
* `WorkerResult.Loaded`: the latest request has finished.
* `WorkerResult.Failed`: the latest request failed. The text is the message of the error, or the text of any other rejection value.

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
