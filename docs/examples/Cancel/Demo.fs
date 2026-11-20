module Cancel.Demo

open Fable.Core
open Fable.WebWorker
open Feliz
open Cancel

[<Emit("performance.now()")>]
let private now () : float = jsNative

type private Status =
    | Idle
    | Running of job: int
    | Cancelled of job: int
    | Finished of job: int * count: int * ms: int * inWorker: bool

[<ReactComponent>]
let CancelDemo () =
    let status, setStatus = React.useState Idle
    let workersStarted, setWorkersStarted = React.useStateWithUpdater 0
    let text, setText = React.useState ""
    let client = React.useRef None
    let jobCount = React.useRef 0
    // The number of the job whose result counts. Cancelling sets it to 0.
    let active = React.useRef 0

    let startClient () =
        client.current <- Some(WebWorker.start LongJob.Worker)
        setWorkersStarted (fun n -> n + 1)

    React.useEffect (
        (fun () ->
            startClient ()

            fun () ->
                client.current |> Option.iter (fun c -> c.Terminate())
                client.current <- None
        ),
        [||]
    )

    let start () =
        jobCount.current <- jobCount.current + 1
        let job = jobCount.current
        active.current <- job
        let started = now ()
        setStatus (Running job)

        promise {
            try
                let! reply = client.current.Value.Dispatch 10000000

                // Terminate rejects a job that runs in a worker, so a cancelled one skips this. A
                // handler that already runs on the main thread cannot be cancelled and its result
                // still arrives, so the job number discards it.
                if active.current = job then
                    setStatus (Finished(job, reply.count, int (now () - started), reply.inWorker))
            with e when WebWorker.isTerminated e ->
                ()
        }
        |> Promise.start

    let cancel (job: int) =
        active.current <- 0
        client.current |> Option.iter (fun c -> c.Terminate())
        startClient ()
        setStatus (Cancelled job)

    let running =
        match status with
        | Running _ -> true
        | _ -> false

    Html.div [
        Html.div [
            prop.style [
                style.display.flex
                style.flexWrap.wrap
                style.alignItems.center
                style.gap 12
            ]
            prop.children [
                Html.button [
                    prop.text "Start a job"
                    prop.disabled running
                    prop.onClick (fun _ -> start ())
                ]
                Html.button [
                    prop.text "Cancel"
                    prop.disabled (not running)
                    prop.onClick (fun _ ->
                        match status with
                        | Running job -> cancel job
                        | _ -> ()
                    )
                ]
                Html.input [
                    prop.placeholder "Type while a job runs"
                    prop.value text
                    prop.onChange (fun (v: string) -> setText v)
                ]
            ]
        ]
        Html.p [
            prop.text (
                match status with
                | Idle -> "No job yet."
                | Running job -> $"Job {job} is counting the primes below 10,000,000."
                | Cancelled job -> $"Job {job} was cancelled. Its worker was terminated."
                | Finished(job, count, ms, inWorker) ->
                    $"Job {job} finished: {count} primes in {ms} ms. The handler ran in a worker: {inWorker}."
            )
        ]
        Html.p [ prop.text $"Workers started so far: {workersStarted}." ]
    ]
