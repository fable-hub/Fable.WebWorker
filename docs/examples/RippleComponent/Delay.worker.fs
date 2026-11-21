module RippleComponent.Delay

open Fable.Core
open Fable.WebWorker

// Waits for the requested time and replies with the label of the request. A negative delay is an error.
let Worker =
    WebWorker.define (fun (req: {| label: string; ms: int |}) -> promise {
        if req.ms < 0 then
            failwith $"The delay must not be negative, got {req.ms} ms"

        do! Promise.sleep req.ms

        return {|
            label = req.label
            inWorker = WebWorker.isWorkerScope ()
        |}
    })
