module Main

open Fable.Core
open Fable.Core.JsInterop
open Fable.WebWorker

[<ImportMember("react")>]
let createElement (tag: obj, props: obj, child: obj) : obj = jsNative

[<ImportMember("react")>]
let useEffect (f: unit -> unit, deps: obj[]) : unit = jsNative

[<ImportMember("react")>]
let useState (init: string) : string * (string -> unit) = jsNative

/// Starts the worker once, sends one request and publishes the outcome in window.__results.
let App () =
    let text, setText = useState "loading"

    useEffect (
        (fun () ->
            let client = WebWorker.start AppWorker.Worker

            client.Dispatch 21
            |> Promise.iter (fun r ->
                let items = [ "inWorker" ==> client.InWorker(); "result" ==> r ]
                emitJsStatement (createObj items) "window.__results = $0"
                setText r.text
            )
        ),
        [||]
    )

    createElement ("p", null, text)
