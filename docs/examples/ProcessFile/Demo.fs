module ProcessFile.Demo

open Fable.Core
open Feliz
open Browser.Types
open ProcessFile

// A Blob that wraps text, turned into a File, behaves like a file the user picked.
[<Emit("new File([$0], $1, { type: 'text/plain' })")>]
let private makeFile (text: string) (name: string) : File = jsNative

let private sampleFile () =
    let rows =
        Array.init 100000 (fun i -> $"Row {i}: the quick brown fox jumps over the lazy dog")

    makeFile (String.concat "\n" rows + "\n") "sample.txt"

[<ReactComponent>]
let FileDemo () =
    let _, dispatch = React.useWebWorker Summarize.Worker
    let busy, setBusy = React.useState false
    let summary, setSummary = React.useState None
    let failure, setFailure = React.useState ""

    let summarize (file: File) =
        promise {
            setBusy true
            setFailure ""

            try
                let! reply = dispatch file
                setSummary (Some reply)
            with e ->
                setSummary None
                setFailure e.Message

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
                Html.input [
                    prop.type'.file
                    prop.disabled busy
                    prop.onChange (fun (file: File) -> summarize file)
                ]
                Html.button [
                    prop.text "Create and process a sample file"
                    prop.disabled busy
                    prop.onClick (fun _ -> summarize (sampleFile ()))
                ]
            ]
        ]
        Html.p [
            prop.text (
                match summary with
                | Some s ->
                    $"{s.name}: {s.bytes} bytes, {s.lines} lines, {s.words} words. Read and hashed in {int s.ms} ms. The handler ran in a worker: {s.inWorker}."
                | None when busy -> "Reading..."
                | None when failure <> "" -> $"The worker failed: {failure}"
                | None -> "Pick a file or create the sample."
            )
        ]
        match summary with
        | Some s ->
            Html.p [
                prop.style [ style.wordBreak.breakAll ]
                prop.text $"SHA-256: {s.sha256}"
            ]
        | None -> Html.none
    ]
