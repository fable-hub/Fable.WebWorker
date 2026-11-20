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

Starts the worker of a definition while the component is mounted and returns the definition together with a function that sends one request. The effect that starts the client is keyed on `def`, and it terminates the client when the component unmounts or `def` changes. The runtime rejects the requests that are pending at that moment and the function the hook returns swallows that one rejection, so the caller's promise stays unsettled. Any other error from a request in flight at that moment still reaches the caller.

The promise of such a request stays unsettled for the life of the page and holds the continuation that awaits it: the code after `let! r = dispatch req` never runs and never fails.

`Terminate` cancels a request only while the worker holds it. A request whose handler already runs on the main thread, as every request does without a `Worker` global or after a fallback, settles normally.

The returned function keeps its identity while `def` stays the same.

* A request that arrives before the effect has started the worker of the current definition, for example during render or from the effect of a child component, is queued and posted once the effect runs. Without a `Worker` global it then runs on the main thread.
* A request queued for a definition that was replaced before its effect ran is dropped, and one sent after the final unmount stays queued. Neither ever settles.

Pass a module-level value such as `Primes.Worker`. A definition created during rendering is a new value on every render and starts a new worker each time.

The hook returns no `InWorker` flag and no way to call `Terminate`. Use `WebWorker.start` when you need either, or a variable number of clients.
