module SharedCode.Shared

// No define and no DOM code in this file. The worker file and the page both reference it.

/// What the page sends.
type Request = { Samples: int; Seed: int }

/// What the worker returns.
type Summary = { Count: int; Mean: float; Max: float }

let maxSamples = 2000000

/// The reason a request is invalid, or None. The page calls it to disable the button, and the worker
/// calls it again, so the rule holds even when a caller skips the page check.
let check (req: Request) : string option =
    if req.Samples < 1 then
        Some "Samples must be at least 1."
    elif req.Samples > maxSamples then
        Some $"Samples must not exceed {maxSamples}."
    else
        None

let describe (summary: Summary) : string =
    let mean = summary.Mean.ToString "F4"
    let biggest = summary.Max.ToString "F4"
    $"{summary.Count} samples, mean {mean}, max {biggest}"
