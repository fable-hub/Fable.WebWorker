module SharedCode.Demo

open Feliz
open Fable.WebWorker
open SharedCode

[<ReactComponent>]
let SharedCodeDemo () =
    let _, dispatch = React.useWebWorker Stats.Worker
    let samples, setSamples = React.useState 100000
    let result, setResult = React.useState "Press the button."

    let request: Shared.Request = { Samples = samples; Seed = 42 }
    let problem = Shared.check request

    Html.div [
        Html.label [
            prop.children [
                Html.text "Samples "
                Html.input [
                    prop.type'.number
                    prop.value samples
                    prop.onChange (fun (v: int) -> setSamples v)
                ]
            ]
        ]
        Html.button [
            prop.text "Summarize in the worker"
            prop.disabled problem.IsSome
            prop.onClick (fun _ ->
                dispatch request
                |> Promise.iter (fun summary -> setResult (Shared.describe summary))
            )
        ]
        Html.p [ prop.text (defaultArg problem result) ]
    ]
