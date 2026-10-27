module MainWith

open Fable.Core.JS

// Page that imports the inline helper module, so its own definitions run on the page.
Report.publish (
    promise {
        let! a = Page.ask "A" Inline.A
        let! b = Page.ask "B" InlineOther.B
        let! aMk = Page.ask "AMk" Inline.AMk
        let! bMk = Page.ask "BMk" InlineOther.BMk
        return box [| a; b; aMk; bMk |]
    }
)
