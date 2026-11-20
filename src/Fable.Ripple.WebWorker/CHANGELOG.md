## Unreleased

* Initial project
* Add `Signal.WebWorker.start`, which starts the worker of a definition and terminates it when the current scope is disposed.
* Add `Signal.WebWorker.map`, which sends the current value of a request signal, and the new value after each change, to the worker and returns a signal with the latest result as a `WorkerResult`. Its cases (`WorkerResult.Loading`, `Reloading`, `Loaded` and `Failed`) need the type name, so they do not clash with the cases of a `RemoteData` type of your own. The result of a request that a newer one overtook is dropped.
* Add `Signal.WebWorker.mapLatest`, which works like `map` but keeps one request at the worker and lets a newer input replace a waiting one.
* Format a rejection in `Signal.WebWorker.map` with `WebWorker.errorMessage`, so a value that cannot be printed gives `Failed` instead of leaving the state unchanged.
* Ignore the rejection that `Terminate` gives in `Signal.WebWorker.map`, so disposing the scope leaves the state as it was instead of writing `Failed`.
* `WorkerResult` is in the Fable.WebWorker package, so a file that uses its cases needs `open Fable.WebWorker`.
