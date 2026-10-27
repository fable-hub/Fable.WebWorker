module Page

open Fable.WebWorker

let start (def: WorkerDef<'Req, 'Res>) : WorkerClient<'Req, 'Res> = WebWorker.start def
