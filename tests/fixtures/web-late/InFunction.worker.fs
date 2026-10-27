module InFunctionWorker

open Fable.Core.JS
open Fable.WebWorker

/// The worker never calls this function, so it registers no handler.
let create () =
    WebWorker.define (fun (x: int) -> promise { return Probe.here "function" (x + 10) })
