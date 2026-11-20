module RippleComponent.View

open Fable.Core
open Fable.Ripple
open Fable.Ripple.Dom
open Fable.Ripple.WebWorker
open Fable.WebWorker

type Reply = {| label: string; inWorker: bool |}

let private describe (state: WorkerResult<Reply>) =
    match state with
    | WorkerResult.Loading -> "Loading"
    | WorkerResult.Reloading last -> $"Reloading, last result: {last.label}"
    | WorkerResult.Loaded reply -> $"Loaded: {reply.label}, handler in a worker: {reply.inWorker}"
    | WorkerResult.Failed message -> $"Failed: {message}"

let private button (label: string) (onClick: unit -> unit) =
    Html.button [ on.click (fun _ -> onClick ()); Html.text label ]

/// Signal.WebWorker.map: every change of the Var is a request, and the signal holds the state of the latest one.
let private mapped () =
    let request = Var.create {| label = "initial"; ms = 0 |}
    let state = request |> Signal.WebWorker.map Delay.Worker

    let send label ms =
        request.Value <- {| label = label; ms = ms |}

    Html.div [
        Html.div [
            attr.style "display: flex; flex-wrap: wrap; gap: 12px"
            button "Slow (2000 ms)" (fun () -> send "slow" 2000)
            button "Fast (200 ms)" (fun () -> send "fast" 200)
            button "Negative (-1 ms)" (fun () -> send "negative" -1)
        ]
        Html.p [ Html.text (fun () -> describe state.Value) ]
    ]

/// Signal.WebWorker.start: the worker lives as long as the scope that called it.
let private started () =
    let client = Signal.WebWorker.start Delay.Worker
    let reply = Var.create "No request yet."

    Html.div [
        button
            "Send a request"
            (fun () ->
                client.Dispatch {| label = "ping"; ms = 0 |}
                |> Promise.iter (fun r ->
                    reply.Value <- $"{r.label}: handler in a worker: {r.inWorker}, InWorker: {client.InWorker()}"
                )
            )
        Html.p [ Html.text (fun () -> reply.Value) ]
    ]

let view () =
    let mounted = Var.create true

    Html.div [
        Html.h4 "Signal.WebWorker.map"
        mapped ()
        Html.h4 "Signal.WebWorker.start"
        button "Mount or unmount" (fun () -> mounted.Value <- not mounted.Value)
        Html.show (mounted, started, (fun () -> Html.p "Unmounted. Its scope was disposed and the worker has stopped."))
    ]
