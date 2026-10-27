module Inline

open Fable.Core.JS
open Fable.WebWorker

let inline mk (handle: int -> Promise<Probe.Reply>) = WebWorker.define handle

let inline mkK (k: int) =
    WebWorker.define (fun (x: int) -> promise { return Probe.here $"inlineK{k}" (x + k) })

let A = mkK 1

let AMk = mk (fun (x: int) -> promise { return Probe.here "inlineMkA" (x + 100) })
