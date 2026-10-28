module Probe

open Fable.Core
open Fable.Core.JsInterop
open Fable.WebWorker

/// Tells where a handler ran, as plain data. Inside a worker, the name is the worker ID with `_` for `:`.
let here (label: string) (n: int) = {|
    label = label
    n = n
    inWorker = WebWorker.isWorkerScope ()
    name = (emitJsExpr () "self.name": string)
|}
