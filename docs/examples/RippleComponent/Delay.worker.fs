module RippleComponent.Delay

open Fable.Core
open Fable.WebWorker

[<Emit("new Promise(resolve => setTimeout(resolve, $0))")>]
let private sleep (ms: int) : JS.Promise<unit> = jsNative

// Waits for the requested time and replies with the label of the request. A negative delay is an error.
let Worker =
    WebWorker.define (fun (req: {| label: string; ms: int |}) -> promise {
        if req.ms < 0 then
            failwith $"The delay must not be negative, got {req.ms} ms"

        do! sleep req.ms

        return {|
            label = req.label
            inWorker = WebWorker.isWorkerScope ()
        |}
    })
