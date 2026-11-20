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
}

/// A definition whose constructor is a function with a workerId property, as the compiler plugin
/// would emit it. The worker it returns only records the calls.
let definition (id: string) : WorkerDef<int, int> * Calls =
    let calls = {
        Constructed = ref 0
        Terminated = ref 0
    }

    let ctor () =
        calls.Constructed.Value <- calls.Constructed.Value + 1

        unbox<WorkerInstance>(
            createObj [
                "postMessage" ==> (fun (_: obj) -> ())
                "terminate" ==> (fun () -> calls.Terminated.Value <- calls.Terminated.Value + 1)
                "onmessage" ==> null
                "onerror" ==> null
            ]
        )

    let boxed = box ctor
    boxed?workerId <- id
    WebWorker.define ((fun (x: int) -> Promise.lift (x * 2)), unbox<unit -> WorkerInstance> boxed), calls

/// Hands the dispatch function of every render to the test.
[<ReactComponent>]
let Probe (def: WorkerDef<int, int>, capture: (int -> JS.Promise<int>) -> unit) =
    let _, dispatch = React.useWebWorker def
    capture dispatch
    Html.none

/// Calls dispatch during the first render, before any effect has run, and hands the promise to the test.
[<ReactComponent>]
let EarlyProbe (def: WorkerDef<int, int>, capture: JS.Promise<int> -> unit) =
    let started = React.useRef false
    let _, dispatch = React.useWebWorker def

    if not started.current then
        started.current <- true
        capture (dispatch 20)

    Html.none

/// Calls dispatch from a layout effect that runs again whenever dispatch changes. The layout effect of a
/// rerender runs before the passive effect cleanup of the previous definition.
[<ReactComponent>]
let LayoutProbe (def: WorkerDef<int, int>, capture: JS.Promise<int> -> unit) =
    let _, dispatch = React.useWebWorker def
    React.useLayoutEffect ((fun () -> capture (dispatch 21)), [| box dispatch |])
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
            "a dispatch from a layout effect after the definition changed runs on the main thread"
            (fun () -> promise {
                installWorkerGlobal ()
                let first, firstCalls = definition "e1"
                let second, secondCalls = definition "e2"
                let results = ResizeArray<JS.Promise<int>>()

                let rendered = render (LayoutProbe(first, results.Add))
                rendered.rerender (LayoutProbe(second, results.Add))

                expect(results.Count).toBe 2
                let! result = results.[1]
                expect(result).toBe 42
                expect(firstCalls.Constructed.Value).toBe 1
                expect(firstCalls.Terminated.Value).toBe 1
                expect(secondCalls.Constructed.Value).toBe 1
                expect(secondCalls.Terminated.Value).toBe 0
            })
    )
