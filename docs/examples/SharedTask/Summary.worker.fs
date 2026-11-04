module SharedTask.SummaryWorker

open Fable.WebWorker

let Worker = WebWorker.defineTask Summary.handle
