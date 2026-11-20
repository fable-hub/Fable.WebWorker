/// Components that run in the browser page. The page has no real worker file, so the definition
/// uses a worker object that queues each posted request. A button releases a pending request:
/// the handler runs and the worker object posts the same reply message as the runtime's worker.
/// Nothing is answered on its own, so a test decides the order in which replies arrive.
module Fable.Ripple.WebWorker.ComponentTests.Components

open Fable.Core
open Fable.Core.JsInterop
open Fable.Ripple
open Fable.Ripple.Dom
open Fable.Ripple.WebWorker
open Fable.WebWorker
open type Fable.Ripple.Dom.Test.RippleRegistry

type Request = { Value: int }

/// Workers created and terminated so far, replies the worker has sent, and requests still queued.
let created = Var.create 0
let terminated = Var.create 0
let replies = Var.create 0
let pending = Var.create 0

/// Answers at once. A negative value is an error.
let private handle (req: Request) : JS.Promise<string> =
    Promise.create (fun resolve reject ->
        if req.Value < 0 then
            reject (exn "negative request")
        else
            resolve $"result {req.Value}"
    )

/// A request that cannot be cloned. Reading it throws a value that has no printable text.
[<Emit("({ get Value() { throw { toString() { throw new Error('no text') } } } })")>]
let private unclonableRequest () : Request = jsNative

/// The posted requests that have no reply yet, oldest first. Each entry is the message ID and the request.
let private queue = ResizeArray<obj * Request>()

/// Releases the request at the index of the queue.
let mutable private releaseAt: int -> unit = ignore

let private releaseOldest () = releaseAt 0
let private releaseNewest () = releaseAt (queue.Count - 1)

let private startWorker () : WorkerInstance =
    let self = ref Unchecked.defaultof<WorkerInstance>

    let reply (id: obj) (kind: string) (extra: (string * obj) list) =
        replies.Value <- replies.Peek() + 1

        self.Value.onmessage (
            createObj [
                "data"
                ==> createObj ([ "fableWebWorker" ==> 1; "id" ==> id; "kind" ==> kind ] @ extra)
            ]
        )

    let postMessage (message: obj) =
        queue.Add((message?id, unbox<Request> message?req))
        pending.Value <- queue.Count

    releaseAt <-
        fun index ->
            if index >= 0 && index < queue.Count then
                let id, req = queue[index]
                queue.RemoveAt index
                pending.Value <- queue.Count

                handle req
                |> Promise.eitherEnd
                    (fun res -> reply id "ok" [ "res" ==> res ])
                    (fun e -> reply id "error" [ "error" ==> e.Message ])

    self.Value <-
        createObj [
            "postMessage" ==> postMessage
            "terminate" ==> (fun () -> terminated.Value <- terminated.Peek() + 1)
            "onmessage" ==> null
            "onerror" ==> null
        ]
        |> unbox<WorkerInstance>

    created.Value <- created.Peek() + 1
    self.Value

/// A definition as the compiler plugin makes it: the constructor carries the worker ID.
let private Worker: WorkerDef<Request, string> =
    let ctor = box startWorker
    ctor?workerId <- "ComponentTests/Components.fs"
    WebWorker.define (handle, unbox<unit -> WorkerInstance> ctor)

let private output (id: string) (text: unit -> string) =
    Html.output [ attr.id id; Html.text text ]

let private button (id: string) (onClick: unit -> unit) =
    Html.button [ attr.id id; on.click (fun _ -> onClick ()); Html.text id ]

let private count (id: string) (value: Signal<int>) =
    output id (fun () -> string value.Value)

let private startScope () : DomItem =
    let visible = Var.create true

    Html.div [
        button "hide" (fun () -> visible.Value <- false)
        Html.show (
            visible,
            fun () ->
                Signal.WebWorker.start Worker |> ignore
                Html.p [ Html.text "mounted" ]
        )
        count "created" created
        count "terminated" terminated
    ]

let private describe (state: WorkerResult<string>) =
    match state with
    | WorkerResult.Loading -> "Loading"
    | WorkerResult.Reloading value -> $"Reloading {value}"
    | WorkerResult.Loaded value -> $"Loaded {value}"
    | WorkerResult.Failed message -> $"Failed {message}"

let private mapRequest () : DomItem =
    let request = Var.create { Value = 1 }

    let send (value: int) = request.Value <- { Value = value }

    // The consumer opens Fable.Ripple and Fable.Ripple.WebWorker, and both Signal.map functions resolve.
    let doubled = request |> Signal.map (fun r -> r.Value * 2)
    let state = request |> Signal.WebWorker.map Worker

    Html.div [
        button "send-4" (fun () -> send 4)
        button "send-5" (fun () -> send 5)
        button "send-6" (fun () -> send 6)
        button "send-fail" (fun () -> send -1)
        button "release-oldest" releaseOldest
        button "release-newest" releaseNewest
        output "state" (fun () -> describe state.Value)
        count "doubled" doubled
        count "replies" replies
        count "pending" pending
    ]

/// The state of the map signal, copied out by a button after its scope is gone.
let private lastState = Var.create "unread"

let private mapScope () : DomItem =
    let visible = Var.create true
    let observed = ref None

    Html.div [
        button "hide" (fun () -> visible.Value <- false)
        Html.show (
            visible,
            fun () ->
                observed.Value <- Some(Var.create { Value = 1 } |> Signal.WebWorker.map Worker)
                Html.p [ Html.text "mounted" ]
        )
        button
            "read-state"
            (fun () ->
                match observed.Value with
                | Some state -> lastState.Value <- describe state.Value
                | None -> ()
            )
        output "last-state" (fun () -> lastState.Value)
        count "terminated" terminated
    ]

// The definition has no constructor, so the request runs on the main thread. This component uses the
// main-thread clone failure because that path needs no worker stub.
let private MainThread: WorkerDef<Request, string> = { Worker with Ctor = None }

let private mapUnprintable () : DomItem =
    let request = Var.create (unclonableRequest ())
    let state = request |> Signal.WebWorker.map MainThread

    Html.div [ output "state" (fun () -> describe state.Value) ]

let private mapLatestRequest () : DomItem =
    let request = Var.create { Value = 1 }
    let send (value: int) = request.Value <- { Value = value }
    let state = request |> Signal.WebWorker.mapLatest Worker

    Html.div [
        button "send-4" (fun () -> send 4)
        button "send-5" (fun () -> send 5)
        button "send-6" (fun () -> send 6)
        button "release-oldest" releaseOldest
        output "state" (fun () -> describe state.Value)
        count "replies" replies
        count "pending" pending
    ]

/// Handler calls of the main-thread definition below, and the requests it has not answered yet.
let private localCalls = Var.create 0
let private localPending = ResizeArray<string -> unit>()

/// A main-thread definition whose handler answers only when a button releases it.
let private Local: WorkerDef<Request, string> = {
    Worker with
        Ctor = None
        Handle =
            fun req ->
                localCalls.Value <- localCalls.Peek() + 1
                Promise.create (fun resolve _ -> localPending.Add(fun text -> resolve $"{text} {req.Value}"))
}

let private mapLatestScope () : DomItem =
    let visible = Var.create true
    let request = Var.create { Value = 1 }
    let observed = ref None

    Html.div [
        button "hide" (fun () -> visible.Value <- false)
        button "send-2" (fun () -> request.Value <- { Value = 2 })
        button
            "release-local"
            (fun () ->
                if localPending.Count > 0 then
                    localPending[0] "result"
                    localPending.RemoveAt 0
            )
        Html.show (
            visible,
            fun () ->
                observed.Value <- Some(request |> Signal.WebWorker.mapLatest Local)
                Html.p [ Html.text "mounted" ]
        )
        button
            "read-state"
            (fun () ->
                match observed.Value with
                | Some state -> lastState.Value <- describe state.Value
                | None -> ()
            )
        output "last-state" (fun () -> lastState.Value)
        count "handler-calls" localCalls
    ]

register ("StartScope", startScope)
register ("MapRequest", mapRequest)
register ("MapScope", mapScope)
register ("MapLatestRequest", mapLatestRequest)
register ("MapLatestScope", mapLatestScope)
register ("MapUnprintable", mapUnprintable)
