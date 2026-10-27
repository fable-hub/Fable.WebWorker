module Report

open Fable.Core

[<Emit("globalThis.__results = $0")>]
let private set (results: obj) : unit = jsNative

[<Emit("Promise.all($0)")>]
let all (promises: JS.Promise<'T> array) : JS.Promise<'T array> = jsNative

[<Emit("new Promise(resolve => setTimeout(resolve, $0))")>]
let sleep (ms: int) : JS.Promise<unit> = jsNative

/// Publishes the outcome of a page run where the test reads it. An exception becomes a failure entry.
let publish (run: JS.Promise<obj>) : unit =
    Promise.eitherEnd set (fun e -> set {| failure = e.Message |}) run
