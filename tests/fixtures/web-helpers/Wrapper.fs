module Wrapper

open Fable.Core.JS
open Fable.WebWorker

/// A wrapper with a single use. No worker ever calls it.
let wrap (handle: int -> Promise<Probe.Reply>) = WebWorker.define handle
