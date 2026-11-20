module Hook.Tests

open Fable.Core
open Fable.Core.JsInterop
open Fable.WebWorker
open Feliz
open Bindings

[<Emit("globalThis.Worker = class {}")>]
let installWorkerGlobal () : unit = jsNative

[<Emit("delete globalThis.Worker")>]
let removeWorkerGlobal () : unit = jsNative

[<Emit("(globalThis.__unhandled = 0, globalThis.addEventListener('unhandledrejection', () => { globalThis.__unhandled++ }))")>]
let countUnhandledRejections () : unit = jsNative

[<Emit("globalThis.__unhandled")>]
let unhandledRejections () : int = jsNative

/// Resolves to "resolved", "rejected" or "pending" (when the promise is still open after the delay).
[<Emit("Promise.race([$0.then(() => 'resolved', () => 'rejected'), new Promise(r => setTimeout(() => r('pending'), $1))])")>]
let outcomeWithin (p: JS.Promise<int>) (ms: int) : JS.Promise<string> = jsNative

[<Emit("new Promise(r => setTimeout(r, $0))")>]
let wait (ms: int) : JS.Promise<unit> = jsNative

type Calls = {
    Constructed: int ref
    Terminated: int ref
    /// Every message the stub worker received, in order.
    Posted: ResizeArray<obj>
    /// How often the handler ran on the main thread.
    Handled: int ref
    /// Replies to the recorded request with this id, as the worker would. The arguments are the id and the result.
    Answer: int -> int -> unit
}

/// A definition whose constructor is a function with a workerId property, as the compiler plugin
/// would emit it. The worker it returns only records the calls.
let definition (id: string) : WorkerDef<int, int> * Calls =
    let constructed = ref 0
    let terminated = ref 0
    let posted = ResizeArray<obj>()
    let handled = ref 0
    let worker = ref null

    let calls = {
        Constructed = constructed
        Terminated = terminated
        Posted = posted
        Handled = handled
        Answer =
            fun id res ->
                let onmessage: obj -> unit = worker.Value?onmessage

                onmessage (
                    createObj [
                        "data"
                        ==> createObj [
                            "fableWebWorker" ==> Internal.protocolVersion
                            "id" ==> id
                            "kind" ==> "ok"
                            "res" ==> res
                        ]
                    ]
                )
    }

    let ctor () =
        constructed.Value <- constructed.Value + 1

        worker.Value <-
            createObj [
                "postMessage" ==> (fun (m: obj) -> posted.Add m)
                "terminate" ==> (fun () -> terminated.Value <- terminated.Value + 1)
                "onmessage" ==> null
                "onerror" ==> null
            ]

        unbox<WorkerInstance> worker.Value

    let boxed = box ctor
    boxed?workerId <- id

    let handle (x: int) =
        handled.Value <- handled.Value + 1
        Promise.lift (x * 2)

    WebWorker.define (handle, unbox<unit -> WorkerInstance> boxed), calls

/// Hands the dispatch function of every render to the test.
[<ReactComponent>]
let Probe (def: WorkerDef<int, int>, capture: (int -> JS.Promise<int>) -> unit) =
    let dispatch = React.useWebWorker def
    capture dispatch
    Html.none

/// Calls dispatch during the first render, before any effect has run, and hands the promise to the test.
[<ReactComponent>]
let EarlyProbe (def: WorkerDef<int, int>, capture: JS.Promise<int> -> unit) =
    let started = React.useRef false
    let dispatch = React.useWebWorker def

    if not started.current then
        started.current <- true
        capture (dispatch 20)

    Html.none

/// Calls dispatch from a layout effect that runs again whenever dispatch changes. The layout effect of a
/// rerender runs before the passive effect cleanup of the previous definition.
[<ReactComponent>]
let LayoutProbe (def: WorkerDef<int, int>, capture: JS.Promise<int> -> unit) =
    let dispatch = React.useWebWorker def
    React.useLayoutEffect ((fun () -> capture (dispatch 21)), [| box dispatch |])
    Html.none

/// Dispatches during the first render with the first definition, then switches to the second one with a
/// state update during render. React rerenders at once, so the passive effect only ever sees the second.
[<ReactComponent>]
let SwitchingProbe (first: WorkerDef<int, int>, second: WorkerDef<int, int>, capture: JS.Promise<int> -> unit) =
    let switched, setSwitched = React.useState false
    let started = React.useRef false
    let dispatch = React.useWebWorker (if switched then second else first)

    if not started.current then
        started.current <- true
        capture (dispatch 20)
        setSwitched true

    Html.none

/// Calls dispatch from its own passive effect. A child effect runs before the effect of its parent.
[<ReactComponent>]
let Child (dispatch: int -> JS.Promise<int>, capture: JS.Promise<int> -> unit) =
    React.useEffect ((fun () -> capture (dispatch 22)), [||])
    Html.none

[<ReactComponent>]
let ParentProbe (def: WorkerDef<int, int>, capture: JS.Promise<int> -> unit) =
    let dispatch = React.useWebWorker def
    Child(dispatch, capture)

/// Dispatches once from its own mount effect with an empty dependency array, which StrictMode runs twice.
[<ReactComponent>]
let MountProbe (def: WorkerDef<int, int>, capture: JS.Promise<int> -> unit) =
    let dispatch = React.useWebWorker def
    React.useEffect ((fun () -> capture (dispatch 23)), [||])
    Html.none

describe
    "React.useWebWorker"
    (fun () ->
        afterEach (fun () ->
            cleanup ()
            removeWorkerGlobal ()
        )

        testAsync
            "without a Worker global the handler runs on the main thread"
            (fun () -> promise {
                removeWorkerGlobal ()
                let def, calls = definition "a"
                let dispatches = ResizeArray<int -> JS.Promise<int>>()

                render (Probe(def, dispatches.Add)) |> ignore

                let! result = dispatches.[0]21
                expect(result).toBe 42
                expect(calls.Constructed.Value).toBe 0
            })

        test
            "dispatch keeps its identity across rerenders with the same definition"
            (fun () ->
                installWorkerGlobal ()
                let def, calls = definition "d"
                let dispatches = ResizeArray<int -> JS.Promise<int>>()

                let rendered = render (Probe(def, dispatches.Add))
                rendered.rerender (Probe(def, dispatches.Add))
                expect(dispatches.Count >= 2).toBe true
                expect(LanguagePrimitives.PhysicalEquality dispatches.[0] dispatches.[dispatches.Count - 1]).toBe true
                expect(calls.Constructed.Value).toBe 1
            )

        testAsync
            "a dispatch before the first effect turns a plain handler result into a promise"
            (fun () -> promise {
                removeWorkerGlobal ()
                let plain (x: int) : JS.Promise<int> = unbox (box (x + 1))
                let def = Internal.defineWith None plain
                let results = ResizeArray<JS.Promise<int>>()

                render (EarlyProbe(def, results.Add)) |> ignore

                let! result = results.[0]
                expect(result).toBe 21
            })

        testAsync
            "an unmount with a pending request neither resolves nor rejects it"
            (fun () -> promise {
                installWorkerGlobal ()
                countUnhandledRejections ()
                let def, calls = definition "u1"
                let dispatches = ResizeArray<int -> JS.Promise<int>>()

                let rendered = render (Probe(def, dispatches.Add))
                let pending = (dispatches.[dispatches.Count - 1]) 1
                rendered.unmount ()
                let! outcome = outcomeWithin pending 50
                do! wait 20
                expect(outcome).toBe "pending"
                expect(calls.Terminated.Value).toBe 1
                expect(unhandledRejections ()).toBe 0
            })

        testAsync
            "a dispatch from a layout effect after the definition changed goes to the new worker"
            (fun () -> promise {
                installWorkerGlobal ()
                let first, firstCalls = definition "e1"
                let second, secondCalls = definition "e2"
                let results = ResizeArray<JS.Promise<int>>()

                let rendered = render (LayoutProbe(first, results.Add))
                rendered.rerender (LayoutProbe(second, results.Add))

                expect(results.Count).toBe 2
                expect(firstCalls.Posted.Count).toBe 1
                expect(secondCalls.Posted.Count).toBe 1
                expect(firstCalls.Handled.Value + secondCalls.Handled.Value).toBe 0
                expect(firstCalls.Constructed.Value).toBe 1
                expect(firstCalls.Terminated.Value).toBe 1
                expect(secondCalls.Constructed.Value).toBe 1
                expect(secondCalls.Terminated.Value).toBe 0
            })

        test
            "a dispatch from a child effect goes to the worker"
            (fun () ->
                installWorkerGlobal ()
                let def, calls = definition "c1"
                let results = ResizeArray<JS.Promise<int>>()

                render (ParentProbe(def, results.Add)) |> ignore

                expect(results.Count).toBe 1
                expect(calls.Posted.Count).toBe 1
                expect(calls.Handled.Value).toBe 0
            )

        test
            "a dispatch during the first render is posted after the effect"
            (fun () ->
                installWorkerGlobal ()
                let def, calls = definition "r1"
                let results = ResizeArray<JS.Promise<int>>()

                render (EarlyProbe(def, results.Add)) |> ignore

                expect(results.Count).toBe 1
                expect(calls.Constructed.Value).toBe 1
                expect(calls.Posted.Count).toBe 1
                expect(calls.Handled.Value).toBe 0
            )

        testAsync
            "a queued request for a replaced definition is never posted and never settles"
            (fun () -> promise {
                installWorkerGlobal ()
                let first, firstCalls = definition "q1"
                let second, secondCalls = definition "q2"
                let results = ResizeArray<JS.Promise<int>>()

                render (SwitchingProbe(first, second, results.Add)) |> ignore

                expect(firstCalls.Posted.Count).toBe 0
                expect(secondCalls.Posted.Count).toBe 0
                expect(firstCalls.Handled.Value + secondCalls.Handled.Value).toBe 0
                let! outcome = outcomeWithin results.[0] 50
                expect(outcome).toBe "pending"
            })

        testAsync
            "a queued request that is flushed and then unmounted does not reject"
            (fun () -> promise {
                installWorkerGlobal ()
                countUnhandledRejections ()
                let def, calls = definition "f1"
                let results = ResizeArray<JS.Promise<int>>()

                let rendered = render (EarlyProbe(def, results.Add))
                expect(calls.Posted.Count).toBe 1
                rendered.unmount ()
                let! outcome = outcomeWithin results.[0] 50
                do! wait 20
                expect(outcome).toBe "pending"
                expect(unhandledRejections ()).toBe 0
            })
    )

describe
    "React.useWebWorker under StrictMode"
    (fun () ->
        afterEach (fun () ->
            cleanup ()
            removeWorkerGlobal ()
        )

        testAsync
            "under StrictMode a dispatch from a mount effect is answered by the second worker"
            (fun () -> promise {
                installWorkerGlobal ()
                let def, calls = definition "sm1"
                let results = ResizeArray<JS.Promise<int>>()

                render (strictMode (MountProbe(def, results.Add))) |> ignore

                expect(calls.Constructed.Value).toBe 2
                expect(calls.Terminated.Value).toBe 1
                expect(calls.Posted.Count).toBe 2
                expect(results.Count).toBe 2
                let second: obj = calls.Posted.[1]
                calls.Answer (second?id) 46
                let! result = results.[1]
                expect(result).toBe 46
            })

        testAsync
            "under StrictMode the request of the first mount never settles"
            (fun () -> promise {
                installWorkerGlobal ()
                countUnhandledRejections ()
                let def, _ = definition "sm2"
                let results = ResizeArray<JS.Promise<int>>()

                render (strictMode (MountProbe(def, results.Add))) |> ignore

                let! outcome = outcomeWithin results.[0] 50
                do! wait 20
                expect(outcome).toBe "pending"
                expect(unhandledRejections ()).toBe 0
            })
    )
