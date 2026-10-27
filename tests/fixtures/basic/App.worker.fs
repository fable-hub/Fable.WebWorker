module AppWorker

open Fable.WebWorker
open Fable.Core.JS

let Worker = WebWorker.define (fun (x: int) -> promise { return x + 1 })
