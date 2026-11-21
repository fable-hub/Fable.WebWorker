---
title: Fallback and errors
sidebar_position: 2
slug: fallback-and-errors
description: The message protocol, when the client runs a request on the main thread, when Dispatch rejects, and what handlers may assume.
---

## Protocol

A request is `{ fableWebWorker: 1, id, target, req }`, where `target` is the definition's ID. A reply has a `kind` of "ok", "error", "noHandler" or "ambiguous" (two handlers for one ID). Both sides ignore messages without the `fableWebWorker` key, so a worker can run its own protocol next to the runtime.

## Fallback

The client runs requests on the main thread when:

* the definition has no constructor, or the page has no `Worker` global,
* `define` ran twice on the page for one ID (a hot-reload rerun of the same module does not count),
* the dev server inlined `define` into another module (checked only when `import.meta.env.DEV` is true),
* the constructor throws,
* the worker reports a script error, answers "noHandler" or "ambiguous", or replies with another protocol version,
* a reply cannot be deserialized (`onmessageerror`).

`start` decides the first four. A later fallback terminates the worker, reruns every pending request on the main thread and sends every later request there too. Each case logs a [message](/guides/troubleshooting), except a missing `Worker` and a `Ctor` set to `None` by hand.

## Rejections

`Dispatch` rejects when the handler throws or rejects, and when the request cannot be cloned (`DataCloneError`). A result that cannot be cloned rejects with a fresh plain `Error` that carries the message. After `Terminate`, every request still pending at the worker and every later one rejects with an `AbortError` that `WebWorker.isTerminated` recognizes. A request whose handler already runs on the main thread settles normally. A fallback by itself rejects nothing: each pending request is rerun on the main thread and settles with that run's outcome. The exception is a request whose buffers were transferred to the worker: it cannot be cloned again, so where `structuredClone` exists it rejects with a `DataCloneError`, and the other pending requests replay normally.

## Handler assumptions

* Execution is at least once: a request that was running in the worker during a fallback runs again on the main thread, and the page ignores the worker's late result.
* Fable lists, maps, sets and class instances lose their prototype in the worker. The main-thread path clones the request and the result the same way, so both modes see the same values and a handler cannot change the caller's object. It also detaches the same buffers that a worker would, so code that reuses a transferred buffer behaves the same in both modes.
* In both modes a request that cannot be cloned rejects with the original `DataCloneError`, and a handler failure or a result that cannot be cloned rejects with a fresh plain `Error` that carries the message, so a custom error type and its extra fields do not reach the caller.
* A fallback reruns the handler with a clone of the request as it stands at that time, so leave the request unchanged until its promise settles.
* Where the global `structuredClone` is missing, the main-thread path does not clone, and the handler gets the caller's object.
* There is no timeout, because the first worker script can take seconds behind a dev server. A worker the browser kills without an event is not detected.
