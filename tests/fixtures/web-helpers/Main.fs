module Main

open Fable.Core.JS

let wrapped =
    Wrapper.wrap (fun (x: int) -> promise { return Probe.here "wrapped" (x + 3) })

// Page for the non-inline wrapper and the wrapper with a single use.
Report.publish (
    promise {
        let! a = Page.ask "A" Helper.A
        let! b = Page.ask "B" Other.B
        let! w = Page.ask "wrapped" wrapped
        return box [| a; b; w |]
    }
)
