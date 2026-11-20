module ProcessFile.Demo

open Fable.Core
open Feliz
open Fable.WebWorker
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
    let result, summarize = React.useWebWorkerResult Summarize.Worker

    let busy =
        match result with
        | Some WorkerResult.Loading
        | Some(WorkerResult.Reloading _) -> true
        | _ -> false

    let summary =
        match result with
        | Some(WorkerResult.Loaded s)
        | Some(WorkerResult.Reloading s) -> Some s
        | _ -> None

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
                match result with
                | Some(WorkerResult.Loaded s)
                | Some(WorkerResult.Reloading s) ->
                    $"{s.name}: {s.bytes} bytes, {s.lines} lines, {s.words} words. Read and hashed in {int s.ms} ms. The handler ran in a worker: {s.inWorker}."
                | Some WorkerResult.Loading -> "Reading..."
                | Some(WorkerResult.Failed message) -> $"The worker failed: {message}"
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
