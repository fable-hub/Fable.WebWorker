module Runtime.Tests

open Fable.Core
open Fable.Core.JsInterop
open Fable.WebWorker
open Vitest

[<Emit("globalThis.Worker = class {}")>]
let installFakeWorkerGlobal () : unit = jsNative

[<Emit("delete globalThis.Worker")>]
let removeFakeWorkerGlobal () : unit = jsNative

[<Emit("({ toString() { throw new Error('no text') } })")>]
let unprintable () : obj = jsNative

[<Emit("new Error($0)")>]
let newError (message: string) : obj = jsNative

[<Emit("(Object.getPrototypeOf($0) === Object.prototype)")>]
let hasPlainPrototype (x: obj) : bool = jsNative

[<Emit("($0 === $1)")>]
let same (a: obj) (b: obj) : bool = jsNative

[<Emit("($0 === undefined)")>]
let isUndefined (x: obj) : bool = jsNative

[<Emit("($0.constructor === Error)")>]
let isPlainError (x: obj) : bool = jsNative

[<Emit("(() => { class Custom extends Error { constructor(m) { super(m); this.name = 'Custom'; this.extra = 42 } } return new Custom($0) })()")>]
let customError (message: string) : exn = jsNative

[<Emit("new DOMException($0, 'AbortError')")>]
let abortError (message: string) : exn = jsNative

[<Emit("(() => { throw $0 })()")>]
let throwValue (x: obj) : 'a = jsNative

[<Emit("undefined")>]
let undefinedValue () : obj = jsNative

[<Emit("new Uint8Array($0)")>]
let newBytes (length: int) : obj = jsNative

[<Emit("$0.buffer")>]
let bufferOf (bytes: obj) : obj = jsNative

/// Moves the buffer to a clone, which leaves the original buffer detached and empty.
[<Emit("(structuredClone($0, { transfer: [$0] }), $0)")>]
let detach (buffer: obj) : obj = jsNative

[<Emit("(() => { try { $0(); return false } catch { return true } })()")>]
let throws (f: unit -> unit) : bool = jsNative

/// The value a promise rejects with, or null when it resolves.
let rejection (p: JS.Promise<'a>) : JS.Promise<obj> =
    p |> Promise.map (fun _ -> null) |> Promise.catch (fun e -> box e)

/// A function that carries the properties the compiler plugin puts on a constructor.
let tagged (id: string) (file: string) (moduleUrl: string) (dev: bool) (created: int ref) : unit -> WorkerInstance =
    let ctor () =
        created.Value <- created.Value + 1

        unbox<WorkerInstance>(
            createObj [
                "terminate" ==> (fun () -> ())
                "postMessage" ==> (fun (_: obj) -> ())
            ]
        )

    let boxed = box ctor
    boxed?workerId <- id
    boxed?file <- file
    boxed?moduleUrl <- moduleUrl
    boxed?dev <- dev
    ctor

type Fake = {
    Worker: obj
    Posted: ResizeArray<obj>
    Transfers: ResizeArray<obj>
    Terminated: int ref
}

/// A plain object that records what the client does with it.
let fake (post: obj -> unit) : Fake =
    let posted = ResizeArray<obj>()
    let transfers = ResizeArray<obj>()
    let terminated = ref 0

    let w =
        createObj [
            "postMessage"
            ==> (fun (m: obj) (t: obj) ->
                post m
                posted.Add m
                transfers.Add t
            )
            "terminate" ==> (fun () -> terminated.Value <- terminated.Value + 1)
            "onmessage" ==> null
            "onerror" ==> null
        ]

    {
        Worker = w
        Posted = posted
        Transfers = transfers
        Terminated = terminated
    }

let withFake (id: string) (handle: int -> JS.Promise<int>) (f: Fake) =
    let boxed = box (fun () -> unbox<WorkerInstance> f.Worker)
    boxed?workerId <- id
    Internal.defineWith (Some(unbox<unit -> WorkerInstance> boxed)) handle

let deliver (f: Fake) (message: obj) : unit =
    let onmessage: obj -> unit = f.Worker?onmessage
    onmessage (createObj [ "data" ==> message ])

let reply (version: int) (id: int) (kind: string) (res: obj) : obj =
    createObj [
        "fableWebWorker" ==> version
        "id" ==> id
        "kind" ==> kind
        "res" ==> res
    ]

let counted (calls: int ref) (f: int -> int) : int -> JS.Promise<int> =
    fun x ->
        calls.Value <- calls.Value + 1
        Promise.lift (f x)

/// A dispatch function that waits for the test to settle each call.
type Manual = {
    Dispatch: int -> JS.Promise<int>
    Seen: ResizeArray<int>
    Resolvers: ResizeArray<int -> unit>
    Rejecters: ResizeArray<exn -> unit>
}

let manual () : Manual =
    let seen = ResizeArray<int>()
    let resolvers = ResizeArray<int -> unit>()
    let rejecters = ResizeArray<exn -> unit>()

    let dispatch (req: int) =
        seen.Add req

        Promise.create (fun resolve reject ->
            resolvers.Add resolve
            rejecters.Add reject
        )

    {
        Dispatch = dispatch
        Seen = seen
        Resolvers = resolvers
        Rejecters = rejecters
    }

/// Lets the promise callbacks that are already queued run.
let flush () : JS.Promise<unit> =
    Promise.create (fun resolve _ -> JS.setTimeout resolve 0 |> ignore)

describe
    "Fable.WebWorker runtime"
    (fun () ->
        afterEach (fun () ->
            removeFakeWorkerGlobal ()
            vi.restoreAllMocks ()
        )

        test
            "defineWith None warns once and has no constructor or id"
            (fun () ->
                let warn = silence "warn"
                let def = Internal.defineWith None (fun (x: int) -> Promise.lift x)
                let calls = callCount warn
                expect(calls).toBe 1
                expect(def.Ctor.IsNone).toBe true
                expect(def.Id).toBe ""
            )

        testAsync
            "start without a constructor runs the handler on the main thread"
            (fun () -> promise {
                let warn = silence "warn"

                let client =
                    WebWorker.start (Internal.defineWith None (fun (x: int) -> Promise.lift (x * 2)))

                let! result = client.Dispatch 21
                expect(client.InWorker()).toBe false
                expect(result).toBe 42
            })

        testAsync
            "a handler that throws gives a rejected promise"
            (fun () ->
                let warn = silence "warn"

                let client =
                    WebWorker.start (Internal.defineWith None (fun (_: int) -> failwith "boom"))

                expect(client.Dispatch 1).rejects.toThrow "boom"
            )

        testAsync
            "a handler that returns a plain value still resolves"
            (fun () -> promise {
                let warn = silence "warn"
                let plain (x: int) : JS.Promise<int> = unbox (box (x + 1))
                let client = WebWorker.start (Internal.defineWith None plain)
                let! result = client.Dispatch 1
                expect(result).toBe 2
            })

        test
            "the page check rejects two definitions of one ID from one module"
            (fun () ->
                installFakeWorkerGlobal ()
                let error = silence "error"
                let created = ref 0
                let url = "http://x/a.js"

                let first =
                    Internal.defineWith
                        (Some(tagged "dup-1" "a.js" url false created))
                        (fun (x: int) -> Promise.lift x)

                Internal.defineWith (Some(tagged "dup-1" "a.js" url false created)) (fun (x: int) -> Promise.lift x)
                |> ignore

                let client = WebWorker.start first
                let errors = callCount error
                expect(errors).toBe 1
                expect(client.InWorker()).toBe false
                expect(created.Value).toBe 0
            )

        test
            "the page check accepts the same module path with another query"
            (fun () ->
                installFakeWorkerGlobal ()
                let created = ref 0

                Internal.defineWith
                    (Some(tagged "hmr-1" "a.js" "http://x/a.js?t=1" false created))
                    (fun (x: int) -> Promise.lift x)
                |> ignore

                let second =
                    Internal.defineWith
                        (Some(tagged "hmr-1" "a.js" "http://x/a.js?t=2" false created))
                        (fun (x: int) -> Promise.lift x)

                let client = WebWorker.start second
                expect(created.Value).toBe 1
                expect(client.InWorker()).toBe true
            )

        test
            "the inlining check applies only in dev mode"
            (fun () ->
                installFakeWorkerGlobal ()
                let error = silence "error"
                let created = ref 0
                let url = "http://x/src/Caller.js?t=1"

                let inlined =
                    Internal.defineWith
                        (Some(tagged "inl-1" "Helper.js" url true created))
                        (fun (x: int) -> Promise.lift x)

                let production =
                    Internal.defineWith
                        (Some(tagged "inl-2" "Helper.js" url false created))
                        (fun (x: int) -> Promise.lift x)

                let devClient = WebWorker.start inlined
                let errors = callCount error
                let devCreated = created.Value
                let prodClient = WebWorker.start production
                expect(errors).toBe 1
                expect(devCreated).toBe 0
                expect(devClient.InWorker()).toBe false
                expect(created.Value).toBe 1
                expect(prodClient.InWorker()).toBe true
            )

        test
            "messageOf describes errors, strings, numbers and unprintable values"
            (fun () ->
                expect(Internal.messageOf (newError "bad")).toBe "bad"
                expect(Internal.messageOf (box "text")).toBe "text"
                expect(Internal.messageOf (box 5)).toBe "5"
                expect(Internal.messageOf (unprintable ())).toBe "<unprintable error>"
            )

        test
            "errorMessage gives the message of an Error"
            (fun () -> expect(WebWorker.errorMessage (unbox<exn>(newError "bad"))).toBe "bad")

        test
            "errorMessage gives the message of a value that has a string message without being an Error"
            (fun () -> expect(WebWorker.errorMessage (unbox<exn>(createObj [ "message" ==> "plain" ]))).toBe "plain")

        test
            "errorMessage gives the text of a value that is not an Error"
            (fun () -> expect(WebWorker.errorMessage (unbox<exn>(box 5))).toBe "5")

        test
            "errorMessage does not throw for a value that cannot be printed"
            (fun () -> expect(WebWorker.errorMessage (unbox<exn>(unprintable ()))).toBe "<unprintable error>")

        testAsync
            "a noHandler reply moves all pending requests to the main thread"
            (fun () -> promise {
                installFakeWorkerGlobal ()
                let error = silence "error"
                let calls = ref 0
                let f = fake ignore
                let client = WebWorker.start (withFake "fb-1" (counted calls (fun x -> x * 10)) f)
                let first = client.Dispatch 1
                let second = client.Dispatch 2
                let onmessage: obj -> unit = f.Worker?onmessage
                let send (m: obj) = onmessage (createObj [ "data" ==> m ])
                send (reply 1 0 "noHandler" null)
                let! a = first
                let! b = second
                send (reply 1 1 "ok" (box 99))
                let! c = second
                expect(a).toBe 10
                expect(b).toBe 20
                expect(c).toBe 20
                expect(calls.Value).toBe 2
                expect(f.Terminated.Value).toBe 1
                expect(client.InWorker()).toBe false
            })

        testAsync
            "a failing postMessage rejects the request and a later fallback skips it"
            (fun () -> promise {
                installFakeWorkerGlobal ()
                let error = silence "error"
                let calls = ref 0
                let f = fake (fun _ -> failwith "clone failed")
                let client = WebWorker.start (withFake "pm-1" (counted calls id) f)
                do! expect(client.Dispatch 1).rejects.toThrow "clone failed"
                let onerror: obj -> unit = f.Worker?onerror
                onerror (createObj [ "message" ==> "late" ])
                expect(calls.Value).toBe 0
                expect(client.InWorker()).toBe false
            })

        testAsync
            "untagged replies are ignored and another protocol version falls back"
            (fun () -> promise {
                installFakeWorkerGlobal ()
                let error = silence "error"
                let calls = ref 0
                let f = fake ignore
                let client = WebWorker.start (withFake "tag-1" (counted calls (fun x -> x + 1)) f)
                let first = client.Dispatch 1
                deliver f (createObj [ "id" ==> 0; "kind" ==> "ok"; "res" ==> 500 ])
                expect(client.InWorker()).toBe true
                deliver f (reply 1 0 "ok" (box 7))
                let! a = first
                let second = client.Dispatch 2
                deliver f (reply 2 1 "ok" (box 0))
                let! b = second
                expect(a).toBe 7
                expect(b).toBe 3
                expect(calls.Value).toBe 1
                expect(client.InWorker()).toBe false
            })

        testAsync
            "an error reply rejects the request with the message"
            (fun () -> promise {
                installFakeWorkerGlobal ()
                let f = fake ignore
                let client = WebWorker.start (withFake "er-1" (fun x -> Promise.lift x) f)
                let request = client.Dispatch 1

                deliver
                    f
                    (createObj [
                        "fableWebWorker" ==> 1
                        "id" ==> 0
                        "kind" ==> "error"
                        "error" ==> "handler failed"
                    ])

                do! expect(request).rejects.toThrow "handler failed"
                expect(client.InWorker()).toBe true
            })

        testAsync
            "an ambiguous reply moves the pending requests to the main thread"
            (fun () -> promise {
                installFakeWorkerGlobal ()
                let error = silence "error"
                let calls = ref 0
                let f = fake ignore
                let client = WebWorker.start (withFake "am-1" (counted calls (fun x -> x + 1)) f)
                let request = client.Dispatch 1
                deliver f (reply 1 0 "ambiguous" null)
                let! result = request
                expect(result).toBe 2
                expect(callCount error).toBe 1
                expect(f.Terminated.Value).toBe 1
                expect(client.InWorker()).toBe false
            })

        testAsync
            "onerror moves the pending requests to the main thread"
            (fun () -> promise {
                installFakeWorkerGlobal ()
                let error = silence "error"
                let prevented = ref 0
                let f = fake ignore
                let client = WebWorker.start (withFake "oe-1" (fun x -> Promise.lift (x + 1)) f)
                let request = client.Dispatch 1
                let onerror: obj -> unit = f.Worker?onerror

                onerror (
                    createObj [
                        "message" ==> "script failed"
                        "preventDefault" ==> (fun () -> prevented.Value <- prevented.Value + 1)
                    ]
                )

                let! result = request
                expect(result).toBe 2
                expect(prevented.Value).toBe 1
                expect(callCount error).toBe 1
                expect(contains error.mock.calls.[0].[0] "script failed").toBe true
                expect(f.Terminated.Value).toBe 1
                expect(client.InWorker()).toBe false
            })

        testAsync
            "onmessageerror moves the pending requests to the main thread"
            (fun () -> promise {
                installFakeWorkerGlobal ()
                let error = silence "error"
                let f = fake ignore
                let client = WebWorker.start (withFake "me-1" (fun x -> Promise.lift (x + 1)) f)
                let request = client.Dispatch 1
                let onmessageerror: obj -> unit = f.Worker?onmessageerror
                onmessageerror (createObj [])
                let! result = request
                expect(result).toBe 2
                expect(callCount error).toBe 1
                expect(f.Terminated.Value).toBe 1
                expect(client.InWorker()).toBe false
            })

        testAsync
            "a constructor that throws gives a main-thread client and a console error"
            (fun () -> promise {
                installFakeWorkerGlobal ()
                let error = silence "error"
                let calls = ref 0
                let boxed = box (fun () -> failwith "no worker")
                boxed?workerId <- "ct-1"

                let def =
                    Internal.defineWith (Some(unbox<unit -> WorkerInstance> boxed)) (counted calls (fun x -> x + 1))

                let client = WebWorker.start def
                let! result = client.Dispatch 1
                expect(result).toBe 2
                expect(callCount error).toBe 1
                expect(contains error.mock.calls.[0].[0] "no worker").toBe true
                expect(client.InWorker()).toBe false
                expect(calls.Value).toBe 1
            })

        testAsync
            "Terminate rejects the pending requests and every later request"
            (fun () -> promise {
                installFakeWorkerGlobal ()
                let calls = ref 0
                let f = fake ignore
                let client = WebWorker.start (withFake "tm-1" (counted calls (fun x -> x + 1)) f)
                let first = client.Dispatch 1 |> rejection
                let second = client.Dispatch 2 |> rejection
                client.Terminate()
                let! a = first
                let! b = second
                expect(WebWorker.isTerminated (unbox<exn> a)).toBe true
                expect(WebWorker.isTerminated (unbox<exn> b)).toBe true
                expect(f.Terminated.Value).toBe 1
                expect(client.InWorker()).toBe false
                let! later = client.Dispatch 5 |> rejection
                expect(WebWorker.isTerminated (unbox<exn> later)).toBe true
                expect(calls.Value).toBe 0
                expect(f.Posted.Count).toBe 2
            })

        testAsync
            "Terminate stops a client that never had a worker"
            (fun () -> promise {
                let calls = ref 0
                let f = fake ignore
                let client = WebWorker.start (withFake "tm-2" (counted calls (fun x -> x + 1)) f)
                let! before = client.Dispatch 1
                expect(before).toBe 2
                client.Terminate()
                let! later = client.Dispatch 5 |> rejection
                expect(WebWorker.isTerminated (unbox<exn> later)).toBe true
                expect(calls.Value).toBe 1
            })

        testAsync
            "a main-thread request that already runs is not cancelled by Terminate"
            (fun () -> promise {
                let release = ref ignore

                let handle (x: int) : JS.Promise<int> =
                    Promise.create (fun resolve _ -> release.Value <- (fun () -> resolve (x + 1)))

                let client = WebWorker.start (withFake "tm-2b" handle (fake ignore))
                let request = client.Dispatch 1
                client.Terminate()
                release.Value()
                let! result = request
                expect(result).toBe 2
            })

        testAsync
            "Terminate after a fallback rejects later requests"
            (fun () -> promise {
                installFakeWorkerGlobal ()
                let error = silence "error"
                let calls = ref 0
                let f = fake ignore
                let client = WebWorker.start (withFake "tm-3" (counted calls (fun x -> x + 1)) f)
                let pending = client.Dispatch 1
                deliver f (reply 1 0 "noHandler" null)
                let! replayed = pending
                expect(replayed).toBe 2
                expect(client.InWorker()).toBe false
                client.Terminate()
                let! later = client.Dispatch 5 |> rejection
                expect(WebWorker.isTerminated (unbox<exn> later)).toBe true
                expect(calls.Value).toBe 1
                expect(callCount error).toBe 1
            })

        testAsync
            "a fallback is not a termination"
            (fun () -> promise {
                installFakeWorkerGlobal ()
                let error = silence "error"
                let calls = ref 0
                let f = fake ignore
                let client = WebWorker.start (withFake "tm-4" (counted calls (fun x -> x + 1)) f)
                let pending = client.Dispatch 1
                deliver f (reply 1 0 "noHandler" null)
                let! replayed = pending
                expect(replayed).toBe 2
                let! later = client.Dispatch 5
                expect(later).toBe 6
                expect(calls.Value).toBe 2
                expect(callCount error).toBe 1
            })

        testAsync
            "a request that fails after a fallback is not reported as terminated"
            (fun () -> promise {
                installFakeWorkerGlobal ()
                let error = silence "error"
                let f = fake ignore
                let client = WebWorker.start (withFake "tm-5" (fun _ -> failwith "boom") f)
                let pending = client.Dispatch 1 |> rejection
                deliver f (reply 1 0 "noHandler" null)
                let! first = pending
                let! later = client.Dispatch 5 |> rejection
                expect(WebWorker.isTerminated (unbox<exn> first)).toBe false
                expect(WebWorker.isTerminated (unbox<exn> later)).toBe false
                expect(callCount error).toBe 1
            })

        testAsync
            "a late reply after Terminate settles nothing and runs no handler"
            (fun () -> promise {
                installFakeWorkerGlobal ()
                let calls = ref 0
                let f = fake ignore
                let client = WebWorker.start (withFake "tm-6" (counted calls (fun x -> x + 1)) f)
                let onmessage: obj -> unit = f.Worker?onmessage
                let request = client.Dispatch 1 |> rejection
                client.Terminate()
                let! rejected = request
                // Terminate replaced onmessage, so the captured function stands for a late reply.
                onmessage (createObj [ "data" ==> reply 1 0 "ok" 99 ])
                onmessage (createObj [ "data" ==> reply 1 0 "noHandler" null ])
                do! ticks ()
                expect(WebWorker.isTerminated (unbox<exn> rejected)).toBe true
                expect(calls.Value).toBe 0
            })

        testAsync
            "a second Terminate does nothing"
            (fun () -> promise {
                installFakeWorkerGlobal ()
                let f = fake ignore
                let client = WebWorker.start (withFake "tm-7" (fun x -> Promise.lift x) f)
                let request = client.Dispatch 1 |> rejection
                client.Terminate()
                client.Terminate()
                let! rejected = request
                expect(WebWorker.isTerminated (unbox<exn> rejected)).toBe true
                expect(f.Terminated.Value).toBe 1
            })

        testAsync
            "a fallback after Terminate does not rerun the rejected requests"
            (fun () -> promise {
                installFakeWorkerGlobal ()
                let error = silence "error"
                let calls = ref 0
                let f = fake ignore
                let client = WebWorker.start (withFake "tm-8" (counted calls (fun x -> x + 1)) f)
                let onerror: obj -> unit = f.Worker?onerror
                let request = client.Dispatch 1 |> rejection
                client.Terminate()
                onerror (createObj [ "message" ==> "late" ])
                let! rejected = request
                do! ticks ()
                expect(WebWorker.isTerminated (unbox<exn> rejected)).toBe true
                expect(calls.Value).toBe 0
                expect(callCount error).toBe 0
            })

        testAsync
            "isTerminated accepts only the runtime's own cancellation"
            (fun () -> promise {
                installFakeWorkerGlobal ()
                let f = fake ignore
                let client = WebWorker.start (withFake "tm-9" (fun x -> Promise.lift x) f)
                let request = client.Dispatch 1 |> rejection
                client.Terminate()
                let! real = request
                expect(WebWorker.isTerminated (unbox<exn> real)).toBe true
                expect(WebWorker.isTerminated (WebWorker.terminationError ())).toBe true
                expect(WebWorker.isTerminated (abortError "mine")).toBe false

                removeFakeWorkerGlobal ()

                // tm-10 and tm-11 give false because the runtime replaces a handler's error with a
                // fresh plain Error, so they do not show that the brand discriminates. The cases that
                // need the brand are the throwing postMessage (tm-12) and the AbortError built by hand.
                let thrown =
                    WebWorker.start (withFake "tm-10" (fun _ -> throwValue (abortError "thrown")) (fake ignore))

                let! t = thrown.Dispatch 1 |> rejection
                expect(WebWorker.isTerminated (unbox<exn> t)).toBe false

                let rejected =
                    WebWorker.start (withFake "tm-11" (fun _ -> Promise.reject (abortError "rejected")) (fake ignore))

                let! r = rejected.Dispatch 1 |> rejection
                expect(WebWorker.isTerminated (unbox<exn> r)).toBe false

                installFakeWorkerGlobal ()
                let custom = fake (fun _ -> throwValue (abortError "post"))
                let viaPost = WebWorker.start (withFake "tm-12" (fun x -> Promise.lift x) custom)
                let! p = viaPost.Dispatch 1 |> rejection
                expect(WebWorker.isTerminated (unbox<exn> p)).toBe false

                expect(WebWorker.isTerminated (unbox<exn>(box "text"))).toBe false
                expect(WebWorker.isTerminated (unbox<exn> null)).toBe false
                expect(WebWorker.isTerminated (unbox<exn>(undefinedValue ()))).toBe false
            })

        testAsync
            "a fallback replay with a synchronously throwing handler still settles the other requests"
            (fun () -> promise {
                installFakeWorkerGlobal ()
                let error = silence "error"
                let f = fake ignore

                let handle (x: int) : JS.Promise<int> =
                    if x = 1 then failwith "boom" else Promise.lift (x * 10)

                let client = WebWorker.start (withFake "rp-1" handle f)
                let first = client.Dispatch 1
                let second = client.Dispatch 2
                deliver f (reply 1 0 "noHandler" null)
                do! expect(first).rejects.toThrow "boom"
                let! result = second
                expect(result).toBe 20
                expect(callCount error).toBe 1
            })

        test
            "a definition without a constructor logs no error for an ambiguous id"
            (fun () ->
                installFakeWorkerGlobal ()
                let error = silence "error"
                let created = ref 0
                let url = "http://x/dup.js"

                let first =
                    Internal.defineWith
                        (Some(tagged "dup-2" "dup.js" url false created))
                        (fun (x: int) -> Promise.lift x)

                Internal.defineWith (Some(tagged "dup-2" "dup.js" url false created)) (fun (x: int) -> Promise.lift x)
                |> ignore

                let client = WebWorker.start { first with Ctor = None }
                expect(callCount error).toBe 0
                expect(client.InWorker()).toBe false
            )

        test
            "a module replacement with another query keeps an earlier ambiguous mark"
            (fun () ->
                installFakeWorkerGlobal ()
                let error = silence "error"
                let created = ref 0
                let handle (x: int) : JS.Promise<int> = Promise.lift x

                let define url =
                    Internal.defineWith (Some(tagged "hmr-2" "a.js" url false created)) handle

                define "http://x/a.js?t=1" |> ignore
                define "http://x/a.js?t=1" |> ignore
                let replaced = define "http://x/a.js?t=2"
                let client = WebWorker.start replaced
                expect(callCount error).toBe 1
                expect(created.Value).toBe 0
                expect(client.InWorker()).toBe false
            )

        test
            "the inlining check gives no verdict in dev mode when the file names match"
            (fun () ->
                installFakeWorkerGlobal ()
                let error = silence "error"
                let created = ref 0

                let def =
                    Internal.defineWith
                        (Some(tagged "inl-3" "Caller.js" "http://x/src/Caller.js?t=1" true created))
                        (fun (x: int) -> Promise.lift x)

                let client = WebWorker.start def
                expect(callCount error).toBe 0
                expect(created.Value).toBe 1
                expect(client.InWorker()).toBe true
            )

        testAsync
            "warmUp resolves at once for a definition without a constructor"
            (fun () -> promise {
                installFakeWorkerGlobal ()
                silence "warn" |> ignore
                let def = Internal.defineWith None (fun (x: int) -> Promise.lift x)
                do! WebWorker.warmUp (def, 1)
            })

        testAsync
            "warmUp resolves at once without a Worker global"
            (fun () -> promise {
                let created = ref 0

                let def = {
                    Id = "wu-none"
                    Ctor = Some(tagged "wu-none" "a.js" "http://x/a.js" false created)
                    Handle = fun (x: int) -> Promise.lift x
                }

                do! WebWorker.warmUp (def, 1)
                expect(created.Value).toBe 0
            })

        testAsync
            "warmUp resolves when the constructor throws"
            (fun () -> promise {
                installFakeWorkerGlobal ()

                let def = {
                    Id = "wu-throws"
                    Ctor = Some(fun () -> failwith "no worker")
                    Handle = fun (x: int) -> Promise.lift x
                }

                do! WebWorker.warmUp (def, 1)
            })

        testAsync
            "warmUp resolves after a reply and terminates the worker"
            (fun () -> promise {
                installFakeWorkerGlobal ()
                let f = fake ignore
                let def = withFake "wu-1" (fun x -> Promise.lift x) f
                let warmed = WebWorker.warmUp (def, 7)
                expect(f.Posted.Count).toBe 1
                expect(f.Posted.[0]?target).toBe "wu-1"
                expect(f.Posted.[0]?req).toBe 7
                deliver f (reply 1 0 "ok" (box 7))
                do! warmed
                expect(f.Terminated.Value).toBe 1
            })

        testAsync
            "warmUp resolves after onerror"
            (fun () -> promise {
                installFakeWorkerGlobal ()
                let f = fake ignore
                let warmed = WebWorker.warmUp (withFake "wu-2" (fun x -> Promise.lift x) f, 1)
                let onerror: obj -> unit = f.Worker?onerror
                onerror (createObj [])
                do! warmed
                expect(f.Terminated.Value).toBe 1
            })

        testAsync
            "warmUp resolves after the timeout"
            (fun () -> promise {
                installFakeWorkerGlobal ()
                let f = fake ignore
                do! WebWorker.warmUp (withFake "wu-3" (fun x -> Promise.lift x) f, 1, timeoutMs = 20)
                expect(f.Terminated.Value).toBe 1
            })

        testAsync
            "warmUp logs a noHandler reply with the worker ID"
            (fun () -> promise {
                installFakeWorkerGlobal ()
                let error = silence "error"
                let f = fake ignore
                let warmed = WebWorker.warmUp (withFake "wu-4" (fun x -> Promise.lift x) f, 1)
                deliver f (reply 1 0 "noHandler" null)
                do! warmed
                expect(callCount error).toBe 1
                expect(contains error.mock.calls.[0].[0] "wu-4").toBe true
                expect(contains error.mock.calls.[0].[0] "noHandler").toBe true
                expect(f.Terminated.Value).toBe 1
            })

        testAsync
            "the main-thread path hands the handler a copy of the request"
            (fun () -> promise {
                silence "warn" |> ignore

                let handle (x: obj) : JS.Promise<obj> =
                    x?count <- 99
                    Promise.lift (box 0)

                let client = WebWorker.start (Internal.defineWith None handle)
                let request = createObj [ "count" ==> 1 ]
                let! _ = client.Dispatch request
                expect((request?count: int)).toBe 1
            })

        testAsync
            "the main-thread path returns a copy of the result"
            (fun () -> promise {
                silence "warn" |> ignore
                let shared = createObj [ "n" ==> 1 ]

                let client =
                    WebWorker.start (Internal.defineWith None (fun (_: int) -> Promise.lift shared))

                let! result = client.Dispatch 0
                expect(same result shared).toBe false
                expect((result?n: int)).toBe 1
            })

        testAsync
            "an F# list loses its prototype on the main-thread path as in the worker"
            (fun () -> promise {
                silence "warn" |> ignore
                let received = ref (box 0)

                let handle (x: int list) : JS.Promise<int> =
                    received.Value <- box x
                    Promise.lift 0

                let client = WebWorker.start (Internal.defineWith None handle)
                let! _ = client.Dispatch [ 1; 2 ]
                expect(hasPlainPrototype received.Value).toBe true
            })

        testAsync
            "a request that cannot be cloned rejects on the main-thread path"
            (fun () -> promise {
                silence "warn" |> ignore

                let client =
                    WebWorker.start (Internal.defineWith None (fun (x: obj) -> Promise.lift x))

                let! e = rejection (client.Dispatch(createObj [ "f" ==> (fun () -> 1) ]))
                expect((e?name: string)).toBe "DataCloneError"
            })

        testAsync
            "a handler that throws a custom error gives a fresh plain Error with the message"
            (fun () -> promise {
                silence "warn" |> ignore
                let handle (_: int) : JS.Promise<int> = raise (customError "custom boom")
                let client = WebWorker.start (Internal.defineWith None handle)
                let! e = rejection (client.Dispatch 1)
                expect((e?message: string)).toBe "custom boom"
                expect(isPlainError e).toBe true
                expect(isUndefined e?extra).toBe true
            })

        testAsync
            "a handler promise that rejects with a custom error gives a fresh plain Error with the message"
            (fun () -> promise {
                silence "warn" |> ignore

                let handle (_: int) : JS.Promise<int> =
                    Promise.reject (customError "late boom")

                let client = WebWorker.start (Internal.defineWith None handle)
                let! e = rejection (client.Dispatch 1)
                expect((e?message: string)).toBe "late boom"
                expect(isPlainError e).toBe true
                expect(isUndefined e?extra).toBe true
            })

        testAsync
            "a result that cannot be cloned rejects with a plain Error"
            (fun () -> promise {
                silence "warn" |> ignore

                let handle (_: int) : JS.Promise<obj> =
                    Promise.lift (createObj [ "f" ==> (fun () -> 1) ])

                let client = WebWorker.start (Internal.defineWith None handle)
                let! e = rejection (client.Dispatch 1)
                expect(isPlainError e).toBe true
                expect((e?name: string)).toBe "Error"
            })

        testAsync
            "a fallback replays a clone of the request as it stands at replay time"
            (fun () -> promise {
                installFakeWorkerGlobal ()
                silence "error" |> ignore
                let seen = ref (box 0)
                let f = fake ignore

                let handle (x: obj) : JS.Promise<obj> =
                    seen.Value <- x
                    Promise.lift (box (x?count: int))

                let boxed = box (fun () -> unbox<WorkerInstance> f.Worker)
                boxed?workerId <- "mu-1"
                let def = Internal.defineWith (Some(unbox<unit -> WorkerInstance> boxed)) handle
                let client = WebWorker.start def
                let request = createObj [ "count" ==> 1 ]
                let pending = client.Dispatch request
                request?count <- 2
                deliver f (reply 1 0 "noHandler" null)
                let! result = pending
                expect((result: obj)).toBe(box 2)
                expect(same seen.Value request).toBe false
            })
    )

describe
    "WebWorker.latestOnly"
    (fun () ->
        testAsync
            "a single request is dispatched at once and its result is reported"
            (fun () -> promise {
                let m = manual ()
                let settled = ResizeArray<Result<int, exn>>()
                let send = WebWorker.latestOnly (m.Dispatch, settled.Add)
                send 1
                expect(m.Seen.Count).toBe 1
                m.Resolvers[0] 10
                do! flush ()
                expect(settled.Count).toBe 1
                expect((settled[0] = Ok 10)).toBe true
            })

        testAsync
            "three requests while the first runs dispatch the first and the third and report once"
            (fun () -> promise {
                let m = manual ()
                let settled = ResizeArray<Result<int, exn>>()
                let send = WebWorker.latestOnly (m.Dispatch, settled.Add)
                send 1
                send 2
                send 3
                expect(m.Seen.Count).toBe 1
                m.Resolvers[0] 10
                do! flush ()
                expect(m.Seen.Count).toBe 2
                expect(m.Seen[1]).toBe 3
                expect(settled.Count).toBe 0
                m.Resolvers[1] 30
                do! flush ()
                expect(settled.Count).toBe 1
                expect((settled[0] = Ok 30)).toBe true
            })

        testAsync
            "a rejection of the running request with one waiting is not reported and the waiting one runs"
            (fun () -> promise {
                let m = manual ()
                let settled = ResizeArray<Result<int, exn>>()
                let send = WebWorker.latestOnly (m.Dispatch, settled.Add)
                send 1
                send 2
                m.Rejecters[0](exn "first")
                do! flush ()
                expect(settled.Count).toBe 0
                expect(m.Seen.Count).toBe 2
                expect(m.Seen[1]).toBe 2
            })

        testAsync
            "a rejection with nothing waiting is reported as Error"
            (fun () -> promise {
                let m = manual ()
                let settled = ResizeArray<Result<int, exn>>()
                let send = WebWorker.latestOnly (m.Dispatch, settled.Add)
                send 1
                m.Rejecters[0](exn "boom")
                do! flush ()
                expect(settled.Count).toBe 1

                match settled[0] with
                | Error e -> expect(WebWorker.errorMessage e).toBe "boom"
                | Ok _ -> failwith "expected Error"
            })

        testAsync
            "a dispatch function that throws is reported as Error and the next request still runs"
            (fun () -> promise {
                let seen = ResizeArray<int>()
                let settled = ResizeArray<Result<int, exn>>()

                let dispatch (req: int) : JS.Promise<int> =
                    seen.Add req

                    if req = 1 then failwith "sync" else Promise.lift req

                let send = WebWorker.latestOnly (dispatch, settled.Add)
                send 1
                do! flush ()
                expect(settled.Count).toBe 1
                expect(settled[0].IsError).toBe true
                send 2
                do! flush ()
                expect(seen.Count).toBe 2
                expect(settled.Count).toBe 2
                expect((settled[1] = Ok 2)).toBe true
            })

        testAsync
            "an unreported settlement releases the slot for the next request"
            (fun () -> promise {
                let seen = ResizeArray<int>()
                let settled = ResizeArray<Result<int, exn>>()
                let release = ref ignore

                let dispatch (req: int) : JS.Promise<int> =
                    seen.Add req

                    if req = 1 then
                        Promise.create (fun _ reject -> release.Value <- (fun () -> reject (exn "first")))
                    else
                        Promise.reject (exn "dead")

                let send = WebWorker.latestOnly (dispatch, settled.Add)
                send 1
                send 2
                release.Value()
                do! flush ()
                // Request 2 rejected, nothing was waiting, so it is reported and the flag is free.
                expect(settled.Count).toBe 1
                send 3
                do! flush ()
                expect(List.ofSeq seen = [ 1; 2; 3 ]).toBe true
                expect(settled.Count).toBe 2
            })
    )

describe
    "WebWorker.transfer"
    (fun () ->
        afterEach (fun () ->
            removeFakeWorkerGlobal ()
            vi.restoreAllMocks ()
        )

        testAsync
            "a marked request posts its transfer list"
            (fun () -> promise {
                installFakeWorkerGlobal ()
                silence "error" |> ignore
                let f = fake ignore
                let boxed = box (fun () -> unbox<WorkerInstance> f.Worker)
                boxed?workerId <- "tr-1"

                let def =
                    Internal.defineWith (Some(unbox<unit -> WorkerInstance> boxed)) (fun (x: obj) -> Promise.lift x)

                let client = WebWorker.start def
                let buffer = bufferOf (newBytes 4)
                let list: obj[] = [| buffer |]
                let request = WebWorker.transfer (createObj [ "data" ==> buffer ], list)
                let pending = client.Dispatch request
                expect(f.Transfers.Count).toBe 1
                expect(same f.Transfers.[0] list).toBe true
                deliver f (reply 1 0 "ok" (box 1))
                let! _ = pending
                ()
            })

        testAsync
            "an unmarked request posts an empty transfer list"
            (fun () -> promise {
                installFakeWorkerGlobal ()
                silence "error" |> ignore
                let f = fake ignore
                let client = WebWorker.start (withFake "tr-2" (fun x -> Promise.lift x) f)
                let pending = client.Dispatch 5
                expect(f.Transfers.Count).toBe 1
                expect((unbox<obj[]> f.Transfers.[0]).Length).toBe 0
                deliver f (reply 1 0 "ok" (box 5))
                let! _ = pending
                ()
            })

        testAsync
            "the main-thread path detaches a transferred buffer"
            (fun () -> promise {
                silence "warn" |> ignore
                let seen = ref -1

                let handle (x: obj) : JS.Promise<obj> =
                    seen.Value <- x?data?byteLength
                    Promise.lift x

                let client = WebWorker.start (Internal.defineWith None handle)
                let bytes = newBytes 8
                let buffer = bufferOf bytes
                let request = WebWorker.transfer (createObj [ "data" ==> bytes ], [| buffer |])
                let! _ = client.Dispatch request
                expect(seen.Value).toBe 8
                expect(buffer?byteLength).toBe 0
            })

        testAsync
            "a transferred request is not replayed after a fallback, and an ordinary one is"
            (fun () -> promise {
                installFakeWorkerGlobal ()
                silence "error" |> ignore
                let calls = ref 0
                let f = fake ignore

                let handle (x: obj) : JS.Promise<obj> =
                    calls.Value <- calls.Value + 1
                    Promise.lift (box (x?count: int))

                let boxed = box (fun () -> unbox<WorkerInstance> f.Worker)
                boxed?workerId <- "tr-4"
                let def = Internal.defineWith (Some(unbox<unit -> WorkerInstance> boxed)) handle
                let client = WebWorker.start def
                let buffer = bufferOf (newBytes 4)

                let moved =
                    WebWorker.transfer (createObj [ "count" ==> 1; "data" ==> buffer ], [| buffer |])

                let first = client.Dispatch moved
                let second = client.Dispatch(createObj [ "count" ==> 2 ])
                // The fake does not move anything, so the test detaches the buffer as a worker would.
                detach buffer |> ignore
                deliver f (reply 1 0 "noHandler" null)
                let! error = rejection first
                let! result = second

                expect((error?name: string)).toBe "DataCloneError"

                expect((result: obj)).toBe(box 2)
                expect(calls.Value).toBe 1
            })

        testAsync
            "a worker double whose postMessage takes one parameter still works"
            (fun () -> promise {
                installFakeWorkerGlobal ()
                silence "error" |> ignore
                let posted = ResizeArray<obj>()

                let w =
                    createObj [
                        "postMessage" ==> (fun (m: obj) -> posted.Add m)
                        "terminate" ==> (fun () -> ())
                        "onmessage" ==> null
                        "onerror" ==> null
                    ]

                let f = {
                    Worker = w
                    Posted = posted
                    Transfers = ResizeArray<obj>()
                    Terminated = ref 0
                }

                let client = WebWorker.start (withFake "tr-5" (fun x -> Promise.lift x) f)
                let pending = client.Dispatch 5
                expect(posted.Count).toBe 1
                deliver f (reply 1 0 "ok" (box 3))
                let! result = pending
                expect(result).toBe 3
            })

        test
            "marking a primitive throws"
            (fun () -> expect(throws (fun () -> WebWorker.transfer (1, [||]) |> ignore)).toBe true)
    )
