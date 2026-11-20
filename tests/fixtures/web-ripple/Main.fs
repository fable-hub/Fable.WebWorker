module Main

open Fable.Ripple
open Fable.Ripple.Dom
open Fable.Ripple.WebWorker
open Fable.WebWorker

let describe (state: WorkerResult<AppWorker.Reply>) =
    match state with
    | WorkerResult.Loading -> "loading"
    | WorkerResult.Reloading reply -> $"reloading {reply.value}"
    | WorkerResult.Loaded reply -> $"loaded {reply.value}"
    | WorkerResult.Failed message -> $"failed {message}"

let view () =
    let request = Var.create 41
    let reply = request |> Signal.WebWorker.map AppWorker.Worker
    // Fable.Ripple's own Signal.map, next to the one of Fable.Ripple.WebWorker.
    let doubled = request |> Signal.map (fun x -> x * 2)

    // The first request is 41 and the second is 81, so the results are 42 and 82.
    reply
    |> Signal.subscribe (
        function
        | WorkerResult.Loaded r -> Report.record (string r.value) {| handlerInWorker = r.inWorker |}
        | _ -> ()
    )
    |> ignore

    Html.div [
        Html.button [
            attr.id "next"
            on.click (fun _ -> request.Value <- 81)
            Html.text "Next request"
        ]
        Html.output [
            attr.id "state"
            Html.text (fun () -> describe reply.Value)
        ]
        Html.output [ attr.id "doubled"; Html.text doubled ]
    ]

Html.mount "root" view |> ignore
