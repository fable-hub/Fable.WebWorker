module Main

open Fable.Core.JS
open Fable.WebWorker

let describe (def: WorkerDef<int, Probe.Reply>) (client: WorkerClient<int, Probe.Reply>) (reply: Probe.Reply) = {|
    id = def.Id
    who = reply.who
    value = reply.value
    handlerInWorker = reply.inWorker
    name = reply.name
    clientInWorker = client.InWorker()
|}

// Each client sends its request right after start. Everything starts before anything is awaited.
let first = WebWorker.start PairWorker.First
let firstReply = first.Dispatch 10
let second = WebWorker.start PairWorker.Second
let secondReply = second.Dispatch 10
let referrer = WebWorker.start ReferrerWorker.Worker
let referrerReply = referrer.Dispatch 10

// First's ID with the constructor of the referrer: the referrer's worker has to answer with First's handler.
let crossDef = {
    PairWorker.First with
        Ctor = ReferrerWorker.Worker.Ctor
}

let cross = WebWorker.start crossDef
let crossReply = cross.Dispatch 10

Report.publish (
    promise {
        let! r1 = firstReply
        let! r2 = secondReply
        let! r3 = referrerReply
        let! r4 = crossReply

        return
            box {|
                first = describe PairWorker.First first r1
                second = describe PairWorker.Second second r2
                referrer = describe ReferrerWorker.Worker referrer r3
                cross = describe crossDef cross r4
            |}
    }
)
