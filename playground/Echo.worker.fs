module MyApp.Echo

open Fable.Core
open Fable.WebWorker

// The request is obj so the errors panel can send a value that structured clone rejects.
let Worker =
    WebWorker.define (fun (value: obj) -> promise {
        return {|
            value = value
            inWorker = WebWorker.isWorkerScope ()
        |}
    })
