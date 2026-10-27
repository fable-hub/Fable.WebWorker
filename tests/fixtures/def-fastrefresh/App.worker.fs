module AppWorker

open Fable.Core
open Fable.Core.JS
open Fable.Core.JsInterop
open Fable.WebWorker

let Worker =
    WebWorker.define (fun (n: int) -> promise {
        return {|
            text = Shared.Describe { X = n; Y = Shared.Twice n }
            inWorker = WebWorker.isWorkerScope ()
            name = (emitJsExpr () "self.name": string)
        |}
    })
