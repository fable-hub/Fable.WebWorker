module Responsive.Demo

open Fable.Core
open Feliz
open Fable.WebWorker
open Responsive

[<Emit("performance.now()")>]
let private now () : float = jsNative

[<Emit("requestAnimationFrame($0)")>]
let private requestFrame (callback: float -> unit) : unit = jsNative

// Resolves after the browser has painted, so a status text shows before the main thread blocks.
[<Emit("new Promise(resolve => requestAnimationFrame(() => setTimeout(resolve)))")>]
let private afterPaint () : JS.Promise<unit> = jsNative

type private Run = {
    Where: string
    Limit: int
    Count: int
    InWorker: bool
    Ms: int
}

// The same handler as Primes.Worker, called on the main thread.
let private mainThreadPrimes = { Primes.Worker with Ctor = None }

/// Counts animation frames. The number stops while the main thread is blocked.
[<ReactComponent>]
let FrameCounter () =
    let frames, setFrames = React.useStateWithUpdater 0

    React.useEffect (
        (fun () ->
            let alive = ref true

            let rec tick (_: float) =
                if alive.Value then
                    setFrames (fun n -> n + 1)
                    requestFrame tick

            requestFrame tick
            fun () -> alive.Value <- false
        ),
        [||]
    )

    Html.p [ prop.text $"Frames drawn: {frames}" ]

[<ReactComponent>]
let PrimesDemo () =
    let _, dispatchWorker = React.useWebWorker Primes.Worker
    let _, dispatchMainThread = React.useWebWorker mainThreadPrimes
    let limit, setLimit = React.useState 5000000
    let busy, setBusy = React.useState false
    let run, setRun = React.useState (None: Run option)

    let count (where: string) (dispatch: int -> JS.Promise<{| count: int; inWorker: bool |}>) =
        promise {
            let runLimit = limit
            setBusy true
            setRun None
            do! afterPaint ()
            let started = now ()
            let! reply = dispatch runLimit

            setRun (
                Some {
                    Where = where
                    Limit = runLimit
                    Count = reply.count
                    InWorker = reply.inWorker
                    Ms = int (now () - started)
                }
            )

            setBusy false
        }
        |> Promise.start

    Html.div [
        FrameCounter()
        Html.div [
            prop.style [
                style.display.flex
                style.flexWrap.wrap
                style.alignItems.center
                style.gap 12
            ]
            prop.children [
                Html.select [
                    prop.value limit
                    prop.disabled busy
                    prop.onChange (fun (v: string) -> setLimit (int v))
                    prop.children [
                        Html.option [ prop.value 500000; prop.text "below 500,000" ]
                        Html.option [ prop.value 2000000; prop.text "below 2,000,000" ]
                        Html.option [ prop.value 5000000; prop.text "below 5,000,000" ]
                    ]
                ]
                Html.button [
                    prop.text "Count in the worker"
                    prop.disabled busy
                    prop.onClick (fun _ -> count "Worker" dispatchWorker)
                ]
                Html.button [
                    prop.text "Count on the main thread"
                    prop.disabled busy
                    prop.onClick (fun _ -> count "Main thread" dispatchMainThread)
                ]
            ]
        ]
        Html.p [
            prop.text (
                match run with
                | Some r ->
                    $"{r.Where}: {r.Count} primes below {r.Limit} in {r.Ms} ms. The handler ran in a worker: {r.InWorker}."
                | None when busy -> "Counting..."
                | None -> "Press a button."
            )
        ]
    ]
