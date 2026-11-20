namespace Feliz

open Fable.Core
open Fable.WebWorker

[<AutoOpen>]
module UseWebWorker =

    // A handler written in JavaScript or TypeScript may return a plain value.
    [<Emit("Promise.resolve($0)")>]
    let private asPromise (p: JS.Promise<'T>) : JS.Promise<'T> = jsNative

    type React with

        /// Starts the worker of a definition while the component is mounted and returns the definition
        /// together with a function that sends one request.
        ///
        /// Pass a module-level value such as `Primes.Worker`. A definition that is created during
        /// rendering is a new value on every render and starts a new worker each time.
        ///
        /// The returned function keeps its identity while the definition stays the same. A request that
        /// arrives before the effect has started the worker for the current definition, or after the client
        /// fell back to the main thread, runs the handler on the main thread. A handler that throws
        /// synchronously gives a rejected promise.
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

            React.useEffect (
                (fun () ->
                    clientRef.current <- Some(def, WebWorker.start def)

                    fun () ->
                        match clientRef.current with
                        | Some(_, client) -> client.Terminate()
                        | None -> ()

                        clientRef.current <- None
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
                                // The ref still holds the client of the previous definition until the effect
                                // cleanup runs, and that cleanup terminates it.
                                try
                                    asPromise (def.Handle req)
                                with e ->
                                    Promise.reject e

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
