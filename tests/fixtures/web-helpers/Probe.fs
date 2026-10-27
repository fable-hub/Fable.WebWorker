module Probe

open Fable.Core
open Fable.WebWorker

type Reply = {
    who: string
    value: int
    inWorker: bool
    name: string
}

[<Emit("self.name")>]
let private selfName () : string = jsNative

/// Describes where the calling handler runs. The name is empty on the main thread.
let here (who: string) (value: int) : Reply = {
    who = who
    value = value
    inWorker = WebWorker.isWorkerScope ()
    name = selfName ()
}
