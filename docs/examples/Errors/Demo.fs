module Errors.Demo

open Fable.Core
open Feliz
open Fable.WebWorker
open Errors

[<Emit("$0.name")>]
let private errorName (e: exn) : string = jsNative

// The handler throws: the promise rejects with the message and the client keeps its worker.
let private handlerThrows () = promise {
    let client = WebWorker.start Handlers.Sum

    try
        let! outcome =
            client.Dispatch(-5)
            |> Promise.map (fun r -> $"resolved with {r.sum}")
            |> Promise.catch (fun e -> $"rejected with \"{e.Message}\"")

        let! next = client.Dispatch 100
        let inWorker = client.InWorker()

        return
            $"Dispatch -5 {outcome}. The next request, 100, resolved with {next.sum} "
            + $"(handler in a worker: {next.inWorker}). InWorker is {inWorker}."
    finally
        client.Terminate()
}

// A function value cannot be cloned: postMessage throws and the request never reaches the worker.
let private cannotClone () = promise {
    let client = WebWorker.start Handlers.Echo

    try
        let! outcome =
            client.Dispatch(box (fun () -> 1))
            |> Promise.map (fun _ -> "resolved")
            |> Promise.catch (fun e -> $"rejected with {errorName e}")

        let! next = client.Dispatch(box 1)
        let inWorker = client.InWorker()

        return
            $"A request with a function value {outcome}. The next request ran in a worker: {next.inWorker}. "
            + $"InWorker is {inWorker}."
    finally
        client.Terminate()
}

// The worker script throws while it loads: the request still resolves, on the main thread.
let private scriptError () = promise {
    let client = WebWorker.start Broken.Worker
    let before = client.InWorker()
    let! reply = client.Dispatch 41

    return
        $"Worker script that throws on load: InWorker is {before} before the request and {client.InWorker()} after it. "
        + $"The request resolved with {reply.value} (handler in a worker: {reply.inWorker})."
}

// Terminate rejects every later request and runs no handler.
let private dispatchAfterTerminate () = promise {
    let client = WebWorker.start Handlers.Echo

    try
        let! first = client.Dispatch(box 1)
        client.Terminate()

        let! second =
            client.Dispatch(box 2)
            |> Promise.map (fun _ -> "resolved")
            |> Promise.catch (fun e ->
                if WebWorker.isTerminated e then
                    "rejected with the termination error"
                else
                    "rejected"
            )

        return
            $"The first request ran in a worker: {first.inWorker}. After Terminate, InWorker is {client.InWorker()} and the second request {second}."
    finally
        // A second Terminate does nothing. This one matters when the first request rejects.
        client.Terminate()
}

[<ReactComponent>]
let ErrorsDemo () =
    let outcome, setOutcome = React.useState "Press a button."
    let busy, setBusy = React.useState false

    let run (case: unit -> JS.Promise<string>) =
        setBusy true

        case ()
        |> Promise.catch (fun e -> $"The case failed: {e.Message}")
        |> Promise.iter (fun text ->
            setOutcome text
            setBusy false
        )

    let caseButton (label: string) (case: unit -> JS.Promise<string>) =
        Html.button [
            prop.text label
            prop.disabled busy
            prop.onClick (fun _ -> run case)
        ]

    Html.div [
        Html.div [
            prop.style [ style.display.flex; style.flexWrap.wrap; style.gap 12 ]
            prop.children [
                caseButton "Handler throws" handlerThrows
                caseButton "Request cannot be cloned" cannotClone
                caseButton "Worker script fails to load" scriptError
                caseButton "Dispatch after Terminate" dispatchAfterTerminate
            ]
        ]
        Html.p [ prop.text outcome ]
    ]
