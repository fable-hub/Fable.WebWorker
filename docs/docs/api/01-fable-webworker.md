---
title: Fable.WebWorker
sidebar_position: 1
slug: fable-webworker
description: The runtime package. WebWorker.define, WebWorker.start, WorkerDef, WorkerClient, WorkerInstance, isWorkerScope and warmUp.
---

Namespace `Fable.WebWorker`. The package contains the runtime and brings `Fable.WebWorker.CompilerPlugins` along. Requests and results cross the worker boundary by structured clone, so use plain data: records, arrays, primitives and unions ([handler assumptions](/guides/fallback-and-errors#handler-assumptions)).

## WebWorker

An abstract sealed class that holds the static members below.

### define

```fsharp
static member define:
    handle: ('Req -> JS.Promise<'Res>) * ?ctor: (unit -> WorkerInstance) -> WorkerDef<'Req, 'Res>
```

Defines a worker. Call it at module level in the file that becomes the worker ([rules](/guides/rules)). The compiler plugin supplies `ctor` and the ID, so calls pass only the handler. Inside a worker the handler is registered under the ID, and outside a worker the call only records the definition. Without the plugin, `Ctor` is `None` and `define` logs a warning, and the definition runs on the main thread. On the main thread the handler gets a clone of the request and the caller a clone of the result, so both see the same values as with a worker. A handler failure rejects with a fresh plain `Error` that carries the message.

### defineTask

```fsharp
static member defineTask:
    handle: ('Req -> Task<'Res>) * ?ctor: (unit -> WorkerInstance) -> WorkerDef<'Req, 'Res>
```

Defines a worker whose handler returns a `Task`, so it can be a `task { }` block. The rules, the plugin-supplied `ctor` and ID, the main-thread clone and the result are those of `define`. The definition is started and dispatched like any other, and `Dispatch` returns a promise. Requirements and limits of task handlers are in [Task handlers](/guides/rules#task-handlers).

### start

```fsharp
static member start: def: WorkerDef<'Req, 'Res> -> WorkerClient<'Req, 'Res>
```

Starts the worker of a definition and returns a client. The client runs on the main thread from the start when the definition has no constructor, the page has no `Worker`, `define` or `defineTask` ran more than once on the page for the ID, or the dev server inlined the definition. The last two cases log an error.

After the start, the client falls back to the main thread on the conditions in [Fallback and errors](/guides/fallback-and-errors#fallback). A fallback replays a request as it stands at that time, so leave a request unchanged until its promise settles. An explicit constructor has to return a fresh worker that runs this runtime, or its requests stay pending.

### isWorkerScope

```fsharp
static member isWorkerScope: unit -> bool
```

True inside a dedicated worker, false on the main thread and in other worker kinds. A handler can use it to report where it ran.

### errorMessage

```fsharp
static member errorMessage: error: exn -> string
```

The text of a rejection value: the message of a value that has a string `message` (an `Error` or a `DOMException`, from any realm), a string itself, and `String()` of anything else. It never throws, and returns `<unprintable error>` for a value that cannot be printed.

### isTerminated

```fsharp
static member isTerminated: error: exn -> bool
```

True for the rejection of a request that `Terminate` cancelled. It looks for a brand that the runtime puts on its own error, so any other `AbortError` gives false, for example one thrown by a custom worker's `postMessage` or built by your own code. It accepts any rejection value, including a string or null.

### terminationError

```fsharp
static member terminationError: unit -> exn
```

The rejection that `Terminate` uses, a `DOMException` named `AbortError`. An integration that cancels a request itself rejects its own caller's promise with it, so that `isTerminated` recognizes the cancellation. Throwing it in a handler does not work: the runtime replaces a handler's error with a fresh plain `Error`, so the message survives but `isTerminated` returns false.

### transfer

```fsharp
static member transfer: value: 'T * transferables: obj[] -> 'T
```

Marks a request or a result so that the listed buffers move to the other side instead of being copied, which leaves the sender's buffers empty. Call it on the request you pass to `Dispatch` or on the value a handler returns. Only an object can be marked, and marking a primitive throws. Chromium copies the pixels of an `ImageData` even when its buffer is listed, and still empties the sender's buffer, so send the `data` array to move pixels ([image pixels](/recipes/image-pixels)).

Each copy of the runtime reads only its own marks. A value marked through one copy and dispatched through another is copied, which is slower but gives the same answer.

A request whose buffers moved to the worker cannot be cloned again, so a fallback rejects it with a `DataCloneError` and replays the other pending requests normally. Where `structuredClone` is missing, the fallback hands such a request to the handler with its buffers emptied.

### latestOnly

```fsharp
static member latestOnly:
    dispatch: ('Req -> JS.Promise<'Res>) * onSettled: (Result<'Res, exn> -> unit) -> ('Req -> unit)
```

Wraps a dispatch function such as `client.Dispatch` so that one request runs at a time. A request that arrives while another runs waits, replaces one that was already waiting, and starts when the running request settles. Of the requests that arrive during one run, only the latest is therefore sent. When each request finishes before the next arrives, every one is sent.

`onSettled` gets the outcome of a request as `Ok` or `Error`, unless a newer request is waiting, so it never reports an overtaken request. A dispatch function that throws synchronously also gives `Error`. If the running request never settles, the waiting one never starts.

The wrapper does not check for termination. After `Terminate`, a waiting request still starts, the client rejects it, and `onSettled` gets that rejection. Filter it with `isTerminated`.

### warmUp

```fsharp
static member warmUp:
    def: WorkerDef<'Req, 'Res> * req: 'Req * ?timeoutMs: int -> JS.Promise<unit>
```

Starts the worker, sends `req` once and terminates it. Use it in Storybook loaders and vitest-browser setups, where the first worker script waits behind the transform of every story. The promise never rejects: it resolves after the first reply, a script error, a throwing constructor or the timeout (`timeoutMs`, 60 s by default), and at once when the definition has no constructor or the page has no `Worker`. A reply of "noHandler" or "ambiguous" is logged with the worker ID.

`warmUp` skips the duplicate-ID check and the inlined check that `start` runs. It resolves on the first tagged reply from its worker, whatever that reply says, so a resolved `warmUp` does not mean the handler answered.

TypeScript cannot import `warmUp` from the package, because the package's output path contains its version. Re-export it from your own F# module: `let warmUp def req = WebWorker.warmUp (def, req)`.

## WorkerDef

```fsharp
type WorkerDef<'Req, 'Res> =
    { Id: string
      Ctor: (unit -> WorkerInstance) option
      Handle: 'Req -> JS.Promise<'Res> }
```

A worker definition, created by `WebWorker.define`. `Id` is the ID the plugin derives from the call site, and empty when the definition has no plugin-made constructor ([worker IDs](/guides/how-it-works#worker-ids)). `Ctor` creates the worker. `Handle` answers one request, inside the worker or on the main thread after a fallback.

`{ Primes.Worker with Ctor = None }` is a definition that always runs on the main thread.

## WorkerClient

```fsharp
type WorkerClient<'Req, 'Res> =
    { Dispatch: 'Req -> JS.Promise<'Res>
      Terminate: unit -> unit
      InWorker: unit -> bool }
```

The result of `WebWorker.start`.

* `Dispatch req` sends one request and returns a promise of the result. It rejects when the handler throws or rejects and when the request cannot be cloned ([rejections](/guides/fallback-and-errors#rejections)). A result that cannot be cloned rejects with a fresh plain `Error` that carries the message. A fallback by itself rejects nothing: each pending request is rerun on the main thread and settles with that run's outcome.
* `Terminate ()` stops the worker and rejects every request still pending there with the [termination error](#terminationerror). Every later `Dispatch` rejects with it too and runs no handler, also on a main-thread client. A request whose handler already runs on the main thread cannot be cancelled and settles normally. A second call does nothing.
* `InWorker ()` returns true while requests go to a worker, and false after a fallback or `Terminate`. On a client that runs on the main thread from the start it always returns false.

## WorkerInstance

```fsharp
[<AllowNullLiteral>]
type WorkerInstance =
    abstract postMessage: obj * obj[] -> unit
    abstract terminate: unit -> unit
    abstract onmessage: (obj -> unit) with get, set
    abstract onerror: (obj -> unit) with get, set
```

A binding of the browser `Worker` class that declares the members the runtime uses. `postMessage` copies the message with the structured clone algorithm and moves the buffers that its second argument lists (empty when there is nothing to move). `terminate` stops the worker at once, `onmessage` receives the messages the worker posts and `onerror` receives its script errors.

## WorkerResult

```fsharp
[<RequireQualifiedAccess>]
type WorkerResult<'Res> =
    | Loading
    | Reloading of 'Res
    | Loaded of 'Res
    | Failed of string
```

The state of the latest request, as both Ripple map operators and the Feliz result hook return it. The cases need the type name (`WorkerResult.Loading`), so a `RemoteData` type of your own with the same case names, as in Fable.Ripple's async data guide, cannot shadow them.

* `WorkerResult.Loading` means a request is running and no result has loaded since the start or since the last failure.
* `WorkerResult.Reloading` carries the last result that loaded while a newer request runs.
* `WorkerResult.Loaded` carries the result of the latest request, which has finished.
* `WorkerResult.Failed` carries the message of the error, or the text of any other rejection value.

### WorkerResult.reloading

```fsharp
WorkerResult.reloading: WorkerResult<'Res> option -> WorkerResult<'Res>
```

The state to show while a new request runs, which keeps the last loaded value: `Some(WorkerResult.Loaded x)` and `Some(WorkerResult.Reloading x)` give `WorkerResult.Reloading x`, and anything else gives `WorkerResult.Loading`.

## Fable.WebWorker.Internal

The module `Internal` is public for the tests and is not part of the supported API. It may change in any release.
