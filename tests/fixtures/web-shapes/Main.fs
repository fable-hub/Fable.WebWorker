module Main

open Fable.Core.JS
open Fable.WebWorker

/// Starts the definition and sends one request right away.
let ask (shape: string) (def: WorkerDef<int, Probe.Reply>) : Promise<obj> =
    let client = WebWorker.start def

    promise {
        let! reply = client.Dispatch 10

        return
            box {|
                shape = shape
                id = def.Id
                who = reply.who
                value = reply.value
                handlerInWorker = reply.inWorker
                clientInWorker = client.InWorker()
            |}
    }

let once =
    Maker.FnValue(fun (x: int) -> promise { return Probe.here "once" (x + 5) })

Report.publish (
    promise {
        let asks = [
            yield! Shapes.Mapped |> List.map (ask "listMap")
            yield! Shapes.Looped |> List.map (ask "loop")
            yield! Shapes.Twice |> List.map (ask "twice")
            yield ask "once" once
        ]

        let! rows = Report.all (List.toArray asks)
        return box rows
    }
)
