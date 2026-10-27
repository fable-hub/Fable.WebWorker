module Main

open Fable.Core
open Fable.WebWorker
open MyApp

[<Emit("document.getElementById('root').textContent = $0")>]
let show (text: string) : unit = jsNative

let client = WebWorker.start Primes.Worker

promise {
    let! count = client.Dispatch 10000000
    printfn "%d primes" count
}
|> Promise.start

client.Dispatch 1000000
|> Promise.iter (fun count -> show $"InWorker {client.InWorker}, primes below 1000000: {count}")
