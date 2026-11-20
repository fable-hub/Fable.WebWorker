module Main

open System
open Fable.Core
open Feliz
open Fable.WebWorker
open MyApp

// ---- Browser helpers ----

[<Emit("performance.now()")>]
let now () : float = jsNative

[<Emit("requestAnimationFrame($0)")>]
let requestFrame (callback: float -> unit) : unit = jsNative

[<Emit("new Promise(resolve => requestAnimationFrame(() => resolve()))")>]
let nextFrame () : JS.Promise<unit> = jsNative

[<Emit("(() => { const original = console[$0]; console[$0] = (...args) => { original.apply(console, args); if (typeof args[0] === 'string' && args[0].startsWith('Fable.WebWorker:')) $1($0 + ': ' + args[0]); }; })()")>]
let private hookConsole (level: string) (onMessage: string -> unit) : unit = jsNative

[<Emit("$0.name")>]
let errorName (e: exn) : string = jsNative

// ---- Console mirror (panel F) ----

module ConsoleMirror =
    let mutable messages: string list = []
    let mutable onChange: string list -> unit = ignore

    let add (message: string) =
        messages <- messages @ [ message ]
        onChange messages

    let clear () =
        messages <- []
        onChange messages

hookConsole "error" ConsoleMirror.add
hookConsole "warn" ConsoleMirror.add

// ---- Frame ticker (panel A) ----

module Ticker =
    let mutable lastFrame = 0.0
    let mutable longestGap = 0.0
    let mutable frames = 0
    let mutable sampleStart = 0.0

    let rec onFrame (time: float) =
        if lastFrame > 0.0 then
            longestGap <- max longestGap (time - lastFrame)

        lastFrame <- time
        frames <- frames + 1
        requestFrame onFrame

    let start () =
        sampleStart <- now ()
        requestFrame onFrame

    let resetGap () = longestGap <- 0.0

    /// Frames per second since the previous call.
    let sampleFps () =
        let t = now ()
        let fps = float frames * 1000.0 / (t - sampleStart)
        frames <- 0
        sampleStart <- t
        fps

Ticker.start ()

// ---- Definitions and clients ----

// The same handler as Primes.Worker, called on the main thread.
let mainThreadPrimes = { Primes.Worker with Ctor = None }
let mainThreadEcho = { Echo.Worker with Ctor = None }

// The count buttons in A and panel E use React.useWebWorker. strictClient (the number buttons in C) and the other cases use
// WebWorker.start, because they read InWorker, call Terminate or start a variable number of clients.
let strictClient = WebWorker.start Strict.Worker

// ---- Layout helpers ----

let panel (title: string) (explanation: string) (body: ReactElement list) =
    Html.section [
        prop.className "panel"
        prop.children [ Html.h2 title; Html.p explanation; yield! body ]
    ]

let resultArea (text: string) =
    Html.pre [ prop.className "result"; prop.text text ]

let actionButton (label: string) (disabled: bool) (onClick: unit -> unit) =
    Html.button [
        prop.text label
        prop.disabled disabled
        prop.onClick (fun _ -> onClick ())
    ]

let limitInput (value: string) (setValue: string -> unit) =
    Html.label [
        prop.children [
            Html.text "Limit "
            Html.input [
                prop.type'.number
                prop.value value
                prop.onChange (fun (v: string) -> setValue v)
            ]
        ]
    ]

/// Keeps the newest lines of a result area. The text is the placeholder until the first line arrives.
[<Hook>]
let useLog () =
    let lines, setLines = React.useStateWithUpdater ([]: string list)

    let add (line: string) =
        setLines (fun old -> line :: old |> List.truncate 8)

    (if lines.IsEmpty then
         "Press a button."
     else
         String.concat "\n" lines),
    add

/// Runs a case, a function that returns the line to show, and adds that line to the log.
let showCase (add: string -> unit) (case: unit -> JS.Promise<string>) =
    case ()
    |> Promise.catch (fun e -> $"The case failed: {e.Message}")
    |> Promise.iter add

let showMs (ms: float) = $"{int (round ms)} ms"

/// The state that panels A and B share: the limit box, the result area and a busy flag. A job
/// that rejects shows its message in the result area, and the busy flag always goes back to false.
[<Hook>]
let useLimitRun () =
    let limit, setLimit = React.useState "10000000"
    let result, setResult = React.useState "Press a button."
    let busy, setBusy = React.useState false

    let exec (label: string) (job: unit -> JS.Promise<string>) =
        setBusy true
        setResult $"{label}: running..."

        promise {
            try
                let! text = job ()
                setResult text
            with e ->
                setResult $"{label} failed: {e.Message}"

            setBusy false
        }
        |> Promise.start

    let execWithLimit (label: string) (job: int -> JS.Promise<string>) =
        match Int32.TryParse limit with
        | true, n -> exec label (fun () -> job n)
        | _ -> setResult "The limit must be a whole number."

    {|
        Limit = limit
        SetLimit = setLimit
        Result = result
        Busy = busy
        Exec = exec
        ExecWithLimit = execWithLimit
    |}

// ---- A. Responsiveness ----

[<ReactComponent>]
let FrameTicker () =
    let fps, setFps = React.useState 0
    let gap, setGap = React.useState 0.0

    React.useEffect (
        (fun () ->
            let timer =
                JS.setInterval
                    (fun () ->
                        setFps (int (round (Ticker.sampleFps ())))
                        setGap Ticker.longestGap
                    )
                    500

            fun () -> JS.clearInterval timer
        ),
        [||]
    )

    Html.div [
        prop.className "ticker"
        prop.text $"{fps} frames per second, longest frame gap since the last count: {showMs gap}"
    ]

let countPrimes (label: string) (dispatch: int -> JS.Promise<{| count: int; inWorker: bool |}>) (limit: int) = promise {
    // Two frames let the browser paint the status before a main thread run blocks the page.
    do! nextFrame ()
    do! nextFrame ()
    Ticker.resetGap ()
    let started = now ()
    let! reply = dispatch limit
    let elapsed = now () - started
    // The ticker records a frozen page on the first frame after the run.
    do! nextFrame ()

    return
        String.concat "\n" [
            $"{label}: {reply.count} primes below {limit}"
            $"Handler ran in a worker: {reply.inWorker}"
            $"Elapsed: {showMs elapsed}"
            $"Longest frame gap during the run: {showMs Ticker.longestGap}"
        ]
}

let firstReply () = promise {
    let client = WebWorker.start Primes.Worker
    let started = now ()
    let! _ = client.Dispatch 2
    client.Terminate()

    return $"First reply of a fresh client: {showMs (now () - started)}"
}

[<ReactComponent>]
let ResponsivenessPanel () =
    let run = useLimitRun ()
    let dispatchWorker = React.useWebWorker Primes.Worker
    let dispatchMainThread = React.useWebWorker mainThreadPrimes

    panel
        "A. Responsiveness"
        "The worker count leaves the frame ticker running. The main thread count freezes it for the length of the run."
        [
            FrameTicker()
            limitInput run.Limit run.SetLimit
            Html.div [
                prop.className "buttons"
                prop.children [
                    actionButton
                        "Count in the worker"
                        run.Busy
                        (fun () -> run.ExecWithLimit "Worker" (countPrimes "Worker" dispatchWorker))
                    actionButton
                        "Count on the main thread"
                        run.Busy
                        (fun () -> run.ExecWithLimit "Main thread" (countPrimes "Main thread" dispatchMainThread))
                    actionButton
                        "Time the first reply of a fresh client"
                        run.Busy
                        (fun () -> run.Exec "First reply" firstReply)
                ]
            ]
            resultArea run.Result
        ]

// ---- B. Several requests ----

/// Sends four requests spread over fresh clients. The clients answer one request of limit 2 first,
/// so the timing excludes the worker start.
let fourRequests (clientCount: int) (limit: int) = promise {
    let clients = Array.init clientCount (fun _ -> WebWorker.start Primes.Worker)
    let! _ = Promise.all (clients |> Array.map (fun c -> c.Dispatch 2))
    let started = now ()

    let! finishes =
        Promise.all [|
            for i in 0..3 ->
                clients.[i % clientCount].Dispatch limit
                |> Promise.map (fun _ -> now () - started)
        |]

    let total = now () - started
    clients |> Array.iter (fun c -> c.Terminate())

    let lines = [
        for i in 0..3 -> $"Request {i + 1} finished after {showMs finishes.[i]}"
    ]

    return String.concat "\n" (lines @ [ $"Total: {showMs total}" ])
}

[<ReactComponent>]
let SeveralRequestsPanel () =
    let run = useLimitRun ()

    panel
        "B. Several requests"
        "One client answers its requests one after another. Four clients run them in parallel in four workers."
        [
            limitInput run.Limit run.SetLimit
            Html.div [
                prop.className "buttons"
                prop.children [
                    actionButton
                        "4 requests, 1 client"
                        run.Busy
                        (fun () -> run.ExecWithLimit "1 client" (fourRequests 1))
                    actionButton
                        "4 requests, 4 clients"
                        run.Busy
                        (fun () -> run.ExecWithLimit "4 clients" (fourRequests 4))
                ]
            ]
            resultArea run.Result
        ]

// ---- C. Errors ----

let strictCase (n: int) = promise {
    try
        let! sum = strictClient.Dispatch n
        return $"Dispatch {n}: resolved with {sum}. InWorker is {strictClient.InWorker()}."
    with e ->
        return $"Dispatch {n}: rejected with \"{e.Message}\". InWorker is {strictClient.InWorker()}."
}

let cloneCase () = promise {
    let client = WebWorker.start Echo.Worker
    // A function value cannot cross postMessage.
    let! outcome =
        client.Dispatch(box (fun () -> 1))
        |> Promise.map (fun _ -> "resolved")
        |> Promise.catch (fun e -> $"rejected with {errorName e}")

    let! next = client.Dispatch(box 1)
    let inWorker = client.InWorker()
    client.Terminate()

    return
        $"Request with a function value: {outcome}. InWorker is {inWorker}. "
        + $"The next request ran in a worker: {next.inWorker}."
}

[<ReactComponent>]
let ErrorsPanel () =
    let log, add = useLog ()

    panel
        "C. Errors"
        "A handler that throws and a request that cannot be cloned both reject the promise. The client keeps its worker and answers the next request."
        [
            Html.div [
                prop.className "buttons"
                prop.children [
                    actionButton "Dispatch 100" false (fun () -> showCase add (fun () -> strictCase 100))
                    actionButton "Dispatch -5" false (fun () -> showCase add (fun () -> strictCase -5))
                    actionButton "Dispatch a function value" false (fun () -> showCase add cloneCase)
                ]
            ]
            resultArea log
        ]

// ---- D. Fallbacks ----

let terminateCase () = promise {
    let client = WebWorker.start Echo.Worker
    let before = client.InWorker()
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
        $"Terminate: InWorker {before} before and {client.InWorker()} after. "
        + $"The first request ran in a worker: {first.inWorker}. The request after Terminate {second}."
}

let mainThreadCase () = promise {
    let client = WebWorker.start mainThreadEcho
    let! reply = client.Dispatch(box 1)

    return $"Main thread definition: InWorker {client.InWorker()}. Handler in a worker: {reply.inWorker}."
}

let brokenCase () = promise {
    let client = WebWorker.start Broken.Worker
    let before = client.InWorker()
    let! reply = client.Dispatch 41
    client.Terminate()

    return
        $"Worker module that throws: InWorker {before} before and {client.InWorker()} after. "
        + $"Result {reply.value}, handler in a worker: {reply.inWorker}."
}

[<ReactComponent>]
let FallbacksPanel () =
    let log, add = useLog ()

    panel
        "D. Fallbacks"
        "The Terminate case ends with a rejected request. The other cases end with the handler running on the main thread, and the last one also writes a message to the console panel."
        [
            Html.div [
                prop.className "buttons"
                prop.children [
                    actionButton "Terminate, then dispatch" false (fun () -> showCase add terminateCase)
                    actionButton "Main thread definition" false (fun () -> showCase add mainThreadCase)
                    actionButton "Worker module that throws" false (fun () -> showCase add brokenCase)
                ]
            ]
            resultArea log
        ]

// ---- E. React hook ----

type ToggleDef = WorkerDef<int, {| value: int; inWorker: bool |}>

[<ReactComponent>]
let HookRunner (name: string, def: ToggleDef) =
    let dispatch = React.useWebWorker def
    let reply, setReply = React.useState "No request yet."

    Html.div [
        actionButton
            "Send 7"
            false
            (fun () ->
                dispatch 7
                |> Promise.iter (fun r -> setReply $"{name}: value {r.value}, handler ran in a worker: {r.inWorker}")
            )
        resultArea reply
    ]

[<ReactComponent>]
let HookPanel () =
    let useSquare, setUseSquare = React.useState false
    let mounted, setMounted = React.useState true

    panel
        "E. React hook"
        "React.useWebWorker starts a worker while the component is mounted. In the browser devtools, watch the worker list under Sources or Application: switching the definition replaces the worker and unmounting removes it."
        [
            Html.div [
                prop.className "buttons"
                prop.children [
                    actionButton
                        (if useSquare then
                             "Switch to Toggle.Double"
                         else
                             "Switch to Toggle.Square")
                        false
                        (fun () -> setUseSquare (not useSquare))
                    actionButton (if mounted then "Unmount" else "Mount") false (fun () -> setMounted (not mounted))
                ]
            ]
            if mounted then
                if useSquare then
                    HookRunner("Toggle.Square", Toggle.Square)
                else
                    HookRunner("Toggle.Double", Toggle.Double)
            else
                resultArea "Unmounted."
        ]

// ---- F. Console ----

[<ReactComponent>]
let ConsolePanel () =
    let messages, setMessages = React.useState ConsoleMirror.messages

    React.useEffect (
        (fun () ->
            ConsoleMirror.onChange <- setMessages
            setMessages ConsoleMirror.messages
            fun () -> ConsoleMirror.onChange <- ignore
        ),
        [||]
    )

    panel
        "F. Console"
        "Every console.error and console.warn message that starts with \"Fable.WebWorker:\" appears here. The original console output stays."
        [
            actionButton "Clear" false ConsoleMirror.clear
            Html.ul [
                prop.className "console"
                prop.children [ for m in messages -> Html.li [ prop.text m ] ]
            ]
        ]

[<ReactComponent>]
let App () =
    Html.main [
        Html.h1 "Fable.WebWorker playground"
        ResponsivenessPanel()
        SeveralRequestsPanel()
        ErrorsPanel()
        FallbacksPanel()
        HookPanel()
        ConsolePanel()
    ]

ReactDOM.createRoot(Browser.Dom.document.getElementById "root").render(App())
