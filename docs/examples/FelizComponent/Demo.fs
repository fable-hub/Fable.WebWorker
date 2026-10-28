module FelizComponent.Demo

open Feliz
open Fable.WebWorker
open FelizComponent

type ToggleDef = WorkerDef<int, {| value: int; inWorker: bool |}>

/// Starts the worker of the definition it gets. The parent mounts it, unmounts it and swaps the definition.
[<ReactComponent>]
let Runner (name: string, def: ToggleDef) =
    let _, dispatch = React.useWebWorker def
    let reply, setReply = React.useState "No request yet."
    let rerenders, setRerenders = React.useState 0
    let dispatchChanges, setDispatchChanges = React.useStateWithUpdater 0

    // Runs once per new dispatch function: after the mount and after every change of the definition.
    React.useEffect ((fun () -> setDispatchChanges (fun n -> n + 1)), [| box dispatch |])

    Html.div [
        Html.div [
            prop.style [ style.display.flex; style.flexWrap.wrap; style.gap 12 ]
            prop.children [
                Html.button [
                    prop.text "Send 7"
                    prop.onClick (fun _ ->
                        dispatch 7
                        |> Promise.iter (fun r ->
                            setReply $"{name}: value {r.value}, handler in a worker: {r.inWorker}"
                        )
                    )
                ]
                Html.button [
                    prop.text "Rerender"
                    prop.onClick (fun _ -> setRerenders (rerenders + 1))
                ]
            ]
        ]
        Html.p [ prop.text reply ]
        Html.p [
            prop.text $"Rerenders: {rerenders}. Different dispatch functions since the mount: {dispatchChanges}."
        ]
    ]

[<ReactComponent>]
let HookDemo () =
    let useSquare, setUseSquare = React.useState false
    let mounted, setMounted = React.useState true

    Html.div [
        Html.div [
            prop.style [ style.display.flex; style.flexWrap.wrap; style.gap 12 ]
            prop.children [
                Html.button [
                    prop.text (
                        if useSquare then
                            "Switch to Toggle.Double"
                        else
                            "Switch to Toggle.Square"
                    )
                    prop.onClick (fun _ -> setUseSquare (not useSquare))
                ]
                Html.button [
                    prop.text (if mounted then "Unmount" else "Mount")
                    prop.onClick (fun _ -> setMounted (not mounted))
                ]
            ]
        ]
        if not mounted then
            Html.p "Unmounted. The worker has stopped."
        elif useSquare then
            Runner("Toggle.Square", Toggle.Square)
        else
            Runner("Toggle.Double", Toggle.Double)
    ]
