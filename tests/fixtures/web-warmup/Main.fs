module Main

open Fable.Core
open Fable.Core.JS
open Fable.WebWorker

[<Emit("globalThis.__ran = 0; globalThis.__channel = new BroadcastChannel('fable-webworker-warmup'); globalThis.__channel.onmessage = () => { globalThis.__ran++ }")>]
let listen () : unit = jsNative

[<Emit("new Promise(resolve => { const check = () => globalThis.__ran >= $0 ? resolve() : setTimeout(check, 10); check() })")>]
let whenRan (count: int) : Promise<unit> = jsNative

[<Emit("globalThis.__ran")>]
let ran () : int = jsNative

[<Emit("new URLSearchParams(location.search).get('case')")>]
let caseName () : string = jsNative

[<Emit("new Worker('/no-such-worker.js', { type: 'module' })")>]
let missingWorker () : WorkerInstance = jsNative

let Missing =
    WebWorker.define ((fun (x: int) -> promise { return x + 1 }), ctor = missingWorker)

listen ()

// The first call of the page is warmUp. In the "ok" case the page waits for the announcement of the
// first handler run. The short margin afterwards is the only fixed wait. It lets a second run, or a
// run in the "missing" case, show up in the count.
Report.publish (
    promise {
        if caseName () = "missing" then
            do! WebWorker.warmUp (Missing, 1)
        else
            do! WebWorker.warmUp (AppWorker.Worker, 1)
            do! whenRan 1

        do! Report.sleep 200
        return box {| resolved = true; ran = ran () |}
    }
)
