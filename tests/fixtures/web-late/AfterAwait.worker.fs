module AfterAwaitWorker

open Fable.Core
open Fable.Core.JS
open Fable.WebWorker

/// A top-level await that waits for a timer task. The first request arrives while the worker waits here.
[<Emit("await new Promise(resolve => setTimeout(resolve, 500))")>]
let waitForLaterTask () : unit = jsNative

do waitForLaterTask ()

let Worker =
    WebWorker.define (fun (x: int) -> promise { return Probe.here "await" (x + 30) })
