module MyApp.Toggle

open Fable.Core
open Fable.WebWorker

// Two definitions in one file are two workers. The hook panel switches between them.
let Double =
    WebWorker.define (fun (n: int) -> promise {
        return {|
            value = n * 2
            inWorker = WebWorker.isWorkerScope ()
        |}
    })

let Square =
    WebWorker.define (fun (n: int) -> promise {
        return {|
            value = n * n
            inWorker = WebWorker.isWorkerScope ()
        |}
    })
