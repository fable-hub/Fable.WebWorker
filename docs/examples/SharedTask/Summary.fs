module SharedTask.Summary

// No define, no JS.Promise and no Fable reference in this file, so a .NET project can compile it.

open System.Threading.Tasks

/// What the caller sends. DelayMs is a pause that stands for a slow lookup.
type Request = { Values: float list; DelayMs: int }

/// What the handler returns.
type Stats = { Count: int; Mean: float; Max: float }

/// Waits DelayMs milliseconds, then summarizes Values.
let handle (req: Request) : Task<Stats> = task {
    if List.isEmpty req.Values then
        failwith "Values must not be empty."

    do! Task.Delay req.DelayMs

    return {
        Count = List.length req.Values
        Mean = List.average req.Values
        Max = List.max req.Values
    }
}
