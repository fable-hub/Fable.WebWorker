module MainWithout

open Fable.Core.JS

// Page that uses the inlined definitions only. The inline helper module is not imported here.
Report.publish (
    promise {
        let! b = Page.ask "B" InlineOther.B
        let! bMk = Page.ask "BMk" InlineOther.BMk
        return box [| b; bMk |]
    }
)
