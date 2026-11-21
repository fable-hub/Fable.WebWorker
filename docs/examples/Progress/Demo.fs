module Progress.Demo

open Fable.Core
open Feliz
open Progress

let private total = 6000000

[<Emit("performance.now()")>]
let private now () : float = jsNative

[<ReactComponent>]
let ProgressDemo () =
    let dispatch = React.useWebWorker Chunk.Worker
    let chunks, setChunks = React.useState 50
    let busy, setBusy = React.useState false
    let finished, setFinished = React.useState 0
    let found, setFound = React.useState 0
    let outcome, setOutcome = React.useState None
    // The chunk count of the current or last run, so the display does not follow the select.
    let runChunks, setRunChunks = React.useState None
    let failure, setFailure = React.useState (None: string option)

    let run () =
        promise {
            setBusy true
            setFinished 0
            setFound 0
            setOutcome None
            setFailure None
            let count = chunks
            setRunChunks (Some count)
            let size = total / count
            let started = now ()
            let mutable primes = 0
            let mutable inWorker = true

            try
                // One request at a time. The reply of a chunk is the moment to update the page.
                for i in 0 .. count - 1 do
                    let! reply =
                        dispatch {|
                            first = i * size
                            until = (i + 1) * size
                        |}

                    primes <- primes + reply.count
                    inWorker <- inWorker && reply.inWorker
                    setFinished (i + 1)
                    setFound primes

                setOutcome (Some(int (now () - started), inWorker))
            with e ->
                // A rejected chunk ends the run. Without this the button would stay disabled.
                setFailure (Some e.Message)

            setBusy false
        }
        |> Promise.start

    Html.div [
        Html.div [
            prop.style [
                style.display.flex
                style.flexWrap.wrap
                style.alignItems.center
                style.gap 12
            ]
            prop.children [
                Html.select [
                    prop.value chunks
                    prop.disabled busy
                    prop.onChange (fun (v: string) -> setChunks (int v))
                    prop.children [
                        Html.option [ prop.value 10; prop.text "10 chunks" ]
                        Html.option [ prop.value 50; prop.text "50 chunks" ]
                        Html.option [ prop.value 250; prop.text "250 chunks" ]
                    ]
                ]
                Html.button [
                    prop.text "Count primes below 6,000,000"
                    prop.disabled busy
                    prop.onClick (fun _ -> run ())
                ]
            ]
        ]
        let shownChunks = defaultArg runChunks chunks

        Html.p [
            Html.progress [
                prop.max shownChunks
                prop.value finished
                prop.style [ style.width (length.percent 100) ]
            ]
        ]

        Html.p [
            prop.text (
                match failure, outcome with
                | Some message, _ -> $"The run stopped after {finished} of {shownChunks} chunks: {message}"
                | None, Some(ms, inWorker) ->
                    $"Done: {found} primes in {ms} ms from {shownChunks} requests. The handler ran in a worker: {inWorker}."
                | None, None ->
                    $"{finished} of {shownChunks} chunks, {finished * 100 / shownChunks}%%. Primes found so far: {found}."
            )
        ]
    ]
