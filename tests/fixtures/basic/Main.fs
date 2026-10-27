module Main

open Fable.WebWorker

let client = WebWorker.start AppWorker.Worker
