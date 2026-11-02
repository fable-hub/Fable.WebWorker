module ElmishRecipe.TextStats

open System
open Fable.Core
open Fable.WebWorker
open ElmishRecipe.Requests

let private wordsOf (text: string) : string[] =
    text.Split([| ' '; '\t'; '\r'; '\n' |], StringSplitOptions.RemoveEmptyEntries)

let private longest (words: string[]) : string =
    if Array.isEmpty words then
        ""
    else
        words |> Array.maxBy (fun w -> w.Length)

// The running total lives in this copy of the module. A worker has its own copy, and so does the page,
// whose copy the handler uses after a fallback to the main thread.
let mutable private total = 0

// One definition answers every case of Request, and every case returns an Answer.
let Worker =
    WebWorker.define (fun (request: Request) -> promise {
        let reply =
            match request with
            | Count text ->
                let words = (wordsOf text).Length
                total <- total + words
                Counted(words, total)
            | Summarize sample ->
                let words = wordsOf sample.Body

                Summarized {
                    Title = sample.Title
                    Words = words.Length
                    Longest = longest words
                }
            | Reset ->
                total <- 0
                Cleared

        return {
            Reply = reply
            InWorker = WebWorker.isWorkerScope ()
        }
    })
