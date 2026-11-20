module ImagePixels.Demo

open Fable.Core
open Fable.Core.JsInterop
open Feliz
open Fable.WebWorker
open Browser.Types
open ImagePixels

let private width = 800
let private height = 600

[<Emit("performance.now()")>]
let private now () : float = jsNative

[<Emit("new ImageData($0, $1, $2)")>]
let private toImage (pixels: byte[]) (width: int) (height: int) : ImageData = jsNative

// A gradient with shapes, lines and text, so the blur has edges to soften.
let private drawScene (ctx: CanvasRenderingContext2D) =
    let gradient = ctx.createLinearGradient (0., 0., float width, float height)
    gradient.addColorStop (0., "#ef476f")
    gradient.addColorStop (0.5, "#ffd166")
    gradient.addColorStop (1., "#118ab2")
    ctx.fillStyle <- !^gradient
    ctx.fillRect (0., 0., float width, float height)

    ctx.fillStyle <- !^"#073b4c"
    ctx.beginPath ()
    ctx.arc (230., 280., 130., 0., 2. * System.Math.PI)
    ctx.fill ()

    ctx.fillStyle <- !^"#ffffff"
    ctx.fillRect (420., 120., 260., 180.)

    ctx.strokeStyle <- !^"#06d6a0"
    ctx.lineWidth <- 6.

    for i in 0..9 do
        ctx.beginPath ()
        ctx.moveTo (60., 430. + float i * 14.)
        ctx.lineTo (740., 400. + float i * 18.)
        ctx.stroke ()

    ctx.fillStyle <- !^"#073b4c"
    ctx.font <- "bold 72px sans-serif"
    ctx.fillText ("Fable.WebWorker", 90., 560.)

[<ReactComponent>]
let ImageDemo () =
    let result, filter = React.useWebWorkerResult Filters.Worker
    let sourceRef = React.useElementRef ()
    let resultRef = React.useElementRef ()
    let original = React.useRef (None: ImageData option)
    let ready, setReady = React.useState false
    let gray, setGray = React.useState true
    let radius, setRadius = React.useState 6
    let timing, setTiming = React.useState None
    let started = React.useRef 0.

    let context (ref: IRefValue<HTMLElement option>) =
        (ref.current.Value :?> HTMLCanvasElement).getContext_2d()

    // Draws the generated image once and keeps its pixels.
    React.useEffect (
        (fun () ->
            let ctx = context sourceRef
            drawScene ctx
            original.current <- Some(ctx.getImageData (0., 0., float width, float height))
            setReady true
        ),
        [||]
    )

    // Sends the original pixels to the worker after every change. A newer change replaces one still waiting.
    React.useEffect (
        (fun () ->
            if ready then
                started.current <- now ()

                filter {|
                    image = original.current.Value
                    gray = gray
                    radius = radius
                |}
        ),
        [| box ready; box gray; box radius |]
    )

    // Draws the filtered image when the worker answers.
    React.useEffect (
        (fun () ->
            match result with
            | Some(WorkerResult.Loaded reply) ->
                (context resultRef).putImageData(toImage reply.pixels width height, 0., 0.)
                setTiming (Some(int (now () - started.current), int reply.ms, reply.inWorker))
            | _ -> ()
        ),
        [| box result |]
    )

    let canvas (ref: IRefValue<HTMLElement option>) (label: string) =
        Html.div [
            Html.p [ prop.text label ]
            Html.canvas [
                prop.ref ref
                prop.width width
                prop.height height
                prop.style [
                    style.width (length.percent 100)
                    style.custom ("height", "auto")
                ]
            ]
        ]

    Html.div [
        Html.div [
            prop.style [
                style.display.flex
                style.flexWrap.wrap
                style.alignItems.center
                style.gap 16
            ]
            prop.children [
                Html.label [
                    Html.input [
                        prop.type'.checkbox
                        prop.isChecked gray
                        prop.onChange (fun (checked': bool) -> setGray checked')
                    ]
                    Html.text " Grayscale"
                ]
                Html.label [
                    Html.text $"Blur radius {radius} "
                    Html.input [
                        prop.type'.range
                        prop.min 0
                        prop.max 40
                        prop.value radius
                        prop.onChange (fun (value: float) -> setRadius (int value))
                    ]
                ]
            ]
        ]
        Html.p [
            prop.text (
                match timing with
                | Some(roundTrip, filterMs, inWorker) ->
                    $"From the change to the drawn image, including any wait in the queue: {roundTrip} ms. Filter in the worker: {filterMs} ms. The handler ran in a worker: {inWorker}."
                | None -> "Drawing the image..."
            )
        ]
        Html.div [
            prop.style [
                style.display.grid
                style.custom ("gridTemplateColumns", "repeat(auto-fit, minmax(280px, 1fr))")
                style.gap 12
            ]
            prop.children [ canvas sourceRef "Original"; canvas resultRef "Filtered" ]
        ]
    ]
