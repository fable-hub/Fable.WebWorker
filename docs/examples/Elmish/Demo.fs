module ElmishRecipe.Demo

open Elmish
open Fable.Core
open Feliz
open Feliz.UseElmish
open Fable.WebWorker
open ElmishRecipe
open ElmishRecipe.Requests

type Model = {
    Title: string
    Body: string
    Output: string
    InFlight: int
}

type Msg =
    | TitleChanged of string
    | BodyChanged of string
    | Send of Request
    | Received of Answer
    | Failed of exn

let init () =
    {
        Title = "Notes"
        Body = "An Elmish program sends requests to a worker and gets the replies as messages."
        Output = "Press a button."
        InFlight = 0
    },
    Cmd.none

// post is the dispatch function of the worker. update stays pure: it returns the command and the runtime runs it.
let update (post: Request -> JS.Promise<Answer>) (msg: Msg) (model: Model) : Model * Cmd<Msg> =
    match msg with
    | TitleChanged title -> { model with Title = title }, Cmd.none
    | BodyChanged body -> { model with Body = body }, Cmd.none
    | Send request ->
        {
            model with
                InFlight = model.InFlight + 1
        },
        Cmd.OfPromise.either post request Received Failed
    | Received answer ->
        {
            model with
                Output = $"{describe answer.Reply}. The handler ran in a worker: {answer.InWorker}."
                InFlight = model.InFlight - 1
        },
        Cmd.none
    | Failed error ->
        {
            model with
                Output = $"The request failed: {error.Message}"
                InFlight = model.InFlight - 1
        },
        Cmd.none

let view (model: Model) (dispatch: Msg -> unit) =
    Html.div [
        Html.p [
            Html.label [
                prop.children [
                    Html.text "Title "
                    Html.input [
                        prop.value model.Title
                        prop.onChange (fun (v: string) -> dispatch (TitleChanged v))
                    ]
                ]
            ]
        ]
        Html.p [
            Html.label [
                prop.children [
                    Html.text "Text "
                    Html.textarea [
                        prop.value model.Body
                        prop.rows 3
                        prop.style [ style.width (length.percent 100) ]
                        prop.onChange (fun (v: string) -> dispatch (BodyChanged v))
                    ]
                ]
            ]
        ]
        Html.div [
            prop.style [ style.display.flex; style.flexWrap.wrap; style.gap 12 ]
            prop.children [
                Html.button [
                    prop.text "Count"
                    prop.onClick (fun _ -> dispatch (Send(Count model.Body)))
                ]
                Html.button [
                    prop.text "Summarize"
                    prop.onClick (fun _ ->
                        dispatch (
                            Send(
                                Summarize(
                                    {
                                        Title = model.Title
                                        Body = model.Body
                                    }
                                    : Sample
                                )
                            )
                        )
                    )
                ]
                Html.button [
                    prop.text "Reset"
                    prop.onClick (fun _ -> dispatch (Send Reset))
                ]
            ]
        ]
        Html.p [ prop.text model.Output ]
        Html.p [ prop.text $"Requests in flight: {model.InFlight}." ]
    ]

/// The worker starts with the component and terminates when it unmounts.
[<ReactComponent>]
let ElmishDemo () =
    let _, post = React.useWebWorker TextStats.Worker
    let model, dispatch = React.useElmish (init, update post, [||])
    view model dispatch
