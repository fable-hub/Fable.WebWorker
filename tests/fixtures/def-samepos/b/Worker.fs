module B.Worker

open Fable.Core.JS
open Fable.WebWorker

let Def =
    WebWorker.define (fun (n: int) -> promise { return Probe.here A.Worker.Def.Id n })

// The label is the ID of A. The reference puts the module of A into the worker graph of B.
// Both definitions sit at line 7, column 4.
