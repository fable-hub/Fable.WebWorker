module Fractal.Mandelbrot

open Fable.Core
open Fable.WebWorker

/// A band of the picture: the complex number at its top left corner, the size of one pixel and the iteration limit.
type Tile = {|
    x0: float
    y0: float
    scale: float
    width: int
    height: int
    maxIter: int
|}

/// The RGBA bytes of a tile, and whether the handler ran in a worker.
type Reply = {| pixels: byte[]; inWorker: bool |}

let private iterations (cx: float) (cy: float) (maxIter: int) =
    let mutable x = 0.0
    let mutable y = 0.0
    let mutable n = 0

    while n < maxIter && x * x + y * y <= 4.0 do
        let next = x * x - y * y + cx
        y <- 2.0 * x * y + cy
        x <- next
        n <- n + 1

    n

let private channel (n: int) (phase: float) =
    byte (int (128.0 + 127.0 * sin (float n * 0.12 + phase)))

// RGBA bytes, row by row. Points inside the set are black.
let private render (tile: Tile) =
    let pixels = Array.zeroCreate<byte>(tile.width * tile.height * 4)

    for row in 0 .. tile.height - 1 do
        for col in 0 .. tile.width - 1 do
            let n =
                iterations (tile.x0 + float col * tile.scale) (tile.y0 + float row * tile.scale) tile.maxIter

            let i = (row * tile.width + col) * 4

            if n < tile.maxIter then
                pixels.[i] <- channel n 4.0
                pixels.[i + 1] <- channel n 5.2
                pixels.[i + 2] <- channel n 1.0

            pixels.[i + 3] <- 255uy

    pixels

// The reply says where the handler ran, so the page can show it.
let Worker =
    WebWorker.define (fun (tile: Tile) -> promise {
        return {|
            pixels = render tile
            inWorker = WebWorker.isWorkerScope ()
        |}
    })
