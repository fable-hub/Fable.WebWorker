module Late

open Fable.Core.JS
open Fable.Core.JsInterop
open Fable.WebWorker

let mutable private ownId = ""

let private sleep (ms: int) : Promise<unit> =
    emitJsExpr ms "new Promise((resolve) => setTimeout(resolve, $0))"

// The handler waits for 200 ms. A timer started inside it registers a second handler under the same ID
// while the request is still running.
let Def =
    WebWorker.define (fun (n: int) -> promise {
        if WebWorker.isWorkerScope () then
            setTimeout
                (fun () -> Internal.registerHandler ownId (fun _ -> promise { return box (Probe.here "second" 0) }))
                50
            |> ignore

        do! sleep 200
        return Probe.here "late" n
    })

do ownId <- Def.Id
