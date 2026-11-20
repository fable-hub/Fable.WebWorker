## Unreleased

* Initial project
* Add `React.useWebWorker`, which starts the worker of a definition in an effect and terminates it when the component unmounts.
* The dispatch function that `React.useWebWorker` returns keeps its identity while the definition stays the same.
* A request that arrives before the effect has run, or after a fallback, runs on the main thread.
* Swallow the rejection that `Terminate` gives to a pending request on unmount, so its promise never settles.
