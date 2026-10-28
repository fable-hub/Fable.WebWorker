module SeveralWorkers.Demo

open Fable.Core
open Fable.WebWorker
open Feliz
open SeveralWorkers

let private limit = 4000000
let private chunkCount = 40

[<Emit("performance.now()")>]
let private now () : float = jsNative

[<Emit("navigator.hardwareConcurrency || 1")>]
let private hardwareConcurrency () : int = jsNative

// The whole range, cut into equal parts.
let private chunks =
    let size = limit / chunkCount

    Array.init
        chunkCount
        (fun i -> {|
            first = i * size
            until = (i + 1) * size
        |})

/// Counts the primes below the limit with k clients. Every start is a separate worker.
let private countWith (k: int) = promise {
    let clients = Array.init k (fun _ -> WebWorker.start PrimeChunks.Worker)

    try
        // A tiny request per client, so the timing starts after every worker script has loaded.
        let! _ =
            clients
            |> Array.map (fun c -> c.Dispatch {| first = 0; until = 2 |})
            |> Promise.all

        let started = now ()

        // Chunk i goes to client i % k. Each client answers its chunks one after another.
        let! replies =
            chunks
            |> Array.mapi (fun i range -> clients.[i % k].Dispatch range)
            |> Promise.all

        return {|
            workers = k
            ms = int (now () - started)
            count = replies |> Array.sumBy (fun r -> r.count)
            inWorkers = replies |> Array.forall (fun r -> r.inWorker)
        |}
    finally
        for c in clients do
            c.Terminate()
}

[<ReactComponent>]
let WorkersDemo () =
    let cores, setCores = React.useState 0
    let busy, setBusy = React.useState false
    let runs, setRuns = React.useState [||]

    React.useEffect ((fun () -> setCores (hardwareConcurrency ())), [||])

    let compare () =
        promise {
            setBusy true
            setRuns [||]
            let mutable finished = [||]

            for k in List.distinct [ 1; 2; 4; cores ] |> List.sort do
                let! run = countWith k
                finished <- Array.append finished [| run |]
                setRuns finished

            setBusy false
        }
        |> Promise.start

    Html.div [
        Html.p [
            prop.text $"navigator.hardwareConcurrency on this device: {cores}."
        ]
        Html.button [
            prop.text "Count primes below 4,000,000 with 1, 2, 4 and all cores"
            prop.disabled (busy || cores = 0)
            prop.onClick (fun _ -> compare ())
        ]
        Html.table [
            Html.thead [
                Html.tr [
                    Html.th [ prop.text "Workers" ]
                    Html.th [ prop.text "Elapsed" ]
                    Html.th [ prop.text "Speedup" ]
                    Html.th [ prop.text "Primes" ]
                    Html.th [ prop.text "In workers" ]
                ]
            ]
            Html.tbody [
                for run in runs do
                    Html.tr [
                        prop.key run.workers
                        prop.children [
                            Html.td [ prop.text run.workers ]
                            Html.td [ prop.text $"{run.ms} ms" ]
                            Html.td [
                                prop.text $"{System.Math.Round(float runs.[0].ms / float run.ms, 2)}x"
                            ]
                            Html.td [ prop.text run.count ]
                            Html.td [ prop.text (string run.inWorkers) ]
                        ]
                    ]
            ]
        ]
    ]
