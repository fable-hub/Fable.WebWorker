module ProcessFile.Summarize

open Fable.Core
open Fable.WebWorker
open Browser.Types

[<Emit("performance.now()")>]
let private now () : float = jsNative

[<Emit("$0.arrayBuffer()")>]
let private readBytes (file: File) : JS.Promise<JS.ArrayBuffer> = jsNative

[<Emit("new TextDecoder().decode($0)")>]
let private decode (bytes: JS.ArrayBuffer) : string = jsNative

[<Emit("crypto.subtle.digest('SHA-256', $0)")>]
let private sha256 (bytes: JS.ArrayBuffer) : JS.Promise<JS.ArrayBuffer> = jsNative

[<Emit("Array.from(new Uint8Array($0), b => b.toString(16).padStart(2, '0')).join('')")>]
let private toHex (bytes: JS.ArrayBuffer) : string = jsNative

let private countLinesAndWords (text: string) =
    let mutable lines = 0
    let mutable words = 0
    let mutable inWord = false

    for c in text do
        if c = '\n' then
            lines <- lines + 1

        if System.Char.IsWhiteSpace c then
            inWord <- false
        elif not inWord then
            inWord <- true
            words <- words + 1

    // A last line without a line break still counts.
    if text.Length > 0 && not (text.EndsWith "\n") then
        lines <- lines + 1

    lines, words

// The request is the File itself. The worker reads it, so the page never touches the content.
let Worker =
    WebWorker.define (fun (file: File) -> promise {
        let started = now ()
        let! bytes = readBytes file
        let! hash = sha256 bytes
        let lines, words = countLinesAndWords (decode bytes)

        return {|
            name = file.name
            bytes = file.size
            lines = lines
            words = words
            sha256 = toHex hash
            ms = now () - started
            inWorker = WebWorker.isWorkerScope ()
        |}
    })
