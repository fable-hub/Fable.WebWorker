module Main

open Expecto
open SharedTask

[<Tests>]
let tests =
    testList "Summary.handle on .NET" [
        testTask "summarizes the values" {
            let! (result: Summary.Stats) =
                Summary.handle {
                    Values = [ 1.0; 2.0; 6.0 ]
                    DelayMs = 0
                }

            Expect.equal result.Count 3 "count"
            Expect.floatClose Accuracy.high result.Mean 3.0 "mean"
            Expect.floatClose Accuracy.high result.Max 6.0 "max"
        }

        testTask "faults the task on an empty list" {
            let! message = task {
                try
                    let! _ = Summary.handle { Values = []; DelayMs = 0 }
                    return "no error"
                with e ->
                    return e.Message
            }

            Expect.equal message "Values must not be empty." "message"
        }
    ]
