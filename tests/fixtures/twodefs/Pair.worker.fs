module PairWorker

open Fable.WebWorker
open Fable.Core.JS

let First = WebWorker.define (fun (x: int) -> promise { return x + 1 })

let Second = WebWorker.define (fun (x: int) -> promise { return x * 2 })
