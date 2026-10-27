module B.Worker

open Fable.WebWorker
open Fable.Core.JS

let Def = WebWorker.define (fun (x: int) -> promise { return x + 1 })
