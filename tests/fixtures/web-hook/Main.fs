module Main

open Fable.Core
open Feliz
open Fable.WebWorker

/// Starts the worker of the definition, sends one request for it and records the reply under the tag.
[<ReactComponent>]
let Requester (def: WorkerDef<int, AppWorker.Reply>) =
    let _, dispatch = React.useWebWorker def

    React.useEffect (
        (fun () ->
            dispatch 41
            |> Promise.iter (fun reply ->
                Report.record
                    reply.tag
                    {|
                        value = reply.value
                        handlerInWorker = reply.inWorker
                    |}
            )
        ),
        [| box dispatch |]
    )

    Html.none

[<ReactComponent>]
let App () =
    let useSecond, setUseSecond = React.useState false
    let mounted, setMounted = React.useState true

    Html.div [
        Html.button [
            prop.id "switch"
            prop.text "Switch definition"
            prop.onClick (fun _ -> setUseSecond true)
        ]
        Html.button [
            prop.id "unmount"
            prop.text "Unmount"
            prop.onClick (fun _ -> setMounted false)
        ]
        if mounted then
            Requester(if useSecond then AppWorker.Second else AppWorker.First)
    ]

ReactDOM.createRoot(Browser.Dom.document.getElementById "root").render (App())
