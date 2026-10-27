module Hmr

open Fable.Core.JS
open Fable.WebWorker

let Def =
    WebWorker.define (fun (n: int) -> promise { return Probe.here Shared.greeting n })

let start (def: WorkerDef<'Req, 'Res>) : WorkerClient<'Req, 'Res> = WebWorker.start def
