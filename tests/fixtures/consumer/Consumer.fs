module Consumer

open Fable.Core
open Fable.WebWorker

let client =
    WebWorker.start (WebWorker.define (fun (x: int) -> promise { return x + 1 }))
