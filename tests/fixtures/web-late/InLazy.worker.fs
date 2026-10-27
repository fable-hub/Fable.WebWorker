module InLazyWorker

open Fable.Core.JS
open Fable.WebWorker

/// The worker never forces this value, so it registers no handler.
let Deferred =
    lazy (WebWorker.define (fun (x: int) -> promise { return Probe.here "lazy" (x + 20) }))
