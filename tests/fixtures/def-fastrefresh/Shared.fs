module Shared

// PascalCase exports make Fast Refresh treat the compiled module as a component module.
type Point = { X: int; Y: int }

let Twice (n: int) = n * 2

let Describe (p: Point) =
    "point " + string p.X + "," + string p.Y
