module AppWorker

open Fable.Core.JS
open Fable.WebWorker

type Reply = { value: int; inWorker: bool }

let Worker =
    WebWorker.define (fun (x: int) -> promise {
        return {
            value = x + 1
            inWorker = WebWorker.isWorkerScope ()
        }
    })
