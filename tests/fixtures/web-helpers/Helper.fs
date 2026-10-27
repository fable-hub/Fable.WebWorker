module Helper

open Fable.Core.JS
open Fable.WebWorker

/// A wrapper that is not inline. Every caller shares this one call site.
let mkK (k: int) =
    WebWorker.define (fun (x: int) -> promise { return Probe.here $"k{k}" (x + k) })

let A = mkK 1
