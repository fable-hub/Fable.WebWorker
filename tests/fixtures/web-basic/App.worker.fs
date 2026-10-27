module AppWorker

open Fable.Core
open Fable.Core.JS
open Fable.WebWorker

type Reply = {
    value: int
    inWorker: bool
    name: string
}

[<Emit("self.name")>]
let selfName () : string = jsNative

/// A negative request makes the handler throw.
let Worker =
    WebWorker.define (fun (x: int) -> promise {
        if x < 0 then
            failwith "negative input"

        return {
            value = x + 1
            inWorker = WebWorker.isWorkerScope ()
            name = selfName ()
        }
    })
