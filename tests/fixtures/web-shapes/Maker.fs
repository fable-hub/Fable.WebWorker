module Maker

open Fable.Core.JS
open Fable.WebWorker

/// A function value of define. The page uses it once, and no worker ever calls it.
let FnValue: (int -> Promise<Probe.Reply>) -> WorkerDef<int, Probe.Reply> =
    WebWorker.define
