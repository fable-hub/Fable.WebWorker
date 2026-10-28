module Report

open Fable.Core

/// Stores one entry of the page run in globalThis.__results, where the test reads it.
[<Emit("(globalThis.__results ??= {})[$0] = $1")>]
let record (key: string) (value: obj) : unit = jsNative
