module Stale

open Fable.Core.JS
open Fable.WebWorker

let A = WebWorker.define (fun (n: int) -> promise { return Probe.here "A" n })

let B = WebWorker.define (fun (n: int) -> promise { return Probe.here "B" n })

let start (def: WorkerDef<'Req, 'Res>) : WorkerClient<'Req, 'Res> = WebWorker.start def
