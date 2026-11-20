module Main

open System
open Fable.Core
open Fable.Ripple
open Fable.Ripple.Dom
open Fable.Ripple.WebWorker
open Fable.WebWorker

[<Emit("requestAnimationFrame($0)")>]
let requestFrame (callback: float -> unit) : float = jsNative

[<Emit("cancelAnimationFrame($0)")>]
let cancelFrame (id: float) : unit = jsNative

// ---- Layout helpers ----

let panel (title: string) (explanation: string) (body: DomItem list) =
    Html.section [
        attr.className "panel"
        Html.h2 title
        Html.p explanation
        yield! body
    ]

let button (label: string) (onClick: unit -> unit) =
    Html.button [ on.click (fun _ -> onClick ()); Html.text label ]

let resultArea (text: unit -> string) =
    Html.pre [ attr.className "result"; Html.text text ]

/// The state of a Signal.WebWorker.map signal as one line. The function shows a result.
let describe (showResult: 'Res -> string) (state: WorkerResult<'Res>) =
    match state with
    | WorkerResult.Loading -> "Loading"
    | WorkerResult.Reloading res -> $"Reloading, last result: {showResult res}"
    | WorkerResult.Loaded res -> $"Loaded: {showResult res}"
    | WorkerResult.Failed message -> $"Failed: {message}"

let describePrimes =
    describe (fun (r: {| count: int; inWorker: bool |}) -> $"{r.count} primes, inWorker {r.inWorker}")

let describeDelay =
    describe (fun (r: {| label: string; inWorker: bool |}) -> $"{r.label}, inWorker {r.inWorker}")

/// Appends a line with the time of day to a log.
let addLine (log: Var<string list>) (text: string) =
    let time = DateTime.Now.ToString "HH:mm:ss.fff"
    log.Value <- log.Peek() @ [ $"{time} {text}" ]

/// A button that sets the request of a Delay.Worker signal.
let delayButton (request: Var<{| label: string; ms: int |}>) (label: string) (ms: int) =
    button label (fun () -> request.Value <- {| label = label; ms = ms |})

// ---- A. Reactive count ----

let reactiveCount () =
    let limit = Var.create 3000000
    let state = limit |> Signal.WebWorker.map Primes.Worker
    let requestsSent = Var.create 0
    let resultsShown = Var.create 0

    limit
    |> Signal.subscribe (fun _ -> requestsSent.Value <- requestsSent.Peek() + 1)
    |> ignore

    state
    |> Signal.subscribe (
        function
        | WorkerResult.Loaded _ -> resultsShown.Value <- resultsShown.Peek() + 1
        | _ -> ()
    )
    |> ignore

    let frames = Var.create 0
    let frameId = ref 0.0

    let rec onFrame (_: float) =
        frames.Value <- frames.Peek() + 1
        frameId.Value <- requestFrame onFrame

    frameId.Value <- requestFrame onFrame
    Signal.onCleanup (fun () -> cancelFrame frameId.Value)

    panel
        "A. Reactive count"
        "Drag the slider. The worker counts the primes below the limit while the frame counter keeps running. A request that a newer one overtakes still runs, but the signal drops its result, so results shown grows more slowly than requests sent."
        [
            Html.div [
                attr.className "ticker"
                Html.text (fun () -> $"Animation frames: {frames.Value}")
            ]
            Html.label [
                Html.text (fun () -> $"Limit {limit.Value} ")
                Html.input [
                    attr.type' "range"
                    attr.min 500000
                    attr.max 5000000
                    attr.step 500000
                    attr.value limit.Value
                    on.input (fun (text: string) -> limit.Value <- int text)
                ]
            ]
            resultArea (fun () -> describePrimes state.Value)
            Html.p [
                attr.className "note"
                Html.text (fun () -> $"Requests sent: {requestsSent.Value}, results shown: {resultsShown.Value}")
            ]
        ]

// ---- B. Overtaken requests ----

let overtakenRequests () =
    let request = Var.create {| label = "initial (0 ms)"; ms = 0 |}
    let state = request |> Signal.WebWorker.map Delay.Worker
    let log = Var.create []

    request
    |> Signal.subscribe (fun req -> addLine log $"Request {req.label}")
    |> ignore

    state
    |> Signal.subscribe (fun s -> addLine log $"State {describeDelay s}")
    |> ignore

    panel
        "B. Overtaken requests"
        "Click slow, then fast. The state shows Reloading while a request runs. The fast result arrives after 200 ms and the log shows it. The slow result arrives about 2 s after its click and does not appear."
        [
            Html.div [
                attr.className "buttons"
                delayButton request "slow (2000 ms)" 2000
                delayButton request "fast (200 ms)" 200
            ]
            resultArea (fun () -> describeDelay state.Value)
            resultArea (fun () -> String.concat "\n" log.Value)
        ]

// ---- C. Failure ----

let failure () =
    let request = Var.create {| label = "initial (0 ms)"; ms = 0 |}
    let state = request |> Signal.WebWorker.map Delay.Worker

    panel
        "C. Failure"
        "Click the negative delay. The handler throws and the state shows Failed with the message. Then click the valid delay. The state shows Loading, not Reloading, because a failure keeps no previous result, and Loaded after 1 s."
        [
            Html.div [
                attr.className "buttons"
                delayButton request "negative (-1 ms)" -1
                delayButton request "valid (1000 ms)" 1000
            ]
            resultArea (fun () -> describeDelay state.Value)
        ]

// ---- D. Scope lifetime ----

/// Starts a worker for as long as the scope of the component lives.
let countingWorker () =
    let client = Signal.WebWorker.start Primes.Worker
    let reply = Var.create "No request yet."

    Html.div [
        button
            "Count primes below 1000"
            (fun () ->
                client.Dispatch 1000
                |> Promise.iter (fun r ->
                    reply.Value <-
                        $"{r.count} primes, handler in a worker: {r.inWorker}, client.InWorker(): {client.InWorker()}"
                )
            )
        resultArea (fun () -> reply.Value)
    ]

let scopeLifetime () =
    let mounted = Var.create false

    panel
        "D. Scope lifetime"
        "Mount creates the component, which calls Signal.WebWorker.start. Unmount disposes its scope and terminates the worker. In Chrome, watch the Threads pane of the Sources panel in DevTools: Mount adds a worker, and Unmount removes it."
        [
            Html.div [
                attr.className "buttons"
                Html.button [
                    on.click (fun _ -> mounted.Value <- not mounted.Value)
                    Html.text (fun () -> if mounted.Value then "Unmount" else "Mount")
                ]
            ]
            Html.show (mounted, countingWorker)
        ]

let view () =
    Html.main [
        Html.h1 "Fable.Ripple.WebWorker playground"
        reactiveCount ()
        overtakenRequests ()
        failure ()
        scopeLifetime ()
    ]

Html.mount "root" view |> ignore
