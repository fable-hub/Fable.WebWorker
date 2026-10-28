module MyApp.Primes

open Fable.Core
open Fable.WebWorker

let private countPrimesBelow (limit: int) =
    let composite = Array.zeroCreate<bool>(max limit 2)
    let mutable count = 0

    for n in 2 .. limit - 1 do
        if not composite.[n] then
            count <- count + 1

            if n <= limit / n then
                for m in n * n .. n .. limit - 1 do
                    composite.[m] <- true

    count

// The reply also holds the scope the handler ran in, so the page can show where the handler ran.
let Worker =
    WebWorker.define (fun (limit: int) -> promise {
        return {|
            count = countPrimesBelow limit
            inWorker = WebWorker.isWorkerScope ()
        |}
    })
