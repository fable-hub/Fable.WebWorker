module SharedCode.MessagesDemo

open Feliz
open Fable.WebWorker
open SharedCode
open SharedCode.Messages

[<ReactComponent>]
let MessagesDemo () =
    let _, dispatch = React.useWebWorker TextStats.Worker
    let title, setTitle = React.useState "Notes"
    let body, setBody = React.useState "One worker answers several kinds of requests."
    let output, setOutput = React.useState "Press a button."

    let send (msg: Msg) =
        dispatch msg
        |> Promise.iter (fun answer ->
            setOutput $"{describe answer.Reply}. The handler ran in a worker: {answer.InWorker}."
        )

    Html.div [
        Html.p [
            Html.label [
                prop.children [
                    Html.text "Title "
                    Html.input [
                        prop.value title
                        prop.onChange (fun (v: string) -> setTitle v)
                    ]
                ]
            ]
        ]
        Html.p [
            Html.label [
                prop.children [
                    Html.text "Text "
                    Html.textarea [
                        prop.value body
                        prop.rows 3
                        prop.style [ style.width (length.percent 100) ]
                        prop.onChange (fun (v: string) -> setBody v)
                    ]
                ]
            ]
        ]
        Html.div [
            prop.style [ style.display.flex; style.flexWrap.wrap; style.gap 12 ]
            prop.children [
                Html.button [
                    prop.text "Count"
                    prop.onClick (fun _ -> send (Count body))
                ]
                Html.button [
                    prop.text "Summarize"
                    prop.onClick (fun _ -> send (Summarize({ Title = title; Body = body }: Sample)))
                ]
                Html.button [ prop.text "Reset"; prop.onClick (fun _ -> send Reset) ]
            ]
        ]
        Html.p [ prop.text output ]
    ]
