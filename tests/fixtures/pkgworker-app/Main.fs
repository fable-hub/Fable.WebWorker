module Main

open Fable.WebWorker

let client = WebWorker.start LibWorker.Worker
