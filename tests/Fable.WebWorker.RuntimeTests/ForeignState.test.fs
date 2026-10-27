module ForeignState.Tests

open Fable.Core
open Fable.Core.JsInterop
open Fable.WebWorker
open Vitest
open Stubs

[<Emit("JSON.stringify(Reflect.get(globalThis, Symbol.for('Fable.WebWorker')))")>]
let foreignState () : string = jsNative

describe
    "Fable.WebWorker runtime next to a copy with another protocol version"
    (fun () ->
        afterEach vi.restoreAllMocks

        testAsync
            "the copy keeps private state, installs no listener and logs one console error"
            (fun () -> promise {
                let error = silence "error"
                vi.resetModules ()
                let! _ = importRuntime ()
                Internal.registerHandler "f-1" (fun req -> Promise.lift req)
                expect(listenerCount ()).toBe 0
                expect(callCount error).toBe 1
                expect(contains error.mock.calls.[0].[0] "protocol version 2").toBe true
                expect(foreignState ()).toBe "{\"protocol\":2}"
            })
    )
