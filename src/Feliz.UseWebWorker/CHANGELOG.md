## Unreleased

* Initial project
* Add `React.useWebWorker`, which starts the worker of a definition in an effect and terminates it when the component unmounts. It returns the function that sends one request.
* The dispatch function that `React.useWebWorker` returns keeps its identity while the definition stays the same.
* Queue a request that arrives before the effect has started the worker of the current definition, and post it once the effect runs. A request queued for a definition that was replaced before its effect ran never settles.
* Swallow the rejection that `Terminate` gives to a pending request on unmount, so its promise never settles.
