module InlineOther

open Fable.Core.JS

let B = Inline.mkK 2

let BMk =
    Inline.mk (fun (x: int) -> promise { return Probe.here "inlineMkB" (x + 200) })
