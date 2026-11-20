namespace Feliz

open Fable.Core
open Fable.WebWorker

[<AutoOpen>]
module UseWebWorker =

    /// A request that arrived before the client of its definition existed. Every definition passed to a
    /// hook slot has the same 'Req and 'Res, so the types would let a request for one definition go to the
    /// worker of another and resolve with its result. Owner records the definition the caller asked for.
    type private Waiting<'Req, 'Res> = {
        Owner: WorkerDef<'Req, 'Res>
        Req: 'Req
        Resolve: 'Res -> unit
        Reject: exn -> unit
    }

    /// The body both hooks share. It starts the client of the current definition in an effect, queues
    /// requests that arrive before that client exists, and returns a dispatch that rejects a cancelled
    /// request with the termination error. useWebWorker swallows that rejection. useWebWorkerResult
    /// has to see it, because latestOnly holds its slot until the promise of the running request settles.
    [<Hook>]
    let private useWebWorkerCore (def: WorkerDef<'Req, 'Res>) : 'Req -> JS.Promise<'Res> =
        let clientRef =
            React.useRef<(WorkerDef<'Req, 'Res> * WorkerClient<'Req, 'Res>) option> None

        let waiting = React.useRef (ResizeArray<Waiting<'Req, 'Res>>())

        // The definition of the latest render. A dispatch callback captured in an earlier render can
        // still be called, by a child that kept it or by a coalescer promoting a waiting request after
        // the definition changed. Queueing such a request would post it to the worker of a definition
        // the component has already left, once that definition comes back.
        let current = React.useRef def
        current.current <- def

        React.useEffect (
            (fun () ->
                let client = WebWorker.start def
                clientRef.current <- Some(def, client)

                let entries = waiting.current.ToArray()
                waiting.current.Clear()

                for entry in entries do
                    if obj.ReferenceEquals(box entry.Owner, box def) then
                        client.Dispatch entry.Req |> Promise.eitherEnd entry.Resolve entry.Reject
                    else
                        // The definition was replaced before its effect ran. useWebWorker swallows this rejection.
                        entry.Reject(WebWorker.terminationError ())

                fun () ->
                    match clientRef.current with
                    | Some(_, client) -> client.Terminate()
                    | None -> ()

                    clientRef.current <- None

                    // Entries of another definition stay for the next effect run, which posts or rejects
                    // them.
                    let mine, others =
                        waiting.current.ToArray()
                        |> Array.partition (fun entry -> obj.ReferenceEquals(box entry.Owner, box def))

                    waiting.current.Clear()
                    waiting.current.AddRange others

                    for entry in mine do
                        entry.Reject(WebWorker.terminationError ())
            ),
            [| box def |]
        )

        React.useCallback (
            (fun (req: 'Req) ->
                match clientRef.current with
                | Some(owner, client) when obj.ReferenceEquals(box owner, box def) -> client.Dispatch req
                | _ when not (obj.ReferenceEquals(box def, box current.current)) ->
                    // This callback belongs to a definition the component has left. Reject so a
                    // coalescer waiting on the request releases its slot, and never queue it.
                    Promise.reject (WebWorker.terminationError ())
                | _ ->
                    Promise.create (fun resolve reject ->
                        waiting.current.Add {
                            Owner = def
                            Req = req
                            Resolve = resolve
                            Reject = reject
                        }
                    )
            ),
            [| box def |]
        )

    type React with

        /// Starts the worker of a definition while the component is mounted and returns a function that
        /// sends one request.
        ///
        /// Pass a module-level value such as `Primes.Worker`. A definition that is created during
        /// rendering is a new value on every render and starts a new worker each time.
        ///
        /// The returned function keeps its identity while the definition stays the same. A request that
        /// arrives before the effect has started the worker for the current definition, for example during
        /// render or from the effect of a child component, is queued and posted once the effect runs. Without
        /// a Worker global it then runs on the main thread. A request queued for a definition that was
        /// replaced before its effect ran never settles, and neither does one sent after the final unmount.
        /// A function kept from an earlier render sends to the worker of its own definition whenever that
        /// worker runs, also after the component switched to another definition and back. When the component
        /// uses another definition and that worker is gone, the request is never queued and never settles.
        ///
        /// When the component unmounts or the definition changes, the hook calls Terminate on the client.
        /// That rejects the pending requests with the termination error. The returned function swallows this
        /// one rejection, so their promises stay unsettled for the life of the page and hold the
        /// continuations that await them: the code after let! r = dispatch req never runs and never fails.
        /// Any other result or error still settles the promise.
        ///
        /// Terminate cancels a request only while the worker holds it. A request whose handler already runs
        /// on the main thread, as every request does without a Worker global or after a fallback, settles
        /// normally.
        [<Hook>]
        static member useWebWorker(def: WorkerDef<'Req, 'Res>) : 'Req -> JS.Promise<'Res> =
            let core = useWebWorkerCore def

            React.useCallback (
                (fun (req: 'Req) ->
                    Promise.create (fun resolve reject ->
                        core req
                        |> Promise.eitherEnd
                            resolve
                            (fun e ->
                                if not (WebWorker.isTerminated e) then
                                    reject e
                            )
                    )
                ),
                [| box core |]
            )

        /// Sends requests to the worker of a definition and returns the state of the latest one.
        ///
        /// One request runs at a time. A request that arrives while another runs waits and replaces any
        /// request already waiting, so the worker computes fewer answers than there were calls to run when
        /// the calls outrun it. The outcome of an overtaken request is never reported.
        ///
        /// The state is None until the first run and a WorkerResult after that. A changed definition keeps
        /// the last result, and a loaded one shows as Reloading on the next run. A request still running
        /// when the definition changes is abandoned, and the state returns to what it was before that
        /// request.
        ///
        /// The returned run function keeps its identity while the definition stays the same.
        [<Hook>]
        static member useWebWorkerResult(def: WorkerDef<'Req, 'Res>) : WorkerResult<'Res> option * ('Req -> unit) =
            let dispatch = useWebWorkerCore def

            // The first item is the send function of the sender that last called run. The second is the
            // Loading or Reloading that this run wrote, cleared when a request settles. The third is the
            // last settled result.
            let state, setState =
                React.useStateWithUpdater (
                    (null, None, None): obj * WorkerResult<'Res> option * WorkerResult<'Res> option
                )

            // One flag per sender, created inside the memo. A changed definition builds a new sender and
            // the old one's flag stays false, so a late result cannot overwrite the new definition's state.
            // A flag that a useEffect armed per component would be re-armed by a StrictMode remount.
            let sender =
                React.useMemo (
                    (fun () ->
                        let active = ref false

                        let send =
                            WebWorker.latestOnly (
                                dispatch,
                                fun outcome ->
                                    match outcome with
                                    | Error e when WebWorker.isTerminated e -> ()
                                    | _ when not active.Value -> ()
                                    | Ok res ->
                                        setState (fun (owner, _, _) -> owner, None, Some(WorkerResult.Loaded res))
                                    | Error e ->
                                        setState (fun (owner, _, _) ->
                                            owner, None, Some(WorkerResult.Failed(WebWorker.errorMessage e))
                                        )
                            )

                        active, send
                    ),
                    [| box dispatch |]
                )

            let active, send = sender

            React.useEffect (
                (fun () ->
                    active.Value <- true
                    fun () -> active.Value <- false
                ),
                [| box send |]
            )

            let run =
                React.useCallback (
                    (fun (req: 'Req) ->
                        setState (fun (_, _, settled) -> box send, Some(WorkerResult.reloading settled), settled)
                        send req
                    ),
                    [| box send |]
                )

            // A Loading or Reloading shows only while the sender that wrote it is the current one. Both
            // values come out of the state as stored, so the result keeps its identity from one render to
            // the next.
            let owner, pending, settled = state

            let result =
                if pending.IsSome && obj.ReferenceEquals(owner, box send) then
                    pending
                else
                    settled

            result, run
