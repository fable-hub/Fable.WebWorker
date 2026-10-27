module Shapes

open Fable.WebWorker
open Fable.Core.JS

let sameFile (x: int) : Promise<int> = promise { return x * 2 }

let myCtor () : WorkerInstance = null

let Direct = WebWorker.define (fun (x: int) -> promise { return x + 1 }) // shape:direct

let SameFile = WebWorker.define sameFile // shape:samefile

let OtherFile = WebWorker.define Handlers.inc // shape:otherfile

let Piped = sameFile |> WebWorker.define // shape:piped

let NoneCtor = WebWorker.define (sameFile, ?ctor = None) // shape:nonector

let FnValue: (int -> Promise<int>) -> WorkerDef<int, int> = WebWorker.define // shape:fnvalue

let UsedFn = FnValue sameFile

let Mapped = [ sameFile ] |> List.map WebWorker.define // shape:listmap

let handlers = [ sameFile; Handlers.inc ]

do
    for h in handlers do
        WebWorker.define h |> ignore // shape:loop

let wrap h = WebWorker.define h // shape:wrapper

let Wrapped = wrap sameFile

let Explicit = WebWorker.define (sameFile, ctor = myCtor) // shape:explicit
