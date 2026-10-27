module Dup

open Fable.Core.JS
open Fable.WebWorker

let Def = WebWorker.define (fun (n: int) -> promise { return Probe.here "dup" n })

// A second registration under the same ID, made outside the one call site the page can count.
do
    if WebWorker.isWorkerScope () then
        Internal.registerHandler Def.Id (fun _ -> promise { return box (Probe.here "second" 0) })
