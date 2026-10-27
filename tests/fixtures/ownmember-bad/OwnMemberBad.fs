module OwnMemberBad

open Fable.WebWorker.CompilerPlugins

type Maker =
    [<WorkerFactory>]
    static member define(h: int -> int, ?name: string, ?ctor: unit -> obj) = (h, name, ctor)
