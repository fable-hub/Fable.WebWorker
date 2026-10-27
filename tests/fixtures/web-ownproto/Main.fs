module Main

open Fable.Core
open Fable.Core.JS

/// A worker written by hand. Vite bundles the script that this literal names.
[<Emit("new Worker(new URL('./Own.worker.js', import.meta.url), { type: 'module' })")>]
let newOwnWorker () : obj = jsNative

[<Emit("$0.onmessage = event => $1.push(event.data)")>]
let collect (worker: obj) (into: obj array) : unit = jsNative

[<Emit("$0.postMessage($1)")>]
let post (worker: obj) (message: obj) : unit = jsNative

[<Emit("new Promise(resolve => { const check = () => $0.length >= $1 ? resolve() : setTimeout(check, 10); check() })")>]
let whenCount (items: ResizeArray<obj>) (count: int) : Promise<unit> = jsNative

let received = ResizeArray<obj>()
let worker = newOwnWorker ()
collect worker (unbox received)

// Untagged messages. The last one has the shape of a runtime request, except for the tag.
post worker "hello"
post worker (box {| note = "untagged" |})
post worker (box {| id = 1; target = "x"; req = 2 |})

Report.publish (
    promise {
        do! whenCount received 3
        // A runtime reply would arrive right after the echoes. This short margin is the only fixed
        // wait, and it is there to show that nothing more arrives.
        do! Report.sleep 300
        return box received
    }
)
