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

    type React with

        /// Starts the worker of a definition while the component is mounted and returns the definition
        /// together with a function that sends one request.
        ///
        /// Pass a module-level value such as `Primes.Worker`. A definition that is created during
        /// rendering is a new value on every render and starts a new worker each time.
        ///
        /// The returned function keeps its identity while the definition stays the same. A request that
        /// arrives before the effect has started the worker for the current definition, for example during
        /// render or from the effect of a child component, is queued and posted once the effect runs. Without
        /// a Worker global it then runs on the main thread. A request queued for a definition that was
        /// replaced before its effect ran never settles, and neither does one sent after the final unmount.
        ///
        /// When the component unmounts or the definition changes, the hook calls Terminate on the client.
        /// That rejects the pending requests with the termination error. The returned function swallows this
        /// one rejection, so their promises stay unsettled for the life of the page and hold the
        /// continuations that await them: the code after let! r = dispatch req never runs and never fails.
        /// Any other result or error still settles the promise.
        [<Hook>]
        static member useWebWorker(def: WorkerDef<'Req, 'Res>) : WorkerDef<'Req, 'Res> * ('Req -> JS.Promise<'Res>) =
            let clientRef =
                React.useRef<(WorkerDef<'Req, 'Res> * WorkerClient<'Req, 'Res>) option> None

            let waiting = React.useRef (ResizeArray<Waiting<'Req, 'Res>>())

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
                            // The definition was replaced before its effect ran. The core settles the request
                            // and the wrapper of the dispatch function swallows the rejection.
                            entry.Reject(WebWorker.terminationError ())

                    fun () ->
                        match clientRef.current with
                        | Some(_, client) -> client.Terminate()
                        | None -> ()

                        clientRef.current <- None

                        // Entries of another definition stay for the next effect run, which posts or rejects them.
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

            let dispatch =
                React.useCallback (
                    (fun (req: 'Req) ->
                        let sent =
                            match clientRef.current with
                            | Some(owner, client) when obj.ReferenceEquals(box owner, box def) -> client.Dispatch req
                            | _ ->
                                Promise.create (fun resolve reject ->
                                    waiting.current.Add {
                                        Owner = def
                                        Req = req
                                        Resolve = resolve
                                        Reject = reject
                                    }
                                )

                        Promise.create (fun resolve reject ->
                            sent
                            |> Promise.eitherEnd
                                resolve
                                (fun e ->
                                    if not (WebWorker.isTerminated e) then
                                        reject e
                                )
                        )
                    ),
                    [| box def |]
                )

            def, dispatch
