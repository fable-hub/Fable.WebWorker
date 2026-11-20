## Unreleased

* Initial project
* Add `React.useWebWorker`, which starts the worker of a definition in an effect and terminates it when the component unmounts. It returns the function that sends one request.
* The dispatch function that `React.useWebWorker` returns keeps its identity while the definition stays the same.
* Queue a request that arrives before the effect has started the worker of the current definition, and post it once the effect runs. A request queued for a definition that was replaced before its effect ran never settles. A dispatch function kept from an earlier render sends to the worker of its own definition while that worker runs. When the component uses another definition and that worker is gone, its request is never queued and never settles.
* Swallow the rejection that `Terminate` gives to a pending request on unmount, so its promise never settles.
* Add `React.useWebWorkerResult`, which returns the state of the latest request as a `WorkerResult<'Res> option` and a `run` function that takes a request and returns unit. The state is `None` until the first `run`.
* `React.useWebWorkerResult` runs one request at a time. A request that arrives meanwhile waits and is replaced by a newer one, and the outcome of an overtaken request is never reported.
