module Unclonable

open Fable.Core.JS
open Fable.WebWorker

// Request 1 returns a record that holds a function. Structured clone cannot send it.
let Def =
    WebWorker.define (fun (n: int) -> promise {
        if n = 1 then
            return box {| action = (fun () -> 1) |}
        else
            return box (Probe.here "unclonable" n)
    })
