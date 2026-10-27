module Entry

open Fable.Core
open Fable.Core.JsInterop

[<ImportMember("react")>]
let createElement (tag: obj, props: obj, child: obj) : obj = jsNative

[<ImportMember("react-dom/client")>]
let createRoot (el: obj) : obj = jsNative

do
    (createRoot (emitJsExpr () "document.getElementById('root')"))?render (createElement (Main.App, null, null))
    |> ignore
