module OwnMemberModule

open Fable.WebWorker.CompilerPlugins

[<WorkerFactory>]
let define (h: int -> int) (ctor: (unit -> obj) option) = (h, ctor)
