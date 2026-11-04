module AppWorker

open Fable.Core
open System.Threading.Tasks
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

/// A Task handler. A negative request makes it throw after the delay.
let TaskWorker =
    WebWorker.defineTask (fun (x: int) -> task {
        do! Task.Delay 10

        if x < 0 then
            failwith "negative task input"

        return {
            value = x * 2
            inWorker = WebWorker.isWorkerScope ()
            name = selfName ()
        }
    })
