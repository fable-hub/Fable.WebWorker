module Search.Demo

open Fable.Core
open Feliz
open Search

[<Emit("Math.floor(Math.random() * 400)")>]
let private randomDelay () : int = jsNative

[<ReactComponent>]
let SearchDemo () =
    let _, dispatch = React.useWebWorker Products.Worker
    let query, setQuery = React.useState ""
    let slow, setSlow = React.useState false
    let answer, setAnswer = React.useState None
    let sent, setSent = React.useStateWithUpdater 0
    let dropped, setDropped = React.useStateWithUpdater 0
    // The number of the newest request. An answer is current only while its own number is still the newest.
    let newest = React.useRef 0

    let search (text: string) (slow: bool) =
        newest.current <- newest.current + 1
        let mine = newest.current
        setSent (fun n -> n + 1)

        promise {
            let! reply =
                dispatch {|
                    query = text
                    limit = 10
                    delayMs = (if slow then randomDelay () else 0)
                |}

            if mine = newest.current then
                setAnswer (Some reply)
            else
                setDropped (fun n -> n + 1)
        }
        |> Promise.start

    React.useEffect ((fun () -> search "" false), [||])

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
                        search text slow
                    )
                ]
                Html.label [
                    Html.input [
                        prop.type'.checkbox
                        prop.isChecked slow
                        prop.onChange (fun (checked': bool) -> setSlow checked')
                    ]
                    Html.text " Delay each answer by 0 to 400 ms"
                ]
            ]
        ]
        Html.p [
            prop.text (
                match answer with
                | Some a ->
                    $"{a.total} of 200000 products match \"{a.query}\". The first {a.matches.Length} are listed. The worker searched in {System.Math.Round(a.ms, 1)} ms. The handler ran in a worker: {a.inWorker}."
                | None -> "Loading the list in the worker..."
            )
        ]
        Html.ul [
            match answer with
            | Some a ->
                for name in a.matches do
                    Html.li [ prop.key name; prop.text name ]
            | None -> ()
        ]
        Html.p [
            prop.text $"Requests sent: {sent}. Answers dropped as stale: {dropped}."
        ]
    ]
