module Own

open Fable.Core
open Fable.WebWorker

/// The worker's own protocol: every message it receives comes back wrapped in { own: true }.
[<Emit("self.addEventListener('message', event => self.postMessage({ own: true, echo: event.data }))")>]
let answerOwnMessages () : unit = jsNative

// The runtime is imported for isWorkerScope only. Importing it installs the runtime's listener too.
do
    if WebWorker.isWorkerScope () then
        answerOwnMessages ()
