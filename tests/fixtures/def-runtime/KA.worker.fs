module KA

open Fable.Core.JS
open Fable.WebWorker

let Def = WebWorker.define (fun (n: int) -> promise { return Probe.here "A" n })
