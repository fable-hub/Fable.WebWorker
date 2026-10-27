module ExplicitWorker

open Fable.WebWorker
open Fable.Core.JS

let myCtor () : WorkerInstance = null

let Worker =
    WebWorker.define ((fun (x: int) -> promise { return x + 1 }), ctor = myCtor)
