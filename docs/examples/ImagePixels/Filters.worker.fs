module ImagePixels.Filters

open Fable.Core
open Fable.WebWorker
open Browser.Types

[<Emit("performance.now()")>]
let private now () : float = jsNative

// The pixel bytes as ints, so the filters can sum without clamping.
[<Emit("Int32Array.from($0)")>]
let private toInts (data: byte[]) : int[] = jsNative

[<Emit("new ImageData(Uint8ClampedArray.from($0), $1, $2)")>]
let private toImage (pixels: int[]) (width: int) (height: int) : ImageData = jsNative

let private grayscale (pixels: int[]) =
    for i in 0..4 .. pixels.Length - 4 do
        let gray =
            (299 * pixels.[i] + 587 * pixels.[i + 1] + 114 * pixels.[i + 2] + 500) / 1000

        pixels.[i] <- gray
        pixels.[i + 1] <- gray
        pixels.[i + 2] <- gray

// Blurs one line of pixels with a sliding window sum. `stride` is the distance between two
// neighbours in the array, and the window shrinks at both ends of the line.
let private blurLine (src: int[]) (dst: int[]) (start: int) (stride: int) (length: int) (radius: int) =
    for channel in 0..3 do
        let mutable sum = 0

        for k in 0 .. min radius (length - 1) do
            sum <- sum + src.[start + k * stride + channel]

        for x in 0 .. length - 1 do
            let count = min (length - 1) (x + radius) - max 0 (x - radius) + 1
            dst.[start + x * stride + channel] <- (sum + count / 2) / count

            if x + radius + 1 < length then
                sum <- sum + src.[start + (x + radius + 1) * stride + channel]

            if x - radius >= 0 then
                sum <- sum - src.[start + (x - radius) * stride + channel]

let private boxBlur (pixels: int[]) (width: int) (height: int) (radius: int) =
    let horizontal = Array.zeroCreate<int> pixels.Length
    let result = Array.zeroCreate<int> pixels.Length

    for y in 0 .. height - 1 do
        blurLine pixels horizontal (y * width * 4) 4 width radius

    for x in 0 .. width - 1 do
        blurLine horizontal result (x * 4) (width * 4) height radius

    result

// ImageData is structured-cloneable, so it goes in a request and comes back in a result.
let Worker =
    WebWorker.define
        (fun
            (req:
                {|
                    image: ImageData
                    gray: bool
                    radius: int
                |}) -> promise {
            let started = now ()
            let width = int req.image.width
            let height = int req.image.height
            let pixels = toInts req.image.data

            if req.gray then
                grayscale pixels

            let result =
                if req.radius > 0 then
                    boxBlur pixels width height req.radius
                else
                    pixels

            return {|
                image = toImage result width height
                ms = now () - started
                inWorker = WebWorker.isWorkerScope ()
            |}
        })
