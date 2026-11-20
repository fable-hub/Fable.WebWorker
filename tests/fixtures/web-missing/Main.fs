module Main

open Fable.Core
open Fable.Core.JS
open Fable.WebWorker

/// The script does not exist. The string stays out of new URL(...), so Vite does not try to bundle it.
[<Emit("new Worker('/no-such-worker.js', { type: 'module' })")>]
let missingWorker () : WorkerInstance = jsNative

let Missing =
    WebWorker.define (
        (fun (x: int) -> promise {
            return {|
                value = x + 1
                inWorker = WebWorker.isWorkerScope ()
            |}
        }),
        ctor = missingWorker
    )

let client = WebWorker.start Missing

Report.publish (
    promise {
        let! reply = client.Dispatch 41

        return
            box {|
                value = reply.value
                handlerInWorker = reply.inWorker
                clientInWorker = client.InWorker()
            |}
    }
)
