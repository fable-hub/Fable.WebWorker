module Progress.Chunk

open Fable.Core
open Fable.WebWorker

let private isPrime (n: int) =
    let mutable divisor = 2
    let mutable prime = n > 1

    while prime && divisor * divisor <= n do
        if n % divisor = 0 then
            prime <- false

        divisor <- divisor + 1

    prime

let private countPrimes (first: int) (until: int) =
    let mutable count = 0

    for n in first .. until - 1 do
        if isPrime n then
            count <- count + 1

    count

// One chunk of the job: the primes in [first, until). A worker answers a request once, at its end.
let Worker =
    WebWorker.define (fun (range: {| first: int; until: int |}) -> promise {
        return {|
            count = countPrimes range.first range.until
            inWorker = WebWorker.isWorkerScope ()
        |}
    })
