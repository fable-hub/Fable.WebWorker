module Page

open Fable.Core.JS
open Fable.WebWorker

/// Starts the definition, sends one request right away and describes the outcome.
let ask (label: string) (def: WorkerDef<int, Probe.Reply>) : Promise<obj> =
    let client = WebWorker.start def

    promise {
        let! reply = client.Dispatch 10

        return
            box {|
                label = label
                id = def.Id
                who = reply.who
                value = reply.value
                handlerInWorker = reply.inWorker
                clientInWorker = client.InWorker()
            |}
    }
