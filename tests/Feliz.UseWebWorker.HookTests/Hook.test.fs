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
    /// The 1-based number of the constructed worker that received each post, in post order.
    PostedTo: ResizeArray<int>
    /// How often the handler ran on the main thread.
    Handled: int ref
    /// Replies to the recorded request with this id, as the worker would. The arguments are the id and the
    /// result.
    Answer: int -> int -> unit
}

/// The last entry of a list that a probe fills once per render, such as the states or the run functions.
let latest (items: ResizeArray<'T>) = items.[items.Count - 1]

/// A one-line form of the state, so a test can assert it with one toBe.
let shown (state: WorkerResult<int> option) =
    match state with
    | None -> "none"
    | Some WorkerResult.Loading -> "loading"
    | Some(WorkerResult.Reloading previous) -> $"reloading {previous}"
    | Some(WorkerResult.Loaded res) -> $"loaded {res}"
    | Some(WorkerResult.Failed message) -> $"failed {message}"

/// The envelope a worker sends for a request it answered.
let okReply (id: obj) (res: int) : obj =
    createObj [
        "data"
        ==> createObj [
            "fableWebWorker" ==> Internal.protocolVersion
            "id" ==> id
            "kind" ==> "ok"
            "res" ==> res
        ]
    ]

/// A definition whose constructor is a function with a workerId property, as the compiler plugin
/// would emit it. The worker it returns only records the calls.
let definition (id: string) : WorkerDef<int, int> * Calls =
    let constructed = ref 0
    let terminated = ref 0
    let posted = ResizeArray<obj>()
    let postedTo = ResizeArray<int>()
    let handled = ref 0
    let worker = ref null

    let calls = {
        Constructed = constructed
        Terminated = terminated
        Posted = posted
        PostedTo = postedTo
        Handled = handled
        Answer =
            fun id res ->
                let onmessage: obj -> unit = worker.Value?onmessage

                onmessage (okReply id res)
    }

    let ctor () =
        constructed.Value <- constructed.Value + 1
        let number = constructed.Value

        worker.Value <-
            createObj [
                "postMessage"
                ==> (fun (m: obj) ->
                    posted.Add m
                    postedTo.Add number
                )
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

/// Hands the state and the run function of every render to the test.
[<ReactComponent>]
let ResultProbe
    (def: WorkerDef<int, int>, states: ResizeArray<WorkerResult<int> option>, runs: ResizeArray<int -> unit>)
    =
    let result, run = React.useWebWorkerResult def
    states.Add result
    runs.Add run
    Html.none

/// Runs one request from its own mount effect with an empty dependency array, which StrictMode runs twice.
[<ReactComponent>]
let ResultMountProbe (def: WorkerDef<int, int>, states: ResizeArray<WorkerResult<int> option>) =
    let result, run = React.useWebWorkerResult def
    React.useEffect ((fun () -> run 7), [||])
    states.Add result
    Html.none

/// Runs one request from a mount effect, once for the life of the component. StrictMode runs that
/// effect twice, so the second pass sends nothing and the cancelled first request is never replaced.
[<ReactComponent>]
let ResultOnceProbe (def: WorkerDef<int, int>, states: ResizeArray<WorkerResult<int> option>) =
    let result, run = React.useWebWorkerResult def
    let started = React.useRef false

    React.useEffect (
        (fun () ->
            if not started.current then
                started.current <- true
                run 9
        ),
        [||]
    )

    states.Add result
    Html.none

/// Runs one request during the first render, before any effect, then switches the definition with a
/// state update in the same render. React rerenders at once, so the passive effect only ever sees the
/// second definition and the request stays queued for the first one.
[<ReactComponent>]
let ResultSwitchProbe
    (first: WorkerDef<int, int>, second: WorkerDef<int, int>, states: ResizeArray<WorkerResult<int> option>)
    =
    let switched, setSwitched = React.useState false
    let started = React.useRef false
    let result, run = React.useWebWorkerResult (if switched then second else first)

    if not started.current then
        started.current <- true
        run 20
        setSwitched true

    states.Add result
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

        test
            "a request sent through a replaced dispatch function is never posted, even if its definition comes back"
            (fun () ->
                installWorkerGlobal ()
                let a, aCalls = definition "g1a"
                let b, _ = definition "g1b"
                let dispatches = ResizeArray<int -> JS.Promise<int>>()

                let rendered = render (Probe(a, dispatches.Add))
                let replaced = latest dispatches
                act (fun () -> rendered.rerender (Probe(b, dispatches.Add)))

                replaced 5 |> ignore

                act (fun () -> rendered.rerender (Probe(a, dispatches.Add)))

                expect(aCalls.Constructed.Value).toBe 2
                expect(aCalls.Posted.Count).toBe 0
                expect(aCalls.Handled.Value).toBe 0
            )

        test
            "a dispatch function kept across a switch to another definition and back posts to the new worker"
            (fun () ->
                installWorkerGlobal ()
                let a, aCalls = definition "g2a"
                let b, _ = definition "g2b"
                let dispatches = ResizeArray<int -> JS.Promise<int>>()

                let rendered = render (Probe(a, dispatches.Add))
                let kept = latest dispatches
                act (fun () -> rendered.rerender (Probe(b, dispatches.Add)))
                act (fun () -> rendered.rerender (Probe(a, dispatches.Add)))

                kept 5 |> ignore

                expect(aCalls.Constructed.Value).toBe 2
                expect(aCalls.Posted.Count).toBe 1
                expect(aCalls.PostedTo.[0]).toBe 2
            )
    )

describe
    "React.useWebWorkerResult"
    (fun () ->
        afterEach (fun () ->
            cleanup ()
            removeWorkerGlobal ()
        )

        test
            "the state is none before the first run"
            (fun () ->
                installWorkerGlobal ()
                let def, calls = definition "ra1"
                let states = ResizeArray<WorkerResult<int> option>()
                let runs = ResizeArray<int -> unit>()

                render (ResultProbe(def, states, runs)) |> ignore

                expect(shown (latest states)).toBe "none"
                expect(calls.Posted.Count).toBe 0
            )

        testAsync
            "a run gives loading and then the loaded result"
            (fun () -> promise {
                installWorkerGlobal ()
                let def, calls = definition "ra2"
                let states = ResizeArray<WorkerResult<int> option>()
                let runs = ResizeArray<int -> unit>()

                render (ResultProbe(def, states, runs)) |> ignore

                act (fun () -> (latest runs) 5)
                expect(shown (latest states)).toBe "loading"
                expect(calls.Posted.Count).toBe 1

                let first: obj = calls.Posted.[0]

                do!
                    actAsync (fun () -> promise {
                        calls.Answer (first?id) 10
                        do! wait 0
                    })

                expect(shown (latest states)).toBe "loaded 10"
            })

        testAsync
            "a second run gives reloading of the last result and then the new result"
            (fun () -> promise {
                installWorkerGlobal ()
                let def, calls = definition "ra3"
                let states = ResizeArray<WorkerResult<int> option>()
                let runs = ResizeArray<int -> unit>()

                render (ResultProbe(def, states, runs)) |> ignore

                act (fun () -> (latest runs) 5)
                let first: obj = calls.Posted.[0]

                do!
                    actAsync (fun () -> promise {
                        calls.Answer (first?id) 10
                        do! wait 0
                    })

                expect(shown (latest states)).toBe "loaded 10"

                act (fun () -> (latest runs) 7)
                expect(shown (latest states)).toBe "reloading 10"
                expect(calls.Posted.Count).toBe 2
                let second: obj = calls.Posted.[1]

                do!
                    actAsync (fun () -> promise {
                        calls.Answer (second?id) 14
                        do! wait 0
                    })

                expect(shown (latest states)).toBe "loaded 14"
            })

        testAsync
            "a rejecting handler gives failed and the next run gives loading, not reloading"
            (fun () -> promise {
                removeWorkerGlobal ()
                let reject (_: int) : JS.Promise<int> = Promise.reject (exn "boom")
                let def = Internal.defineWith None reject
                let states = ResizeArray<WorkerResult<int> option>()
                let runs = ResizeArray<int -> unit>()

                render (ResultProbe(def, states, runs)) |> ignore

                do!
                    actAsync (fun () -> promise {
                        (latest runs) 1
                        do! wait 0
                    })

                expect(shown (latest states)).toBe "failed boom"

                act (fun () -> (latest runs) 2)
                expect(shown (latest states)).toBe "loading"
            })

        test
            "run keeps its identity across rerenders with the same definition"
            (fun () ->
                installWorkerGlobal ()
                let def, calls = definition "ra5"
                let states = ResizeArray<WorkerResult<int> option>()
                let runs = ResizeArray<int -> unit>()

                let rendered = render (ResultProbe(def, states, runs))
                rendered.rerender (ResultProbe(def, states, runs))
                expect(runs.Count >= 2).toBe true
                expect(LanguagePrimitives.PhysicalEquality runs.[0] runs.[runs.Count - 1]).toBe true
                expect(calls.Constructed.Value).toBe 1
            )

        testAsync
            "a burst of runs posts one request and then the newest one"
            (fun () -> promise {
                installWorkerGlobal ()
                let def, calls = definition "ra8"
                let states = ResizeArray<WorkerResult<int> option>()
                let runs = ResizeArray<int -> unit>()

                render (ResultProbe(def, states, runs)) |> ignore

                act (fun () ->
                    (latest runs) 1
                    (latest runs) 2
                    (latest runs) 3
                )

                expect(calls.Posted.Count).toBe 1
                let first: obj = calls.Posted.[0]
                expect(first?req).toBe 1

                do!
                    actAsync (fun () -> promise {
                        calls.Answer (first?id) 10
                        do! wait 0
                    })

                // Request 3 replaced request 2 in the waiting slot.
                expect(calls.Posted.Count).toBe 2
                let second: obj = calls.Posted.[1]
                expect(second?req).toBe 3
                // latestOnly does not report the outcome of a request that had another waiting behind it.
                expect(shown (latest states)).toBe "loading"

                do!
                    actAsync (fun () -> promise {
                        calls.Answer (second?id) 30
                        do! wait 0
                    })

                expect(shown (latest states)).toBe "loaded 30"
            })

        testAsync
            "a stale main-thread result from the replaced definition does not overwrite the new state"
            (fun () -> promise {
                removeWorkerGlobal ()
                let release: (int -> unit) ref = ref ignore

                let slow (_: int) : JS.Promise<int> =
                    Promise.create (fun resolve _ -> release.Value <- resolve)

                let first = Internal.defineWith None slow
                let second = Internal.defineWith None (fun (x: int) -> Promise.lift (x + 1000))
                let states = ResizeArray<WorkerResult<int> option>()
                let runs = ResizeArray<int -> unit>()

                let rendered = render (ResultProbe(first, states, runs))
                act (fun () -> (latest runs) 1)
                expect(shown (latest states)).toBe "loading"

                // The rerender terminates the first client, but its handler already runs and is not
                // cancelled.
                rendered.rerender (ResultProbe(second, states, runs))
                act (fun () -> (latest runs) 2)

                do! actAsync (fun () -> promise { do! wait 0 })

                expect(shown (latest states)).toBe "loaded 1002"

                // The stale outcome arrives as Ok, so isTerminated is false and the per-sender active flag
                // is the only thing that suppresses it.
                do!
                    actAsync (fun () -> promise {
                        release.Value 99
                        do! wait 0
                    })

                expect(shown (latest states)).toBe "loaded 1002"
            })

        testAsync
            "a request queued for a definition that was replaced leaves the state at none"
            (fun () -> promise {
                installWorkerGlobal ()
                countUnhandledRejections ()
                let first, firstCalls = definition "ra7a"
                let second, secondCalls = definition "ra7b"
                let states = ResizeArray<WorkerResult<int> option>()

                render (ResultSwitchProbe(first, second, states)) |> ignore

                expect(firstCalls.Constructed.Value).toBe 0
                expect(secondCalls.Constructed.Value).toBe 1
                expect(firstCalls.Posted.Count).toBe 0
                expect(secondCalls.Posted.Count).toBe 0
                // The run went through the sender of the first definition. The hook replaced that sender,
                // so the Loading it wrote does not show.
                expect(shown (latest states)).toBe "none"
                do! wait 20
                // The core rejects that queued entry with the termination error and the result hook
                // ignores it, so the state never becomes "failed".
                expect(shown (latest states)).toBe "none"
                expect(unhandledRejections ()).toBe 0
            })

        testAsync
            "a definition changed while a request runs returns the state to the last loaded value"
            (fun () -> promise {
                installWorkerGlobal ()
                let first, firstCalls = definition "ra9a"
                let second, secondCalls = definition "ra9b"
                let states = ResizeArray<WorkerResult<int> option>()
                let runs = ResizeArray<int -> unit>()

                let rendered = render (ResultProbe(first, states, runs))
                act (fun () -> (latest runs) 5)
                let request: obj = firstCalls.Posted.[0]

                do!
                    actAsync (fun () -> promise {
                        firstCalls.Answer (request?id) 10
                        do! wait 0
                    })

                expect(shown (latest states)).toBe "loaded 10"

                act (fun () -> (latest runs) 7)
                expect(shown (latest states)).toBe "reloading 10"

                rendered.rerender (ResultProbe(second, states, runs))
                do! actAsync (fun () -> promise { do! wait 0 })

                expect(shown (latest states)).toBe "loaded 10"
                expect(secondCalls.Posted.Count).toBe 0
            })

        testAsync
            "the result keeps its identity across renders after a definition change during a request"
            (fun () -> promise {
                installWorkerGlobal ()
                let first, firstCalls = definition "ra11a"
                let second, _ = definition "ra11b"
                let states = ResizeArray<WorkerResult<int> option>()
                let runs = ResizeArray<int -> unit>()

                let rendered = render (ResultProbe(first, states, runs))
                act (fun () -> (latest runs) 5)
                let request: obj = firstCalls.Posted.[0]

                do!
                    actAsync (fun () -> promise {
                        firstCalls.Answer (request?id) 10
                        do! wait 0
                    })

                expect(shown (latest states)).toBe "loaded 10"

                act (fun () -> (latest runs) 7)
                rendered.rerender (ResultProbe(second, states, runs))
                do! actAsync (fun () -> promise { do! wait 0 })
                rendered.rerender (ResultProbe(second, states, runs))

                expect(shown (latest states)).toBe "loaded 10"
                expect(LanguagePrimitives.PhysicalEquality (latest states) states.[states.Count - 2]).toBe true
            })

        testAsync
            "a run function kept from a replaced definition does not show a request in progress"
            (fun () -> promise {
                installWorkerGlobal ()
                let first, firstCalls = definition "ra10a"
                let second, secondCalls = definition "ra10b"
                let states = ResizeArray<WorkerResult<int> option>()
                let runs = ResizeArray<int -> unit>()

                let rendered = render (ResultProbe(first, states, runs))
                let kept = latest runs
                rendered.rerender (ResultProbe(second, states, runs))
                act (fun () -> (latest runs) 5)
                let request: obj = secondCalls.Posted.[0]

                do!
                    actAsync (fun () -> promise {
                        secondCalls.Answer (request?id) 10
                        do! wait 0
                    })

                expect(shown (latest states)).toBe "loaded 10"

                do!
                    actAsync (fun () -> promise {
                        kept 7
                        do! wait 0
                    })

                expect(shown (latest states)).toBe "loaded 10"
                expect(firstCalls.Posted.Count).toBe 0
                expect(secondCalls.Posted.Count).toBe 1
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

        testAsync
            "under StrictMode a run from a mount effect reaches a loaded state"
            (fun () -> promise {
                installWorkerGlobal ()
                countUnhandledRejections ()
                let def, calls = definition "sm3"
                let states = ResizeArray<WorkerResult<int> option>()

                render (strictMode (ResultMountProbe(def, states))) |> ignore

                expect(calls.Constructed.Value).toBe 2
                expect(calls.Terminated.Value).toBe 1
                // latestOnly posts the request of the second mount once the cancelled first one has settled.
                do! wait 0
                expect(calls.Posted.Count).toBe 2
                expect(calls.PostedTo.[0]).toBe 1
                expect(calls.PostedTo.[1]).toBe 2
                let second: obj = calls.Posted.[1]

                do!
                    actAsync (fun () -> promise {
                        calls.Answer (second?id) 14
                        do! wait 0
                    })

                expect(shown (latest states)).toBe "loaded 14"
                expect(unhandledRejections ()).toBe 0
            })

        testAsync
            "under StrictMode a guarded single run stays loading and does not fail"
            (fun () -> promise {
                installWorkerGlobal ()
                countUnhandledRejections ()
                let def, calls = definition "sm4"
                let states = ResizeArray<WorkerResult<int> option>()

                render (strictMode (ResultOnceProbe(def, states))) |> ignore

                expect(calls.Constructed.Value).toBe 2
                expect(calls.Terminated.Value).toBe 1
                expect(calls.Posted.Count).toBe 1
                expect(shown (latest states)).toBe "loading"
                do! wait 20
                // The first mount's client is terminated and nothing is waiting in the coalescer, so the
                // termination error does reach onSettled. Only the terminated arm keeps it out of the
                // state, which must never become "failed".
                expect(shown (latest states)).toBe "loading"
                expect(unhandledRejections ()).toBe 0
            })
    )
