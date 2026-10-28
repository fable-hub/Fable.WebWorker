module Errors.Handlers

open Fable.Core
open Fable.WebWorker

// Sums 1 to n and rejects a negative n.
let Sum =
    WebWorker.define (fun (n: int) -> promise {
        if n < 0 then
            failwith $"n must not be negative, got {n}"

        return {|
            sum = n * (n + 1) / 2
            inWorker = WebWorker.isWorkerScope ()
        |}
    })

// The request is obj so the page can send a value that structured clone rejects.
let Echo =
    WebWorker.define (fun (_: obj) -> promise {
        return {|
            inWorker = WebWorker.isWorkerScope ()
        |}
    })
