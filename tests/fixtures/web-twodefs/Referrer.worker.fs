module ReferrerWorker

open Fable.Core.JS
open Fable.WebWorker

/// Reads a value from another worker file, so the other file and its definitions join this worker.
let Worker =
    WebWorker.define (fun (x: int) -> promise { return Probe.here "referrer" (PairWorker.Offset + x) })
