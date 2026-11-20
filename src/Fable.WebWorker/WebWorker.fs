namespace Fable.WebWorker

open Fable.Core
open Fable.Core.JsInterop
open Fable.WebWorker.CompilerPlugins

/// Binding of the browser Worker class. It declares the members the runtime uses.
[<AllowNullLiteral>]
type WorkerInstance =
    /// Sends a message to the worker. The message is copied with the structured clone algorithm.
    /// The second argument lists the buffers to move instead of copy (empty when there is nothing to move).
    abstract postMessage: obj * obj[] -> unit
    /// Stops the worker at once.
    abstract terminate: unit -> unit
    /// Receives the messages the worker posts.
    abstract onmessage: (obj -> unit) with get, set
    /// Receives script errors of the worker.
    abstract onerror: (obj -> unit) with get, set

/// A worker definition. Create it with WebWorker.define or WebWorker.defineTask and run it with WebWorker.start.
type WorkerDef<'Req, 'Res> = {
    /// The ID that the compiler plugin derives from the call site. It is empty when the
    /// definition has no plugin-made constructor.
    Id: string
    /// Creates the worker. It is None when the compiler plugin did not run, and the
    /// definition then runs on the main thread.
    Ctor: (unit -> WorkerInstance) option
    /// The handler that answers one request. It runs inside the worker, or on the main
    /// thread after a fallback.
    Handle: 'Req -> JS.Promise<'Res>
}

/// The result of WebWorker.start.
type WorkerClient<'Req, 'Res> = {
    /// Sends one request and returns a promise for the result. A handler that throws
    /// or rejects makes the promise reject.
    Dispatch: 'Req -> JS.Promise<'Res>
    /// Stops the worker and rejects every request still pending there with the error that
    /// WebWorker.terminationError returns. Every later Dispatch rejects with it too and runs no
    /// handler, also on a main-thread client. A request whose handler already runs on the main
    /// thread cannot be cancelled and settles normally. A second call does nothing.
    Terminate: unit -> unit
    /// Returns true while requests go to a worker, and false after a fallback to the main thread or
    /// after Terminate.
    InWorker: unit -> bool
}

/// The state of the latest request. Both Ripple map operators and the Feliz result hook return it. The cases need
/// the type name (WorkerResult.Loading), so a RemoteData type of your own with the same case names cannot shadow
/// them.
[<RequireQualifiedAccess>]
type WorkerResult<'Res> =
    /// A request is running and no result has loaded since the start or since the last failure.
    | Loading
    /// A newer request is running. The value is the last result that loaded.
    | Reloading of 'Res
    /// The latest request has finished.
    | Loaded of 'Res
    /// The latest request failed. The text is the message of the handler's error, or of the error that
    /// cloning or posting the request threw. It is <unprintable error> when the value cannot be printed.
    | Failed of string

[<RequireQualifiedAccess>]
module WorkerResult =
    /// The state to show while a new request runs. It keeps the last loaded value.
    let reloading (current: WorkerResult<'Res> option) : WorkerResult<'Res> =
        match current with
        | Some(WorkerResult.Loaded previous)
        | Some(WorkerResult.Reloading previous) -> WorkerResult.Reloading previous
        | _ -> WorkerResult.Loading

/// Internals that the tests use. This module is not public API and may change in any release.
module Internal =

    /// The version of the message protocol that this copy of the runtime speaks.
    [<Literal>]
    let protocolVersion = 1

    type internal Handler = obj -> JS.Promise<obj>

    type internal JsMap<'K, 'V> =
        abstract get: 'K -> 'V option
        abstract set: 'K * 'V -> unit
        abstract has: 'K -> bool
        abstract delete: 'K -> bool
        abstract clear: unit -> unit
        abstract values: unit -> obj

    type internal DefEntry =
        abstract moduleUrl: string
        abstract ambiguous: bool with get, set
        abstract inlined: bool with get, set

    type internal State =
        abstract protocol: int
        abstract listenerInstalled: bool with get, set
        abstract handlers: JsMap<string, Handler>
        abstract workerAmbiguous: bool with get, set
        abstract defs: JsMap<string, DefEntry>

    type internal Pending<'Req, 'Res> = {
        Req: 'Req
        Resolve: 'Res -> unit
        Reject: exn -> unit
    }

    [<Emit("new Map()")>]
    let internal newMap () : JsMap<'K, 'V> = jsNative

    [<Emit("Reflect.get(globalThis, Symbol.for($0))")>]
    let private readGlobal (key: string) : obj = jsNative

    [<Emit("Reflect.set(globalThis, Symbol.for($0), $1)")>]
    let private writeGlobal (key: string) (value: obj) : unit = jsNative

    [<Emit("Array.from($0.values())")>]
    let internal valuesOf (m: JsMap<'K, 'V>) : 'V[] = jsNative

    [<Emit("typeof Worker === 'undefined'")>]
    let internal noWorkerGlobal () : bool = jsNative

    // Reflect.get keeps the emitted code valid TypeScript when the "dom" lib has no worker scope type.
    [<Emit("typeof Reflect.get(globalThis, 'DedicatedWorkerGlobalScope') === 'function' && self instanceof Reflect.get(globalThis, 'DedicatedWorkerGlobalScope')")>]
    let internal inWorkerScope () : bool = jsNative

    [<Emit("self.addEventListener('message', $0)")>]
    let private addWorkerListener (listener: obj -> unit) : unit = jsNative

    // The options form is required. Under the "dom" lib self is a Window, whose two-argument
    // postMessage takes a target origin, so a bare array fails tsc --strict.
    [<Emit("self.postMessage($0, { transfer: $1 })")>]
    let private postFromWorker (reply: obj) (transfer: obj) : unit = jsNative

    [<Emit("typeof $0 === 'object' && $0 !== null && 'fableWebWorker' in $0")>]
    let internal isTagged (data: obj) : bool = jsNative

    [<Emit("$0 === 1")>]
    let internal isCurrentVersion (version: obj) : bool = jsNative

    [<Emit("typeof $0 === 'string' ? $0 : ''")>]
    let private stringOrEmpty (x: obj) : string = jsNative

    [<Emit("typeof $0 === 'string' ? $0 : undefined")>]
    let private stringOrUndefined (x: obj) : string = jsNative

    [<Emit("!!$0")>]
    let private truthy (x: obj) : bool = jsNative

    [<Emit("Promise.resolve($0)")>]
    let internal asPromise (p: JS.Promise<'T>) : JS.Promise<'T> = jsNative

    [<Emit("(typeof structuredClone === 'function' ? structuredClone($0, { transfer: $1 }) : $0)")>]
    let internal cloneLikeWorkerWith (x: 'T) (transfer: obj) : 'T = jsNative

    [<Emit("new WeakMap()")>]
    let private newWeakMap () : obj = jsNative

    // Transfer marks, keyed by the marked request or result. The map is module-local on purpose: only the
    // copy of the runtime that posts a value needs its mark. A value marked through one copy and
    // dispatched through another is copied, which is slower but gives the same answer. The termination
    // brand differs, because it is handed to user code and has to be recognizable from any copy.
    let private transfers = newWeakMap ()

    [<Emit("($0.set($1, $2), $1)")>]
    let private mark (map: obj) (value: 'T) (list: obj[]) : 'T = jsNative

    [<Emit("($0.get($1) ?? [])")>]
    let private marked (map: obj) (value: obj) : obj[] = jsNative

    /// Marks an object so that the listed buffers move when it is posted. A primitive, null or
    /// undefined throws a TypeError, because a mark that silently did nothing would turn a transfer
    /// into a slow copy.
    let internal markTransfer (value: 'T) (list: obj[]) : 'T = mark transfers value list

    let internal transferListOf (value: obj) : obj[] = marked transfers value

    // Fable types an F# array as MutableArray in its TypeScript output, and MutableArray is not
    // assignable to Transferable[]. Routing the list through a function that returns obj makes the
    // emitted argument any, which both structuredClone and self.postMessage accept.
    let private asTransferList (list: obj[]) : obj = box list

    [<Emit("Reflect.construct(Error, [$0])")>]
    let internal newError (message: string) : exn = jsNative

    [<Emit("Reflect.get($0, $1)")>]
    let private readProp (target: obj) (name: string) : obj = jsNative

    [<Emit("Reflect.set($0, $1, $2)")>]
    let internal writeProp (target: obj) (name: string) (value: obj) : unit = jsNative

    // The return type is obj, which Fable maps to any, and the caller unboxes. Typing this as exn makes
    // tsc --strict reject the TypeScript output of the runtime, because Fable types exn as its own
    // Exception class and a DOMException has no innerException. Reflect.construct does not help:
    // TypeScript infers DOMException from the constructor argument.
    [<Emit("new DOMException($0, 'AbortError')")>]
    let private abortError (message: string) : obj = jsNative

    [<Literal>]
    let private terminatedBrand = "__fableWebWorkerTerminated"

    [<Emit("(typeof $0 === 'object' && $0 !== null && $0[$1] === true)")>]
    let private hasBrand (value: obj) (key: string) : bool = jsNative

    /// Returns the rejection that Terminate uses. It carries a brand, because a name check would also
    /// match an AbortError that a custom worker's postMessage throws (dispatch rejects with it
    /// unchanged) or that a caller built itself. The brand is a property of the error, so a second
    /// copy of the runtime in the same realm recognizes it without a shared registry.
    let internal newTerminationError () : exn =
        let error = abortError "Fable.WebWorker: the worker was terminated."
        writeProp error terminatedBrand (box true)
        unbox<exn> error

    /// True for an error that newTerminationError made. It accepts any value because a
    /// rejection can carry anything, such as a string or null.
    let internal isTerminationError (error: obj) : bool = hasBrand error terminatedBrand

    [<Emit("setTimeout($0, $1)")>]
    let internal startTimer (callback: unit -> unit) (ms: int) : obj = jsNative

    [<Emit("clearTimeout($0)")>]
    let internal stopTimer (timer: obj) : unit = jsNative

    [<Emit("$0.split(/[?#]/)[0]")>]
    let private withoutQuery (url: string) : string = jsNative

    [<Emit("decodeURIComponent($0)")>]
    let private decodeUri (s: string) : string = jsNative

    // instanceof Error is false for an error from another realm. jsdom's DOMException is one, and
    // String() of it puts the error name in front of the message.
    [<Emit("(typeof $0?.message === 'string' ? $0.message : String($0))")>]
    let private describe (x: obj) : string = jsNative

    [<Emit("(typeof $0.preventDefault === 'function' ? $0.preventDefault() : undefined)")>]
    let internal preventDefault (ev: obj) : unit = jsNative

    /// The text of a thrown or rejected value: the message of a value that has a string message (an
    /// Error or a DOMException, from any realm), a string itself, and String() of anything else. It
    /// never throws.
    let messageOf (x: obj) : string =
        try
            describe x
        with _ ->
            "<unprintable error>"

    let private newState () : State =
        createObj [
            "protocol" ==> protocolVersion
            "listenerInstalled" ==> false
            "handlers" ==> newMap ()
            "workerAmbiguous" ==> false
            "defs" ==> newMap ()
        ]
        |> unbox<State>

    let mutable private privateState: State = Unchecked.defaultof<State>
    let mutable private usePrivateState = false

    /// The state object of this JavaScript realm. A copy of the runtime that finds an object with
    /// another protocol version keeps its own state and never touches the foreign object.
    let internal state () : State =
        if usePrivateState then
            privateState
        else
            let existing = readGlobal "Fable.WebWorker"

            if isNull existing then
                let s = newState ()
                writeGlobal "Fable.WebWorker" (box s)
                s
            elif isCurrentVersion existing?protocol then
                unbox<State> existing
            else
                usePrivateState <- true
                privateState <- newState ()

                JS.console.error (
                    "Fable.WebWorker: another copy of the runtime with protocol version "
                    + string (existing?protocol: obj)
                    + " is loaded in this realm. This copy keeps its own state and installs no worker listener."
                )

                privateState

    let private replyWith (version: obj) (kind: string) (id: obj) (extra: (string * obj) list) : obj =
        createObj (
            [
                "fableWebWorker" ==> version
                "id" ==> id
                "kind" ==> kind
            ]
            @ extra
        )

    let private reply (kind: string) (id: obj) (extra: (string * obj) list) : obj =
        replyWith (box protocolVersion) kind id extra

    /// Posts a reply from the worker. When the post fails, it tries an error reply instead and
    /// logs what it cannot send.
    let private postReply (message: obj) (transfer: obj[]) : unit =
        try
            postFromWorker message (asTransferList transfer)
        with e ->
            let kind: string = message?kind

            if kind = "ok" || kind = "ambiguous" then
                try
                    postFromWorker (reply "error" message?id [ "error" ==> messageOf (box e) ]) (asTransferList [||])
                with e2 ->
                    JS.console.error e2
            else
                JS.console.error e

    /// Answers one request message in the worker.
    let internal listener (ev: obj) : unit =
        let d: obj = ev?data

        if isTagged d then
            let version: obj = d?fableWebWorker
            let id: obj = d?id

            if not (isCurrentVersion version) then
                postReply (replyWith version "noHandler" id []) [||]

                JS.console.error (
                    "Fable.WebWorker: a request with protocol version "
                    + string version
                    + " reached a worker that speaks version "
                    + string protocolVersion
                    + ". The page and the worker use different copies of the runtime."
                )
            elif isNull id then
                JS.console.error "Fable.WebWorker: a request without an id was ignored."
            elif state().workerAmbiguous then
                postReply (reply "ambiguous" id []) [||]
            else
                let target: string = d?target

                match state().handlers.get target with
                | None -> postReply (reply "noHandler" id []) [||]
                | Some h ->
                    Promise.lift ()
                    |> Promise.bind (fun () -> h d?req)
                    |> Promise.eitherEnd
                        (fun res ->
                            try
                                if state().workerAmbiguous then
                                    postReply (reply "ambiguous" id []) [||]
                                else
                                    postReply (reply "ok" id [ "res" ==> res ]) (transferListOf (box res))
                            with e ->
                                JS.console.error e
                        )
                        (fun e ->
                            try
                                if state().workerAmbiguous then
                                    postReply (reply "ambiguous" id []) [||]
                                else
                                    postReply (reply "error" id [ "error" ==> messageOf (box e) ]) [||]
                            with e2 ->
                                JS.console.error e2
                        )

    /// Installs the message listener of this worker once. Importing the runtime in a worker calls it,
    /// so the listener exists before the code of the worker file runs.
    let internal installListener () : unit =
        if inWorkerScope () then
            let s = state ()

            if not usePrivateState && not s.listenerInstalled then
                addWorkerListener listener
                s.listenerInstalled <- true

    /// Stores a handler for a worker ID. A second handler for the same ID marks the worker as
    /// ambiguous for good.
    let registerHandler (id: string) (handle: obj -> JS.Promise<obj>) : unit =
        let s = state ()

        if s.handlers.has id then
            s.workerAmbiguous <- true
        else
            s.handlers.set (id, handle)

    let internal samePathOtherQuery (a: string) (b: string) : bool =
        a <> "" && b <> "" && a <> b && withoutQuery a = withoutQuery b

    /// The last path segment of a module URL without query and hash. It is None when the segment
    /// cannot be decoded.
    let private fileNameOf (url: string) : string option =
        let path = withoutQuery url

        try
            Some(decodeUri (path.Substring(path.LastIndexOf '/' + 1)))
        with _ ->
            None

    let private registerOnPage (id: string) (ctor: obj) : unit =
        let s = state ()
        let moduleUrl = stringOrEmpty ctor?moduleUrl

        let newEntry (url: string) (ambiguous: bool) : DefEntry =
            createObj [
                "moduleUrl" ==> url
                "ambiguous" ==> ambiguous
                "inlined" ==> false
            ]
            |> unbox<DefEntry>

        let entry =
            match s.defs.get id with
            | None ->
                let e = newEntry moduleUrl false
                s.defs.set (id, e)
                e
            | Some old when samePathOtherQuery old.moduleUrl moduleUrl ->
                let e = newEntry moduleUrl old.ambiguous
                s.defs.set (id, e)
                e
            | Some old ->
                old.ambiguous <- true
                old

        if truthy ctor?dev then
            let file = stringOrUndefined ctor?file

            match fileNameOf moduleUrl with
            | Some name when not (isNull file) && name <> file -> entry.inlined <- true
            | _ -> ()

    /// Builds a definition. The plugin-made constructor carries the properties workerId, file,
    /// moduleUrl and dev. With None the definition runs on the main thread and logs one warning.
    let defineWith (ctor: (unit -> WorkerInstance) option) (handle: 'Req -> JS.Promise<'Res>) : WorkerDef<'Req, 'Res> =
        match ctor with
        | None ->
            JS.console.warn
                "Fable.WebWorker: the Fable.WebWorker compiler plugin did not run, so the worker runs on the main thread."

            {
                Id = ""
                Ctor = None
                Handle = handle
            }
        | Some c ->
            let id = stringOrEmpty (readProp (box c) "workerId")

            if id <> "" then
                if inWorkerScope () then
                    registerHandler id (fun req -> unbox (handle (unbox req)))
                else
                    registerOnPage id (box c)

            {
                Id = id
                Ctor = Some c
                Handle = handle
            }

    /// Runs the handler of a definition. A synchronous throw and a plain return value both end up
    /// in a promise.
    ///
    /// The request and the result pass through a structured clone, as they do on the way to and from
    /// a worker. A request that cannot be cloned rejects with the original exception, as a failing
    /// postMessage does in worker mode. A handler failure or a result that cannot be cloned rejects
    /// with a fresh plain Error that carries the message, as the return trip from a worker does.
    let internal runLocal (def: WorkerDef<'Req, 'Res>) (req: 'Req) : JS.Promise<'Res> =
        let input =
            try
                Ok(cloneLikeWorkerWith req (asTransferList (transferListOf (box req))))
            with e ->
                Error e

        match input with
        | Error cloneError -> Promise.reject cloneError
        | Ok value ->
            let handled =
                try
                    asPromise (def.Handle value)
                with e ->
                    Promise.reject e

            // The clone has to come before the catch so that a result that cannot be cloned is
            // normalized to a plain Error too.
            handled
            |> Promise.map (fun res -> cloneLikeWorkerWith res (asTransferList (transferListOf (box res))))
            |> Promise.catch (fun e -> raise (newError (messageOf (box e))))

    do installListener ()

/// Defines, starts and warms up web workers.
[<AbstractClass; Sealed>]
type WebWorker =

    /// Defines a worker. Call it at module level, in the file that becomes the worker. The compiler
    /// plugin fills in the constructor and the ID, so calls pass only the handler.
    ///
    /// Requests and results cross the worker boundary by structured clone. Use plain data (records,
    /// arrays, primitives, unions). Fable lists, maps, sets and class instances lose their prototype.
    /// The main-thread fallback applies the same clone to the request and to the result, so both modes
    /// agree on prototypes and on mutation. A handler failure rejects with a fresh plain Error that
    /// carries the message in both modes.
    ///
    /// Inside a worker the handler is registered under the ID. Outside a worker the call only records
    /// the definition. Without the plugin the definition has no constructor and runs on the main thread.
    [<WorkerFactory>]
    static member define(handle: 'Req -> JS.Promise<'Res>, ?ctor: unit -> WorkerInstance) : WorkerDef<'Req, 'Res> =
        Internal.defineWith ctor handle

    /// Defines a worker whose handler returns a Task, so it can be written as a task { } block. It
    /// follows the same rules as define: call it at module level, in the file that becomes the worker.
    /// The compiler plugin fills in the constructor and the ID, so calls pass only the handler.
    ///
    /// In Fable a Task is a JavaScript promise, so the worker side is the same as for define. Fable
    /// 5.26 and 5.27 emit TypeScript for task blocks that tsc rejects (TS2347), so use define for a
    /// TypeScript target.
    [<WorkerFactory>]
    static member defineTask
        (handle: 'Req -> System.Threading.Tasks.Task<'Res>, ?ctor: unit -> WorkerInstance)
        : WorkerDef<'Req, 'Res> =
        Internal.defineWith ctor (fun r -> unbox<JS.Promise<'Res>>(handle r))

    /// Starts the worker of a definition and returns a client for it. Requests and results cross the
    /// worker boundary by structured clone. The main-thread path clones them too. Leave a request
    /// unchanged until its promise settles, because a fallback replays it as it stands at that time.
    ///
    /// The client runs on the main thread from the start when the definition has no constructor, the
    /// page has no Worker, define or defineTask ran more than once on the page for the same worker ID (a
    /// hot-reload rerun of the same module does not count), or the dev flag is set and the dev server
    /// inlined the definition into another module. The last two cases log a console error.
    ///
    /// After the start the client falls back to the main thread when the constructor throws, the worker
    /// reports a script error, the worker answers that it has no handler or an ambiguous one, a reply
    /// carries another protocol version, or a reply cannot be deserialized (onmessageerror). A fallback
    /// after the start logs a console error, reruns the pending requests on the main thread and sends
    /// later requests there too. A handler may therefore run twice for the same request, so keep
    /// handlers free of effects that cannot repeat.
    ///
    /// A worker that a browser kills without an event is not detected, and requests have no timeout.
    /// An explicit constructor has to return a fresh worker that runs this runtime. A script without the
    /// runtime leaves its requests waiting.
    static member start(def: WorkerDef<'Req, 'Res>) : WorkerClient<'Req, 'Res> =
        let local = Internal.runLocal def

        let localTerminated = ref false

        let mainThread: WorkerClient<'Req, 'Res> = {
            Dispatch =
                fun req ->
                    if localTerminated.Value then
                        Promise.reject (Internal.newTerminationError ())
                    else
                        local req
            Terminate = fun () -> localTerminated.Value <- true
            InWorker = fun () -> false
        }

        let entry =
            if def.Id = "" then
                None
            else
                Internal.state().defs.get def.Id

        if def.Ctor.IsNone || Internal.noWorkerGlobal () then
            mainThread
        else
            match entry with
            | Some e when e.ambiguous ->
                JS.console.error (
                    "Fable.WebWorker: the worker "
                    + def.Id
                    + " has one call site that ran WebWorker.define or WebWorker.defineTask more than once. Wrapper functions, loops, List.map WebWorker.define, and function values or inline helpers used twice cause this. The definition runs on the main thread."
                )

                mainThread
            | Some e when e.inlined ->
                JS.console.error (
                    "Fable.WebWorker: WebWorker.define or WebWorker.defineTask for the worker "
                    + def.Id
                    + " was inlined into another module by an inline helper. That is not supported, so the definition runs on the main thread. If this is a build made with vite build, check that NODE_ENV is production or unset, because Vite sets its DEV flag from it."
                )

                mainThread
            | _ ->
                let ctor = def.Ctor.Value

                let created =
                    try
                        Some(ctor ())
                    with e ->
                        JS.console.error (
                            "Fable.WebWorker: the worker constructor threw ("
                            + Internal.messageOf (box e)
                            + "). The definition runs on the main thread."
                        )

                        None

                match created with
                | None -> mainThread
                | Some w ->
                    let inWorker = ref true
                    let terminated = ref false
                    let pending: Internal.JsMap<int, Internal.Pending<'Req, 'Res>> = Internal.newMap ()
                    let nextId = ref 0

                    let detach () =
                        inWorker.Value <- false
                        w.onmessage <- fun _ -> ()
                        w.onerror <- fun _ -> ()

                        try
                            w.terminate ()
                        with _ ->
                            ()

                    let fallback (reason: string) =
                        if inWorker.Value then
                            detach ()
                            let snapshot = Internal.valuesOf pending
                            pending.clear ()
                            JS.console.error reason

                            for p in snapshot do
                                Promise.eitherEnd p.Resolve p.Reject (local p.Req)

                    w.onmessage <-
                        fun ev ->
                            let d: obj = ev?data

                            if Internal.isTagged d then
                                let version: obj = d?fableWebWorker

                                if not (Internal.isCurrentVersion version) then
                                    fallback (
                                        "Fable.WebWorker: protocol version mismatch. The page speaks version "
                                        + string Internal.protocolVersion
                                        + " and the worker answered with version "
                                        + string version
                                        + ". The page and the worker use different copies of the runtime. Requests run on the main thread."
                                    )
                                else
                                    let kind: string = d?kind

                                    let settle (onEntry: Internal.Pending<'Req, 'Res> -> unit) =
                                        let id: int = d?id

                                        match pending.get id with
                                        | Some p ->
                                            pending.delete id |> ignore
                                            onEntry p
                                        | None -> ()

                                    match kind with
                                    | "noHandler" ->
                                        fallback (
                                            "Fable.WebWorker: the worker "
                                            + def.Id
                                            + " has no handler registered for this definition. WebWorker.define or WebWorker.defineTask has to run at module level of the worker file, not inside a function, a lazy value, a class or after an await. Other causes are a worker file edited since the page loaded, and a definition that is a function value or inline helper from another file. Requests run on the main thread."
                                        )
                                    | "ambiguous" ->
                                        fallback (
                                            "Fable.WebWorker: the worker "
                                            + def.Id
                                            + " has one call site that ran WebWorker.define or WebWorker.defineTask more than once. Wrapper functions, loops, List.map WebWorker.define, and function values or inline helpers used twice cause this. Requests run on the main thread."
                                        )
                                    | "ok" -> settle (fun p -> p.Resolve d?res)
                                    | "error" -> settle (fun p -> p.Reject(Internal.newError d?error))
                                    | _ -> ()

                    w.onerror <-
                        fun ev ->
                            Internal.preventDefault ev
                            let message: string = ev?message

                            fallback (
                                "Fable.WebWorker: worker script error"
                                + (if isNull message then "" else ": " + message)
                                + ". Requests run on the main thread."
                            )

                    Internal.writeProp
                        (box w)
                        "onmessageerror"
                        (box (fun (_: obj) ->
                            fallback
                                "Fable.WebWorker: a worker reply could not be deserialized. Requests run on the main thread."
                        ))

                    let dispatch (req: 'Req) : JS.Promise<'Res> =
                        if terminated.Value then
                            Promise.reject (Internal.newTerminationError ())
                        elif not inWorker.Value then
                            local req
                        else
                            Promise.create (fun resolve reject ->
                                let id = nextId.Value
                                nextId.Value <- id + 1

                                pending.set (
                                    id,
                                    {
                                        Req = req
                                        Resolve = resolve
                                        Reject = reject
                                    }
                                )

                                try
                                    w.postMessage (
                                        createObj [
                                            "fableWebWorker" ==> Internal.protocolVersion
                                            "id" ==> id
                                            "target" ==> def.Id
                                            "req" ==> req
                                        ],
                                        Internal.transferListOf (box req)
                                    )
                                with e ->
                                    pending.delete id |> ignore
                                    reject e
                            )

                    // The flag is set in terminate because fallback shares detach and a fallback is not a
                    // termination.
                    let terminate () =
                        terminated.Value <- true

                        if inWorker.Value then
                            detach ()

                        let snapshot = Internal.valuesOf pending
                        pending.clear ()

                        for p in snapshot do
                            p.Reject(Internal.newTerminationError ())

                    {
                        Dispatch = dispatch
                        Terminate = terminate
                        InWorker = fun () -> inWorker.Value
                    }

    /// Returns true inside a dedicated worker.
    static member isWorkerScope() : bool = Internal.inWorkerScope ()

    /// The text of a rejection value: the message of a value that has a string message (an Error or a
    /// DOMException, from any realm), a string itself, and String() of anything else. It never throws.
    static member errorMessage(error: exn) : string = Internal.messageOf (box error)

    /// The rejection Terminate uses. An integration that cancels a request itself rejects its own
    /// caller's promise with it, so that isTerminated recognizes the cancellation. Throwing it in a
    /// handler does not work: the runtime replaces a handler's error with a fresh plain Error, so the
    /// message survives but isTerminated returns false.
    static member terminationError() : exn = Internal.newTerminationError ()

    /// True for the rejection of a request that Terminate cancelled.
    static member isTerminated(error: exn) : bool = Internal.isTerminationError (box error)

    /// Marks a request or a result so that the listed buffers move to the other side instead of being
    /// copied. The sender's buffers are empty afterwards. Only an object can be marked.
    static member transfer(value: 'T, transferables: obj[]) : 'T =
        Internal.markTransfer value transferables

    /// Wraps a dispatch function so that one request runs at a time. A request that arrives
    /// while another runs waits, and replaces a request that was already waiting. onSettled
    /// gets the outcome of a request only when no newer one is waiting.
    static member latestOnly(dispatch: 'Req -> JS.Promise<'Res>, onSettled: Result<'Res, exn> -> unit) : 'Req -> unit =
        let running = ref false
        let waiting = ref (None: 'Req option)

        let rec send (req: 'Req) =
            running.Value <- true

            // Do not check for termination here. Starting the waiting request lets a consumer with a
            // replacement client re-route it, and without one the terminated client rejects it.
            let settle (outcome: Result<'Res, exn>) =
                match waiting.Value with
                | Some next ->
                    waiting.Value <- None
                    send next
                | None ->
                    running.Value <- false
                    onSettled outcome

            let started =
                try
                    dispatch req
                with e ->
                    Promise.reject e

            started |> Promise.result |> Promise.iter settle

        fun req ->
            if running.Value then
                waiting.Value <- Some req
            else
                send req

    /// Starts the worker of a definition once, sends it one request and terminates it. The returned
    /// promise resolves and never rejects. It resolves after the first reply, after a script error, when
    /// the constructor throws, after the timeout (60 seconds by default), and at once when the
    /// definition has no constructor or the page has no Worker.
    ///
    /// Use it in Storybook loaders and browser test setups, where the first worker script can wait
    /// several seconds behind the dev server. The handler runs once with the request. A reply of kind
    /// noHandler or ambiguous is logged with the worker ID.
    static member warmUp(def: WorkerDef<'Req, 'Res>, req: 'Req, ?timeoutMs: int) : JS.Promise<unit> =
        Promise.create (fun resolve _ ->
            match def.Ctor with
            | Some ctor when not (Internal.noWorkerGlobal ()) ->
                match
                    (try
                        Some(ctor ())
                     with _ ->
                         None)
                with
                | None -> resolve ()
                | Some w ->
                    let settled = ref false
                    let timer = ref (box null)

                    let finish () =
                        if not settled.Value then
                            settled.Value <- true
                            Internal.stopTimer timer.Value

                            try
                                w.terminate ()
                            with _ ->
                                ()

                            resolve ()

                    w.onmessage <-
                        fun ev ->
                            let d: obj = ev?data

                            if Internal.isTagged d then
                                let kind: string = d?kind

                                if kind = "noHandler" || kind = "ambiguous" then
                                    JS.console.error (
                                        "Fable.WebWorker: warm-up of the worker "
                                        + def.Id
                                        + " got the reply "
                                        + kind
                                        + "."
                                    )

                                finish ()

                    w.onerror <- fun _ -> finish ()
                    timer.Value <- Internal.startTimer finish (defaultArg timeoutMs 60000)

                    try
                        w.postMessage (
                            createObj [
                                "fableWebWorker" ==> Internal.protocolVersion
                                "id" ==> 0
                                "target" ==> def.Id
                                "req" ==> req
                            ],
                            [||]
                        )
                    with _ ->
                        finish ()
            | _ -> resolve ()
        )
