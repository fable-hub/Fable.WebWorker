module Main

open Fable.Core.JS
open Fable.WebWorker

let client = WebWorker.start AppWorker.Worker

let taskClient = WebWorker.start AppWorker.TaskWorker

let taskMainClient =
    WebWorker.start {
        AppWorker.TaskWorker with
            Ctor = None
    }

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
        let inWorkerAfterReply = client.InWorker()
        let! thrown = attempt (-1)
        let! taskReply = taskClient.Dispatch 21
        let taskInWorker = taskClient.InWorker()

        let! taskThrown = promise {
            try
                let! _ = taskClient.Dispatch(-1)
                return "resolved"
            with e ->
                return e.Message
        }

        let! taskMainReply = taskMainClient.Dispatch 21

        return
            box {|
                id = AppWorker.Worker.Id
                value = reply.value
                handlerInWorker = reply.inWorker
                name = reply.name
                clientInWorker = inWorkerAfterReply
                thrown = thrown
                clientInWorkerAfterThrow = client.InWorker()
                taskId = AppWorker.TaskWorker.Id
                taskValue = taskReply.value
                taskHandlerInWorker = taskReply.inWorker
                taskClientInWorker = taskInWorker
                taskThrown = taskThrown
                taskMainValue = taskMainReply.value
                taskMainHandlerInWorker = taskMainReply.inWorker
                taskMainClientInWorker = taskMainClient.InWorker()
            |}
    }
)
