## Unreleased

## 0.0.1 - 2026-12-08

* Initial project
* Add `WorkerInstance`, a binding of the browser Worker class with `postMessage`, `terminate`, `onmessage` and `onerror`. Its `postMessage` takes the message and a transfer list.
* Add `WorkerDef<'Req, 'Res>` with the fields `Id`, `Ctor` and `Handle`.
* Add `WorkerClient<'Req, 'Res>` with `Dispatch`, `Terminate` and `InWorker`, a function that returns whether requests go to a worker.
* `WorkerClient.Dispatch` clones the request and the result by structured clone in a worker and on the main thread, and rejects a handler failure with a fresh plain `Error` that carries the message.
* `WorkerClient.Terminate` stops the worker and rejects every request still pending there and every later `Dispatch` with an `AbortError`, also for a client that runs on the main thread. A request whose handler already runs on the main thread settles normally. A second call does nothing.
* Add `WebWorker.define`, which defines a worker and registers its handler inside a worker.
* Add `WebWorker.defineTask`, which takes a handler that returns a Task.
* Add `WebWorker.start`, which starts the worker and falls back to the main thread when the worker cannot answer.
* Add `WebWorker.isWorkerScope`, which is true inside a dedicated worker.
* Add `WebWorker.warmUp`, which starts a worker once to load its script early.
* Add `WebWorker.latestOnly`, which wraps a dispatch function so that one request runs at a time and a newer waiting request replaces an older one.
* Add `WebWorker.errorMessage`, which returns the message of a rejection value and never throws.
* Add `WebWorker.terminationError`, which creates the rejection that `Terminate` uses.
* Add `WebWorker.isTerminated`, which is true for the rejection of a request that `Terminate` cancelled.
* Add `WebWorker.transfer`, which marks a request or a result so that the listed buffers move to the other side instead of being copied.
* Add `WorkerResult<'Res>` with the cases `Loading`, `Reloading`, `Loaded` and `Failed`. It is the state of the latest request, shared by the Ripple and Feliz packages. The cases need the type name (`WorkerResult.Loading`), so they do not clash with the cases of a `RemoteData` type of your own.
* Add `WorkerResult.reloading`, which returns the state to show while a new request runs and keeps the last loaded value.
