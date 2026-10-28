module Responsive.Primes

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

let private countPrimesBelow (limit: int) =
    let mutable count = 0

    for n in 2 .. limit - 1 do
        if isPrime n then
            count <- count + 1

    count

// The reply says where the handler ran, so the page can show it.
let Worker =
    WebWorker.define (fun (limit: int) -> promise {
        return {|
            count = countPrimesBelow limit
            inWorker = WebWorker.isWorkerScope ()
        |}
    })
