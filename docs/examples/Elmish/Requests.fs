module ElmishRecipe.Requests

// No define and no DOM code in this file. The worker file and the page both reference it.

/// A titled text.
type Sample = { Title: string; Body: string }

/// What the program sends to the worker. Each case is one operation.
type Request =
    | Count of string
    | Summarize of Sample
    | Reset

/// The result of Summarize.
type Summary = {
    Title: string
    Words: int
    Longest: string
}

/// What the worker returns. Each case answers one case of Request.
type Reply =
    | Counted of words: int * total: int
    | Summarized of Summary
    | Cleared

/// The reply together with where the handler ran.
type Answer = { Reply: Reply; InWorker: bool }

let describe (reply: Reply) : string =
    match reply with
    | Counted(words, total) -> $"{words} words, {total} counted since the last reset"
    | Summarized s when s.Words = 0 -> $"\"{s.Title}\" has no words"
    | Summarized s -> $"\"{s.Title}\" has {s.Words} words, the longest is \"{s.Longest}\""
    | Cleared -> "The running total is back to 0"
