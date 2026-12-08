## Unreleased

## 0.0.1 - 2026-12-08

* Initial project
* Add `Signal.WebWorker.start`, which starts the worker of a definition and terminates it when the current scope is disposed.
* Add `Signal.WebWorker.map`, which sends the current value of a request signal, and the new value after each change, to the worker and returns a signal with the latest result as a `WorkerResult`. The result of a request that a newer one overtook is dropped.
* Add `Signal.WebWorker.mapLatest`, which works like `map` but keeps one request at the worker and lets a newer input replace a waiting one.
* Disposing the scope while a request is pending at the worker leaves the signal of `Signal.WebWorker.map` or `Signal.WebWorker.mapLatest` as it was.
