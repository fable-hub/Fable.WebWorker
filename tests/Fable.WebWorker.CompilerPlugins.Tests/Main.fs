module Main

open Expecto

[<Tests>]
let tests =
    testList "Placeholder" [
        testCase "the test runner runs"
        <| fun () -> Expect.equal (1 + 1) 2 "arithmetic holds"
    ]
