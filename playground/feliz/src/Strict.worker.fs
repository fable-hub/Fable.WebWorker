module MyApp.Strict

open Fable.Core
open Fable.WebWorker

// Sums 1 to n and rejects a negative n.
let Worker =
    WebWorker.define (fun (n: int) -> promise {
        if n < 0 then
            failwith $"n must not be negative, got {n}"

        return n * (n + 1) / 2
    })
