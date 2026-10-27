module Shapes

open Fable.Core.JS
open Fable.WebWorker

let h1 (x: int) : Promise<Probe.Reply> = promise { return Probe.here "h1" (x + 1) }

let h2 (x: int) : Promise<Probe.Reply> = promise { return Probe.here "h2" (x * 2) }

/// One call site that runs twice, through List.map.
let Mapped = [ h1; h2 ] |> List.map WebWorker.define

/// One call site that runs twice, in a loop.
let Looped =
    let defs = ResizeArray<WorkerDef<int, Probe.Reply>>()

    for h in [ h1; h2 ] do
        defs.Add(WebWorker.define h)

    List.ofSeq defs

let FnValue: (int -> Promise<Probe.Reply>) -> WorkerDef<int, Probe.Reply> =
    WebWorker.define

/// One function value that two definitions use.
let Twice = [ FnValue h1; FnValue h2 ]
