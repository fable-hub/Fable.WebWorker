module Main

open Fable.Core
open Fable.Core.JS
open Fable.WebWorker

[<Emit("new URLSearchParams(location.search).get('case')")>]
let caseName () : string = jsNative

let ask (def: WorkerDef<int, Probe.Reply>) : Promise<obj> =
    let client = WebWorker.start def

    promise {
        let! reply = client.Dispatch 1

        return
            box {|
                id = def.Id
                who = reply.who
                value = reply.value
                handlerInWorker = reply.inWorker
                clientInWorker = client.InWorker()
            |}
    }

// The page runs the case that the query names, so each case gets its own page load.
Report.publish (
    promise {
        match caseName () with
        | "lazy" -> return! ask InLazyWorker.Deferred.Value
        | "await" -> return! ask AfterAwaitWorker.Worker
        | _ -> return! ask (InFunctionWorker.create ())
    }
)
