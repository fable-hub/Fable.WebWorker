## Unreleased

* Initial project
* Add `WorkerInstance`, a binding of the browser Worker class. Its `postMessage` takes the message and a transfer list.
* Add `WorkerDef<'Req, 'Res>` with the fields `Id`, `Ctor` and `Handle`.
* Add `WorkerClient<'Req, 'Res>` with `Dispatch`, `Terminate` and `InWorker`, a function that returns whether requests go to a worker.
* Add `WebWorker.define`, which defines a worker and registers its handler inside a worker.
* Add `WebWorker.defineTask`, which takes a handler that returns a Task.
* Add `WebWorker.start`, which starts the worker and falls back to the main thread when the worker cannot answer.
* Add `WebWorker.isWorkerScope`, which is true inside a dedicated worker.
* Add `WebWorker.warmUp`, which starts a worker once to load its script early.
* Add `WebWorker.latestOnly`, which wraps a dispatch function so that one request runs at a time and a newer waiting request replaces an older one.
* Clone the request and the result on the main-thread path as a worker does, and reject a handler failure with a fresh plain `Error` that carries the message.
* Add `WebWorker.errorMessage`, which returns the message of a rejection value and never throws.
* `Terminate` rejects every pending request and every later `Dispatch` with an `AbortError`, for a client with a worker and for one on the main thread. Add `WebWorker.isTerminated`, which recognizes that rejection, and `WebWorker.terminationError`, which creates it.
* Add `WorkerResult<'Res>` with the cases `Loading`, `Reloading`, `Loaded` and `Failed`. It is the state of the latest request, shared by the Ripple and Feliz packages.
* Add `WorkerResult.reloading`, which returns the state to show while a new request runs and keeps the last loaded value.
* Add `WebWorker.transfer`, which marks a request or a result so that the listed buffers move to the other side instead of being copied.
