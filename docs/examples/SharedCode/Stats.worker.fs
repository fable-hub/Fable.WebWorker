module SharedCode.Stats

open Fable.Core
open Fable.WebWorker
open SharedCode

// Draws Samples numbers from a small linear congruential generator and summarizes them.
let private summarize (req: Shared.Request) : Shared.Summary =
    let modulus = 4294967296.0
    let mutable state = float req.Seed
    let mutable sum = 0.0
    let mutable biggest = 0.0

    for _ in 1 .. req.Samples do
        state <- (state * 1664525.0 + 1013904223.0) % modulus
        let value = state / modulus
        sum <- sum + value
        biggest <- max biggest value

    {
        Count = req.Samples
        Mean = sum / float req.Samples
        Max = biggest
    }

let Worker =
    WebWorker.define (fun (req: Shared.Request) -> promise {
        match Shared.check req with
        | Some problem -> failwith problem
        | None -> ()

        return summarize req
    })
