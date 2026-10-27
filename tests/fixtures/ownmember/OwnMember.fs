module OwnMember

open Fable.WebWorker.CompilerPlugins

type Maker =
    [<WorkerFactory>]
    static member define(h: int -> int, ?ctor: unit -> obj) = (h, ctor)

let Made = Maker.define (fun x -> x + 1)
