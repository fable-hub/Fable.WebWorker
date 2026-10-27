module Twice

open Fable.Core.JS
open Fable.Core.JsInterop
open Fable.WebWorker

// A second module instance of the runtime. The query string gives it another URL, so the dev server
// evaluates it again. A static import runs before the code of this module, so both copies are
// installed before the first message reaches the worker. Fable resolves the specifier against this
// file, and the compiled runtime is in the out folder next to it.
importSideEffects "./out/fable_modules/Fable.WebWorker.0.0.0-test/WebWorker.fs.js?copy=2"

let Def = WebWorker.define (fun (n: int) -> promise { return Probe.here "twice" n })
