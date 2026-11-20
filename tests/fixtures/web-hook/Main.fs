module Main

open Fable.Core
open Feliz
open Fable.WebWorker

/// Sends one request from its own passive effect and records the reply under the tag "child". A child effect
/// runs before the effect of its parent, so the hook has not started the worker yet.
[<ReactComponent>]
let ChildRequester (dispatch: int -> JS.Promise<AppWorker.Reply>) =
    React.useEffect (
        (fun () ->
            dispatch 5
            |> Promise.iter (fun reply ->
                Report.record "child" {|
                    value = reply.value
                    handlerInWorker = reply.inWorker
                |}
            )
        ),
        [||]
    )

    Html.none

/// Starts the worker of the definition, sends one request for it and records the reply under the tag.
[<ReactComponent>]
let Requester (def: WorkerDef<int, AppWorker.Reply>) =
    let _, dispatch = React.useWebWorker def

    React.useEffect (
        (fun () ->
            dispatch 41
            |> Promise.iter (fun reply ->
                Report.record reply.tag {|
                    value = reply.value
                    handlerInWorker = reply.inWorker
                |}
            )
        ),
        [| box dispatch |]
    )

    ChildRequester dispatch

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

ReactDOM.createRoot(Browser.Dom.document.getElementById "root").render(App())
