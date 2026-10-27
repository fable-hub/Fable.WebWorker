module PairWorker

open Fable.Core.JS
open Fable.WebWorker

let Offset = 100

let First =
    WebWorker.define (fun (x: int) -> promise { return Probe.here "first" (x + 1) })

let Second =
    WebWorker.define (fun (x: int) -> promise { return Probe.here "second" (x * 2) })
