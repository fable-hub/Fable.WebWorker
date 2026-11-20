module Fable.Ripple.WebWorker.ComponentTests.Main

open Scriptorium.Nib.Browser

open type Scriptorium.Nib.Browser.UserEvents
open type Fable.Ripple.Dom.Test.RippleDomTest
open type Scriptorium.Quill.Runner
open type Scriptorium.Quill.Test

do setup "out/Components.fs"

[<EntryPoint>]
let main _ =
    let state (root: Glutinum.Playwright.Locator) = root.locator "#state"

    runTests (
        testList (
            "Fable.Ripple.WebWorker",
            [
                testComponent (
                    "start terminates its worker when the scope is disposed",
                    "StartScope",
                    fun root -> promise {
                        do! assertLocator (root.locator "#created") (haveText "1")
                        do! assertLocator (root.locator "#terminated") (haveText "0")
                        do! click (root.locator "#hide")
                        do! assertLocator (root.locator "#terminated") (haveText "1")
                    }
                )

                testComponent (
                    "map shows Loading, then Loaded, then Reloading with the previous value on a request change",
                    "MapRequest",
                    fun root -> promise {
                        do! assertLocator (state root) (haveText "Loading")
                        do! click (root.locator "#release-oldest")
                        do! assertLocator (state root) (haveText "Loaded result 1")
                        do! assertLocator (root.locator "#doubled") (haveText "2")
                        do! click (root.locator "#send-4")
                        do! assertLocator (state root) (haveText "Reloading result 1")
                        do! click (root.locator "#release-oldest")
                        do! assertLocator (state root) (haveText "Loaded result 4")
                    }
                )

                testComponent (
                    "a result that a newer request overtook is dropped",
                    "MapRequest",
                    fun root -> promise {
                        do! click (root.locator "#release-oldest")
                        do! assertLocator (state root) (haveText "Loaded result 1")
                        do! click (root.locator "#send-5")
                        do! click (root.locator "#send-6")
                        do! assertLocator (root.locator "#pending") (haveText "2")
                        do! click (root.locator "#release-newest")
                        do! assertLocator (state root) (haveText "Loaded result 6")
                        do! click (root.locator "#release-oldest")
                        // The overtaken request is the third reply. After it the state must still show result 6.
                        do! assertLocator (root.locator "#replies") (haveText "3")
                        do! assertLocator (state root) (haveText "Loaded result 6")
                    }
                )

                testComponent (
                    "a rejecting handler gives Failed with its message, and the next request loads again",
                    "MapRequest",
                    fun root -> promise {
                        do! click (root.locator "#release-oldest")
                        do! assertLocator (state root) (haveText "Loaded result 1")
                        do! click (root.locator "#send-fail")
                        do! click (root.locator "#release-oldest")
                        do! assertLocator (state root) (haveText "Failed negative request")
                        do! click (root.locator "#send-4")
                        do! assertLocator (state root) (haveText "Loading")
                        do! click (root.locator "#release-oldest")
                        do! assertLocator (state root) (haveText "Loaded result 4")
                    }
                )

                testComponent (
                    "disposing the scope with a pending request leaves the state at Loading",
                    "MapScope",
                    fun root -> promise {
                        do! click (root.locator "#hide")
                        do! assertLocator (root.locator "#terminated") (haveText "1")
                        do! click (root.locator "#read-state")
                        do! assertLocator (root.locator "#last-state") (haveText "Loading")
                    }
                )

                testComponent (
                    "mapLatest sends only the first and the newest input of a burst",
                    "MapLatestRequest",
                    fun root -> promise {
                        do! click (root.locator "#send-4")
                        do! click (root.locator "#send-5")
                        do! click (root.locator "#send-6")
                        do! assertLocator (root.locator "#pending") (haveText "1")
                        do! assertLocator (state root) (haveText "Loading")
                        do! click (root.locator "#release-oldest")
                        // The reply to the initial request is dropped and request 6 is posted next.
                        do! assertLocator (root.locator "#replies") (haveText "1")
                        do! assertLocator (root.locator "#pending") (haveText "1")
                        do! assertLocator (state root) (haveText "Loading")
                        do! click (root.locator "#release-oldest")
                        do! assertLocator (root.locator "#replies") (haveText "2")
                        do! assertLocator (state root) (haveText "Loaded result 6")
                    }
                )

                testComponent (
                    "mapLatest runs no handler for a waiting input after the scope is disposed",
                    "MapLatestScope",
                    fun root -> promise {
                        do! assertLocator (root.locator "#handler-calls") (haveText "1")
                        do! click (root.locator "#send-2")
                        do! click (root.locator "#hide")
                        do! click (root.locator "#release-local")
                        do! click (root.locator "#read-state")
                        do! assertLocator (root.locator "#handler-calls") (haveText "1")
                        do! assertLocator (root.locator "#last-state") (haveText "Loading")
                    }
                )

                testComponent (
                    "a rejection value that cannot be printed gives Failed instead of staying at Loading",
                    "MapUnprintable",
                    fun root -> promise { do! assertLocator (state root) (haveText "Failed <unprintable error>") }
                )
            ]
        )
    )
