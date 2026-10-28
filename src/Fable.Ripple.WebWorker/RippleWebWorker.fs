namespace Fable.Ripple.WebWorker

open Fable.Core
open Fable.Ripple
open Fable.WebWorker

/// The state of the latest request of Signal.WebWorker.map.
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
    /// The latest request failed. The text is the message of the handler's error.
    | Failed of string

[<RequireQualifiedAccess>]
module Signal =

    [<RequireQualifiedAccess>]
    module WebWorker =

        /// The message of an Error, or the text of any other rejection value.
        [<Emit("($0 instanceof Error ? String($0.message) : String($0))")>]
        let private messageOf (error: obj) : string = jsNative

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

                    client.Dispatch req
                    |> Promise.eitherEnd
                        (fun res ->
                            if mine = generation.Value then
                                result.Value <- WorkerResult.Loaded res
                        )
                        (fun e ->
                            if mine = generation.Value then
                                result.Value <- WorkerResult.Failed(messageOf (box e))
                        )
                )
            )
            |> ignore

            result.Signal
