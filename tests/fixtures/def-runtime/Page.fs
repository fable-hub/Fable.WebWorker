module Page

open Fable.Core
open Fable.Core.JsInterop
open Fable.WebWorker

let start (def: WorkerDef<'Req, 'Res>) : WorkerClient<'Req, 'Res> = WebWorker.start def

/// The constructor of a worker file under another worker ID. That worker holds no handler for it.
let private withId (id: string) (ctor: unit -> WorkerInstance) : unit -> WorkerInstance =
    emitJsExpr (ctor, id) "Object.assign(() => $0(), { workerId: $1 })"

/// Request 2 makes the handler throw before it returns a promise.
let Throwing =
    WebWorker.define (
        (fun (n: int) ->
            if n = 2 then
                failwith "handler 2 failed"
            else
                Promise.lift (Probe.here "throwing" n)
        ),
        ctor = withId "def-runtime/unknown:1:1:00000000" Plain.Def.Ctor.Value
    )

/// Its worker answers noHandler for every request.
let Missing =
    WebWorker.define (
        (fun (n: int) -> Promise.lift (Probe.here "missing" n)),
        ctor = withId "def-runtime/unknown:2:2:00000000" Plain.Def.Ctor.Value
    )

/// An explicit constructor without a workerId property gives the definition an empty ID.
let NoId =
    WebWorker.define ((fun (n: int) -> Promise.lift (Probe.here "no-id" n)), ctor = fun () -> Plain.Def.Ctor.Value())

/// Starts the worker of KB but targets the ID of KA.
let Copy = { KA.Def with Ctor = KB.Def.Ctor }

/// The worker script answers every request with protocol version 2, which this runtime does not speak.
let V2 =
    WebWorker.define (
        (fun (n: int) -> Promise.lift (Probe.here "v2" n)),
        ctor =
            withId
                "def-runtime/v2:3:3:00000000"
                (fun () ->
                    emitJsExpr () "new Worker(new URL('../v2reply.worker.js', import.meta.url), { type: 'module' })"
                )
    )
