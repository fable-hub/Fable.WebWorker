module ImagePixels.Filters

open Fable.Core
open Fable.WebWorker
open Browser.Types

[<Emit("performance.now()")>]
let private now () : float = jsNative

[<Emit("new Uint8ClampedArray($0)")>]
let private newPixels (length: int) : byte[] = jsNative

[<Emit("$0.buffer")>]
let private bufferOf (pixels: byte[]) : obj = jsNative

// Every byte written below is an average or a weighted mean of bytes, so it lies in 0 to 255
// and narrowing the int sum back to a byte cannot wrap.
let private grayscale (pixels: byte[]) =
    for i in 0..4 .. pixels.Length - 4 do
        let r = int pixels.[i]
        let g = int pixels.[i + 1]
        let b = int pixels.[i + 2]
        let gray = (299 * r + 587 * g + 114 * b + 500) / 1000

        pixels.[i] <- byte gray
        pixels.[i + 1] <- byte gray
        pixels.[i + 2] <- byte gray

// Blurs one line of pixels with a sliding window sum. `stride` is the distance between two
// neighbours in the array, and the window shrinks at both ends of the line.
let private blurLine (src: byte[]) (dst: byte[]) (start: int) (stride: int) (length: int) (radius: int) =
    let firstWindowEnd = if radius < length - 1 then radius else length - 1

    for channel in 0..3 do
        let mutable sum = 0

        for k in 0..firstWindowEnd do
            sum <- sum + int src.[start + k * stride + channel]

        for x in 0 .. length - 1 do
            let upper = if length - 1 < x + radius then length - 1 else x + radius
            let lower = if x - radius > 0 then x - radius else 0
            let count = upper - lower + 1
            dst.[start + x * stride + channel] <- byte ((sum + count / 2) / count)

            if x + radius + 1 < length then
                sum <- sum + int src.[start + (x + radius + 1) * stride + channel]

            if x - radius >= 0 then
                sum <- sum - int src.[start + (x - radius) * stride + channel]

let private boxBlur (pixels: byte[]) (width: int) (height: int) (radius: int) =
    let horizontal = newPixels pixels.Length
    let result = newPixels pixels.Length

    for y in 0 .. height - 1 do
        blurLine pixels horizontal (y * width * 4) 4 width radius

    for x in 0 .. width - 1 do
        blurLine horizontal result (x * 4) (width * 4) height radius

    result

// The request carries an ImageData, which is structured-cloneable. The reply carries the pixel array,
// because Chromium copies the pixels of an ImageData even when its buffer is in the transfer list.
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
            let pixels = req.image.data

            if req.gray then
                grayscale pixels

            let result =
                if req.radius > 0 then
                    boxBlur pixels width height req.radius
                else
                    pixels

            let reply = {|
                pixels = result
                ms = now () - started
                inWorker = WebWorker.isWorkerScope ()
            |}

            // Only the reply moves. The page resends its saved original on every slider change, so
            // transferring the request's buffer would empty the page's copy after the first adjustment.
            return WebWorker.transfer (reply, [| bufferOf result |])
        })
