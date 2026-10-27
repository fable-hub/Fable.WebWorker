module LibWorker

open Fable.Core
open Fable.WebWorker

let def = WebWorker.define (fun (x: int) -> promise { return x + 1 })
