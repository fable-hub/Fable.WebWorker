## Unreleased

## 0.0.1 - 2026-12-08

* Initial project
* Add `React.useWebWorker`, which starts the worker of a definition in an effect and terminates it when the component unmounts or the definition changes. It returns the function that sends one request.
* The dispatch function that `React.useWebWorker` returns keeps its identity while the definition stays the same.
* The dispatch function of `React.useWebWorker` queues a request that arrives before the effect has started the worker of the current definition, and posts it once the effect runs. A request queued for a definition that was replaced before its effect ran never settles. A dispatch function kept from an earlier render sends to the worker of its own definition while that worker runs. When the component uses another definition and that worker is gone, its request is never queued and never settles.
* `React.useWebWorker` swallows the rejection that `Terminate` gives to a pending request on unmount or when the definition changes, so its promise never settles.
* Add `React.useWebWorkerResult`, which returns the state of the latest request as a `WorkerResult<'Res> option` and a `run` function that takes a request and returns unit. The state is `None` until the first `run`.
* `React.useWebWorkerResult` runs one request at a time. A request that arrives meanwhile waits and is replaced by a newer one, and the outcome of an overtaken request is never reported.
* A changed definition keeps the last result of `React.useWebWorkerResult`. A request still running at that moment is abandoned, and the state returns to what it was before that request. `run` keeps its identity while the definition stays the same.
