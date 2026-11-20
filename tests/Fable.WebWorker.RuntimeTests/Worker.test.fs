module Worker.Tests

open Fable.Core
open Fable.Core.JsInterop
open Fable.WebWorker
open Vitest
open Stubs

let request (version: int) (id: int) (target: string) (req: obj) : obj =
    createObj [
        "fableWebWorker" ==> version
        "id" ==> id
        "target" ==> target
        "req" ==> req
    ]

let addOne (req: obj) : JS.Promise<obj> = Promise.lift (box (unbox<int> req + 1))

describe
    "Fable.WebWorker runtime in a worker"
    (fun () ->
        beforeEach reset
        afterEach vi.restoreAllMocks

        test
            "the listener is installed once at import"
            (fun () ->
                expect(listenerCount ()).toBe 1
                expect(listenerType ()).toBe "message"
            )

        testAsync
            "a request is answered by the handler registered under its target"
            (fun () -> promise {
                Internal.registerHandler "w-add" addOne
                Internal.registerHandler "w-double" (fun req -> Promise.lift (box (unbox<int> req * 2)))
                send (request 1 1 "w-add" (box 10))
                send (request 1 2 "w-double" (box 10))
                do! ticks ()
                let replies = messages ()
                expect(replies.Length).toBe 2
                expect(replies.[0]?id).toBe 1
                expect(replies.[0]?kind).toBe "ok"
                expect(replies.[0]?res).toBe 11
                expect(replies.[1]?id).toBe 2
                expect(replies.[1]?kind).toBe "ok"
                expect(replies.[1]?res).toBe 20
            })

        testAsync
            "an unknown target gets noHandler"
            (fun () -> promise {
                Internal.registerHandler "w-known" addOne
                send (request 1 3 "w-unknown" (box 1))
                do! ticks ()
                let replies = messages ()
                expect(replies.Length).toBe 1
                expect(replies.[0]?id).toBe 3
                expect(replies.[0]?kind).toBe "noHandler"
                expect(replies.[0]?fableWebWorker).toBe 1
            })

        testAsync
            "a second registration under an existing id makes every later request ambiguous"
            (fun () -> promise {
                Internal.registerHandler "w-dup" addOne
                Internal.registerHandler "w-other" addOne
                Internal.registerHandler "w-dup" addOne
                send (request 1 4 "w-other" (box 1))
                send (request 1 5 "w-missing" (box 1))
                do! ticks ()
                let replies = messages ()
                expect(replies.Length).toBe 2
                expect(replies.[0]?kind).toBe "ambiguous"
                expect(replies.[1]?kind).toBe "ambiguous"
            })

        testAsync
            "a handler result that finishes after a second registration is posted as ambiguous"
            (fun () -> promise {
                let release = ref (fun () -> ())

                Internal.registerHandler
                    "w-slow"
                    (fun _ -> Promise.create (fun resolve _ -> release.Value <- fun () -> resolve (box 1)))

                send (request 1 6 "w-slow" (box 1))
                do! ticks ()
                expect((messages ()).Length).toBe 0
                Internal.registerHandler "w-slow" addOne
                release.Value()
                do! ticks ()
                let replies = messages ()
                expect(replies.Length).toBe 1
                expect(replies.[0]?id).toBe 6
                expect(replies.[0]?kind).toBe "ambiguous"
            })

        testAsync
            "an ok reply that cannot be posted is followed by an error reply with the message"
            (fun () -> promise {
                Internal.registerHandler "w-clone" addOne
                failPosts 1
                send (request 1 7 "w-clone" (box 1))
                do! ticks ()
                let replies = messages ()
                expect(replies.Length).toBe 1
                expect(replies.[0]?id).toBe 7
                expect(replies.[0]?kind).toBe "error"
                expect(replies.[0]?error).toBe "post failed"
            })

        testAsync
            "a request with another protocol version gets a noHandler reply that echoes the version"
            (fun () -> promise {
                let error = silence "error"
                Internal.registerHandler "w-version" addOne
                send (request 2 8 "w-version" (box 1))
                do! ticks ()
                let replies = messages ()
                expect(replies.Length).toBe 1
                expect(replies.[0]?fableWebWorker).toBe 2
                expect(replies.[0]?id).toBe 8
                expect(replies.[0]?kind).toBe "noHandler"
                expect(callCount error).toBe 1
            })

        testAsync
            "a tagged request without an id is ignored with a console error"
            (fun () -> promise {
                let error = silence "error"
                Internal.registerHandler "w-noid" addOne

                send (
                    createObj [
                        "fableWebWorker" ==> 1
                        "target" ==> "w-noid"
                        "req" ==> 1
                    ]
                )

                do! ticks ()
                expect((messages ()).Length).toBe 0
                expect(callCount error).toBe 1
            })

        testAsync
            "untagged messages are ignored"
            (fun () -> promise {
                let error = silence "error"
                Internal.registerHandler "w-untagged" addOne

                for data in
                    [
                        null
                        box "text"
                        box 5
                        createObj [ "id" ==> 1; "target" ==> "w-untagged"; "req" ==> 1 ]
                    ] do
                    send data

                send (createObj [])
                do! ticks ()
                expect((messages ()).Length).toBe 0
                expect(callCount error).toBe 0
            })

        testAsync
            "a marked result posts its transfer list and an unmarked one posts an empty list"
            (fun () -> promise {
                let buffer: obj = createObj []
                let list: obj[] = [| buffer |]

                Internal.registerHandler
                    "w-moved"
                    (fun _ -> Promise.lift (WebWorker.transfer (createObj [ "data" ==> buffer ], list)))

                Internal.registerHandler "w-copied" (fun _ -> Promise.lift (createObj []))
                send (request 1 20 "w-moved" (box 1))
                send (request 1 21 "w-copied" (box 1))
                do! ticks ()
                let lists = transfers ()
                expect(lists.Length).toBe 2
                expect(lists.[0].[0]).toBe buffer
                expect(lists.[0].Length).toBe 1
                expect(lists.[1].Length).toBe 0
            })

        testAsync
            "importing a second copy of the runtime module adds no listener"
            (fun () -> promise {
                vi.resetModules ()
                let! _ = importRuntime ()
                expect(listenerCount ()).toBe 1
            })
    )
