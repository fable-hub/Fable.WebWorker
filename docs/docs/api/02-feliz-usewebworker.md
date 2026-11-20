---
title: Feliz.UseWebWorker
sidebar_position: 2
slug: feliz-usewebworker
description: The React.useWebWorker and React.useWebWorkerResult hooks.
---

Namespace `Feliz`. The module `UseWebWorker` is auto-opened and adds two members to `React`. It needs `Fable.WebWorker`.

## React.useWebWorker

```fsharp
[<Hook>]
static member useWebWorker:
    def: WorkerDef<'Req, 'Res> -> ('Req -> JS.Promise<'Res>)
```

Starts the worker of a definition while the component is mounted and returns a function that sends one request. The effect that starts the client is keyed on `def`, and it terminates the client when the component unmounts or `def` changes. That rejects the requests pending at the worker, and the function the hook returns swallows this one rejection. Any other error still reaches the caller.

The promise of such a request stays unsettled for the life of the page and holds the continuation that awaits it: the code after `let! r = dispatch req` never runs and never fails.

`Terminate` cancels a request only while the worker holds it. A request whose handler already runs on the main thread, as every request does without a `Worker` global or after a fallback, settles normally.

The returned function keeps its identity while `def` stays the same.

* A request that arrives before the effect has started the worker of the current definition, for example during render or from the effect of a child component, is queued and posted once the effect runs. Without a `Worker` global it then runs on the main thread.
* A request queued for a definition that was replaced before its effect ran is dropped, and one sent after the final unmount stays queued. Neither ever settles.
* A function kept from an earlier render sends to the worker of its own definition whenever that worker runs, also after the component switched to another definition and back. When the component uses another definition and that worker is gone, the request is never queued and never settles.

Pass a module-level value such as `Primes.Worker`. A definition created during rendering is a new value on every render and starts a new worker each time.

## React.useWebWorkerResult

```fsharp
[<Hook>]
static member useWebWorkerResult:
    def: WorkerDef<'Req, 'Res> -> (WorkerResult<'Res> option * ('Req -> unit))
```

Starts the worker of a definition like `React.useWebWorker` and returns the state of the latest request and a `run` function that takes a request and returns unit. The state is `None` until the first call to `run` and a [`WorkerResult`](/api/fable-webworker#workerresult) after that.

One request runs at a time. A request that arrives while another runs waits and replaces any request already waiting, so the worker computes fewer answers than there were calls to `run` when the calls outrun it. The outcome of an overtaken request is never reported. If the running request never settles, the waiting one never starts.

A changed definition keeps the last result, and a loaded one shows as `Reloading` on the next run. A request still running when the definition changes is abandoned, and the state returns to what it was before that request. `run` keeps its identity while `def` stays the same, so it is safe in a dependency array. To send a request whenever an input changes:

```fsharp
let result, run = React.useWebWorkerResult Products.Worker
React.useEffect ((fun () -> run {| query = query; limit = 10 |}), [| box query |])
```

In development, React StrictMode mounts, cleans up and mounts again. The cleanup cancels the request of the first mount, and `useWebWorkerResult` ignores that cancellation. A `run` that the second mount repeats settles normally. One guarded to happen once per component is not repeated, so its state stays `Loading`.

## Which one to use

Use `React.useWebWorkerResult`, which coalesces, in a component that shows the state of one request, such as a search box or a filter. Use `React.useWebWorker`, which does not, when the caller wants the promise of every request it sends.

Do not wrap `WebWorker.latestOnly` around the function of `useWebWorker`. That function never settles a cancelled request, so `latestOnly` never releases its slot and sends nothing more after the first React StrictMode mount.

Neither hook gives access to `InWorker` or `Terminate`. Use `WebWorker.start` when you need either, or a variable number of clients.
