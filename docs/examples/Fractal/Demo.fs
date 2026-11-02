module Fractal.Demo

open Fable.Core
open Fable.WebWorker
open Feliz
open Browser.Types
open Fractal

let private width = 960
let private height = 640
let private tileCount = 16
let private tileHeight = height / tileCount
let private scale = 3.0 / float width
let private maxIter = 2000

[<Emit("performance.now()")>]
let private now () : float = jsNative

[<Emit("requestAnimationFrame($0)")>]
let private requestFrame (callback: float -> unit) : unit = jsNative

// Resolves after the browser has painted, so a status text shows before the main thread blocks.
[<Emit("new Promise(resolve => requestAnimationFrame(() => setTimeout(resolve)))")>]
let private afterPaint () : JS.Promise<unit> = jsNative

[<Emit("new ImageData(Uint8ClampedArray.from($0), $1, $2)")>]
let private toImage (pixels: byte[]) (width: int) (height: int) : ImageData = jsNative

// The same handler as Mandelbrot.Worker, called on the main thread.
let private mainThread = { Mandelbrot.Worker with Ctor = None }

let private tile (index: int) : Mandelbrot.Tile = {|
    x0 = -2.1
    y0 = -1.0 + float (index * tileHeight) * scale
    scale = scale
    width = width
    height = tileHeight
    maxIter = maxIter
|}

// One pixel with one iteration: starts a worker and waits until its script has loaded.
let private probe: Mandelbrot.Tile = {|
    x0 = 0.0
    y0 = 0.0
    scale = 1.0
    width = 1
    height = 1
    maxIter = 1
|}

type private Run = {
    Mode: string
    Ms: int
    InWorker: bool
}

/// A dot and a frame counter driven by requestAnimationFrame. Both stop while the main thread is blocked.
[<ReactComponent>]
let private Animation () =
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

    // The dot bounces between the two ends of the track, 2% of the track per frame.
    let position = abs (frames * 2 % 200 - 100)

    Html.div [
        prop.style [
            style.display.flex
            style.alignItems.center
            style.gap 12
        ]
        prop.children [
            Html.div [
                prop.style [
                    style.position.relative
                    style.flexGrow 1
                    style.height 12
                    style.borderRadius 6
                    style.backgroundColor "var(--ifm-color-emphasis-200)"
                ]
                prop.children [
                    Html.div [
                        prop.style [
                            style.position.absolute
                            style.top 0
                            style.left (length.percent position)
                            style.width 12
                            style.height 12
                            style.marginLeft -6
                            style.borderRadius 6
                            style.backgroundColor "var(--ifm-color-primary)"
                        ]
                    ]
                ]
            ]
            Html.span [ prop.text $"{frames} frames" ]
        ]
    ]

[<ReactComponent>]
let FractalDemo () =
    let canvas = React.useElementRef ()
    let busy, setBusy = React.useState ""
    let run, setRun = React.useState (None: Run option)

    // Renders with k workers, or on the main thread when k is 0. Each client takes the next tile when it is free.
    let renderWith (k: int) =
        promise {
            let mode =
                if k = 0 then "Main thread"
                elif k = 1 then "1 worker"
                else $"{k} workers"

            let context = (canvas.current.Value :?> HTMLCanvasElement).getContext_2d()

            let clients =
                Array.init (max k 1) (fun _ -> WebWorker.start (if k = 0 then mainThread else Mandelbrot.Worker))

            setBusy mode
            context.clearRect (0., 0., float width, float height)
            do! afterPaint ()

            try
                // The timing starts after every worker script has loaded.
                let! _ = clients |> Array.map (fun c -> c.Dispatch probe) |> Promise.all
                let started = now ()
                let next = ref 0
                let inWorker = ref true

                let work (client: WorkerClient<Mandelbrot.Tile, Mandelbrot.Reply>) = promise {
                    while next.Value < tileCount do
                        let index = next.Value
                        next.Value <- index + 1
                        let! reply = client.Dispatch(tile index)
                        inWorker.Value <- inWorker.Value && reply.inWorker
                        context.putImageData (toImage reply.pixels width tileHeight, 0., float (index * tileHeight))
                }

                let! _ = clients |> Array.map work |> Promise.all

                setRun (
                    Some {
                        Mode = mode
                        Ms = int (now () - started)
                        InWorker = inWorker.Value
                    }
                )
            finally
                for c in clients do
                    c.Terminate()

                setBusy ""
        }
        |> Promise.start

    let button (label: string) (k: int) =
        Html.button [
            prop.text label
            prop.disabled (busy <> "")
            prop.onClick (fun _ -> renderWith k)
        ]

    Html.div [
        Animation()
        Html.div [
            prop.style [
                style.display.flex
                style.flexWrap.wrap
                style.gap 8
                style.margin (12, 0)
            ]
            prop.children [
                Html.span [ prop.text "Render with" ]
                button "1 worker" 1
                button "2 workers" 2
                button "4 workers" 4
                Html.span [ prop.text "or on the" ]
                button "main thread" 0
            ]
        ]
        Html.canvas [
            prop.ref canvas
            prop.width width
            prop.height height
            // Hidden until the first render, so the page has no blank box. Shown at most at its own size.
            prop.hidden (busy = "" && run.IsNone)
            prop.style [
                style.width (length.percent 100)
                style.maxWidth width
                style.custom ("height", "auto")
                style.verticalAlign.top
            ]
        ]
        Html.p [
            prop.style [ style.margin (8, 0, 0, 0) ]
            prop.text (
                match run with
                | _ when busy <> "" -> $"Rendering: {busy}..."
                | Some r -> $"{r.Mode}: {r.Ms} ms. The handler ran in a worker: {r.InWorker}."
                | None -> "Press a button."
            )
        ]
    ]
