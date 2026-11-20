namespace Fable.Ripple.WebWorker

open Fable.Core
open Fable.Ripple
open Fable.WebWorker

/// The state of the latest request of Signal.WebWorker.map and Signal.WebWorker.mapLatest.
/// The cases need the type name (WorkerResult.Loading), so a RemoteData type of your own with the same case
/// names cannot shadow them.
[<RequireQualifiedAccess>]
type WorkerResult<'Res> =
    /// A request is running and no result has loaded since the start or since the last failure.
    | Loading
    /// A newer request is running. The value is the last result that loaded.
    | Reloading of 'Res
    /// The latest request has finished.
    | Loaded of 'Res
    /// The latest request failed. The text is the message of the handler's error. A request that could
    /// not be cloned or a failing postMessage puts its own message here instead. It is
    /// <unprintable error> when the value cannot be printed.
    | Failed of string

[<RequireQualifiedAccess>]
module Signal =

    [<RequireQualifiedAccess>]
    module WebWorker =

        /// Starts the worker of a definition and terminates it when the current scope is disposed.
        /// Outside a scope nothing disposes it, so call Terminate on the returned client.
        let start (def: WorkerDef<'Req, 'Res>) : WorkerClient<'Req, 'Res> =
            let client = Fable.WebWorker.WebWorker.start def
            Fable.Ripple.Signal.onCleanup client.Terminate
            client

        /// Sends the value of the request signal to the worker, now and after every change, and returns
        /// the state of the latest request. The worker and the subscription live as long as the current
        /// scope. Outside a scope nothing stops them, so call map inside one, for example Signal.root.
        ///
        /// A request that a newer one overtook can finish later. The signal drops its result.
        let map (def: WorkerDef<'Req, 'Res>) (request: Signal<'Req>) : Signal<WorkerResult<'Res>> =
            let client = start def
            let result = Var.create WorkerResult.Loading
            let generation = ref 0

            request
            |> Fable.Ripple.Signal.subscribe (fun req ->
                // Only the request signal may rerun this subscription. A handler that falls back to the
                // main thread runs inside it, so its reads stay untracked too.
                Fable.Ripple.Signal.untracked (fun () ->
                    generation.Value <- generation.Value + 1
                    let mine = generation.Value

                    result.Value <-
                        match result.Peek() with
                        | WorkerResult.Loaded previous
                        | WorkerResult.Reloading previous -> WorkerResult.Reloading previous
                        | WorkerResult.Loading
                        | WorkerResult.Failed _ -> WorkerResult.Loading

                    // One callback for both outcomes. Writing the result flushes Ripple's scheduler, so
                    // with a separate error continuation a subscriber that throws would overwrite a
                    // correct Loaded with its own message.
                    client.Dispatch req
                    |> Promise.result
                    |> Promise.iter (fun outcome ->
                        if mine = generation.Value then
                            match outcome with
                            | Ok res -> result.Value <- WorkerResult.Loaded res
                            | Error e when Fable.WebWorker.WebWorker.isTerminated e -> ()
                            | Error e ->
                                result.Value <- WorkerResult.Failed(Fable.WebWorker.WebWorker.errorMessage e)
                    )
                )
            )
            |> ignore

            result.Signal

        /// Like map, but at most one request is at the worker at a time. An input that arrives while a
        /// request runs waits, and a newer input replaces it, so only the latest input that arrives
        /// during one request is sent. A handler that finishes between inputs receives every input. The
        /// state follows the same transitions as map, and the outcome of an overtaken input never shows.
        ///
        /// A waiting input starts when the active request settles, and never if that request never
        /// settles. Use map when every input must reach the worker at once.
        let mapLatest (def: WorkerDef<'Req, 'Res>) (request: Signal<'Req>) : Signal<WorkerResult<'Res>> =
            let client = start def
            let result = Var.create WorkerResult.Loading

            // No disposal guard. Signal.onCleanup terminates the client, so a waiting request that starts
            // after disposal rejects without running a handler, and that error is dropped below.
            let send =
                Fable.WebWorker.WebWorker.latestOnly (
                    client.Dispatch,
                    fun outcome ->
                        match outcome with
                        | Ok res -> result.Value <- WorkerResult.Loaded res
                        | Error e ->
                            if not (Fable.WebWorker.WebWorker.isTerminated e) then
                                result.Value <- WorkerResult.Failed(Fable.WebWorker.WebWorker.errorMessage e)
                )

            request
            |> Fable.Ripple.Signal.subscribe (fun req ->
                Fable.Ripple.Signal.untracked (fun () ->
                    result.Value <-
                        match result.Peek() with
                        | WorkerResult.Loaded previous
                        | WorkerResult.Reloading previous -> WorkerResult.Reloading previous
                        | WorkerResult.Loading
                        | WorkerResult.Failed _ -> WorkerResult.Loading

                    send req
                )
            )
            |> ignore

            result.Signal
