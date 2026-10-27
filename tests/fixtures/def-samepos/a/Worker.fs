module A.Worker

open Fable.Core.JS
open Fable.WebWorker

let Def =
    WebWorker.define (fun (n: int) -> promise { return Probe.here "a handler of A" n })
