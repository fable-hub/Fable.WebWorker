module Errors.Broken

open Fable.Core
open Fable.WebWorker

// A JavaScript Error shows its message in the script error. An F# exception shows as [object Object].
[<Emit("(() => { throw new Error($0) })()")>]
let private throwError (message: string) : unit = jsNative

let Worker =
    WebWorker.define (fun (n: int) -> promise {
        return {|
            value = n + 1
            inWorker = WebWorker.isWorkerScope ()
        |}
    })

// The page imports this module too, so only the copy in the worker throws.
if WebWorker.isWorkerScope () then
    throwError "Broken.worker.fs always fails while it loads in the worker"
