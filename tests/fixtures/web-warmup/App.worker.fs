module AppWorker

open Fable.Core
open Fable.Core.JS
open Fable.WebWorker

/// Tells the page that the handler ran. A worker has no other way to leave a trace that survives its termination.
[<Emit("(() => { const c = new BroadcastChannel('fable-webworker-warmup'); c.postMessage('ran'); c.close() })()")>]
let announce () : unit = jsNative

let Worker =
    WebWorker.define (fun (x: int) -> promise {
        announce ()
        return x + 1
    })
