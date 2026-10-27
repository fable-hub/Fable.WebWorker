module Main

open Fable.Core.JS
open Fable.WebWorker

let client = WebWorker.start AppWorker.Worker

let attempt (req: int) : Promise<string> = promise {
    try
        let! _ = client.Dispatch req
        return "resolved"
    with e ->
        return e.Message
}

Report.publish (
    promise {
        let! reply = client.Dispatch 41
        let inWorkerAfterReply = client.InWorker
        let! thrown = attempt (-1)

        return
            box {|
                id = AppWorker.Worker.Id
                value = reply.value
                handlerInWorker = reply.inWorker
                name = reply.name
                clientInWorker = inWorkerAfterReply
                thrown = thrown
                clientInWorkerAfterThrow = client.InWorker
            |}
    }
)
