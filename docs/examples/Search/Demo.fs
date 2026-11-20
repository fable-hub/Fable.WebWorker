module Search.Demo

open Fable.Core
open Feliz
open Fable.WebWorker
open Search

[<Emit("Math.floor(Math.random() * 400)")>]
let private randomDelay () : int = jsNative

[<ReactComponent>]
let SearchDemo () =
    let answer, search = React.useWebWorkerResult Products.Worker
    let query, setQuery = React.useState ""
    let slow, setSlow = React.useState false
    let asked, setAsked = React.useStateWithUpdater 0

    // Counts the searches the component asked for. The worker may compute fewer of them.
    let ask (text: string) (slow: bool) =
        setAsked (fun n -> n + 1)

        search {|
            query = text
            limit = 10
            delayMs = (if slow then randomDelay () else 0)
        |}

    React.useEffect ((fun () -> ask "" false), [||])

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
                    prop.type'.search
                    prop.placeholder "Try: oak lamp, steel, 1999"
                    prop.value query
                    prop.style [ style.minWidth 240 ]
                    prop.onChange (fun (text: string) ->
                        setQuery text
                        ask text slow
                    )
                ]
                Html.label [
                    Html.input [
                        prop.type'.checkbox
                        prop.isChecked slow
                        prop.onChange (fun (checked': bool) -> setSlow checked')
                    ]
                    Html.text " Delay each answer by 0 to 400 ms, so more keystrokes wait in the queue"
                ]
            ]
        ]
        Html.p [
            prop.text (
                match answer with
                | Some(WorkerResult.Loaded a)
                | Some(WorkerResult.Reloading a) ->
                    $"{a.total} of 200000 products match \"{a.query}\". The first {a.matches.Length} are listed. The worker searched in {System.Math.Round(a.ms, 1)} ms. The handler ran in a worker: {a.inWorker}."
                | Some(WorkerResult.Failed message) -> $"The worker failed: {message}"
                | Some WorkerResult.Loading
                | None -> "Loading the list in the worker..."
            )
        ]
        Html.ul [
            match answer with
            | Some(WorkerResult.Loaded a)
            | Some(WorkerResult.Reloading a) ->
                for name in a.matches do
                    Html.li [ prop.key name; prop.text name ]
            | _ -> ()
        ]
        Html.p [
            match answer with
            | Some(WorkerResult.Loaded a)
            | Some(WorkerResult.Reloading a) ->
                prop.text
                    $"The component asked for {asked} searches and the worker computed {a.handled}. A newer request replaces the one waiting, so the worker computes fewer when typing outruns it."
            | _ -> prop.text $"The component asked for {asked} searches."
        ]
    ]
