module AppWorker

open Fable.Core.JS
open Fable.WebWorker

type Reply = {
    tag: string
    value: int
    inWorker: bool
}

let private reply (tag: string) (value: int) : Reply = {
    tag = tag
    value = value
    inWorker = WebWorker.isWorkerScope ()
}

let First =
    WebWorker.define (fun (x: int) -> promise { return reply "first" (x + 1) })

let Second =
    WebWorker.define (fun (x: int) -> promise { return reply "second" (x * 2) })
