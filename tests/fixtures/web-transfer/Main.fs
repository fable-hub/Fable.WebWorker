module Main

open Fable.Core
open Fable.Core.JS
open Fable.WebWorker

let client = WebWorker.start AppWorker.Worker

let bytesClient = WebWorker.start AppWorker.BytesWorker

let size = 65536

[<Emit("$0.buffer")>]
let bufferOf (bytes: byte[]) : obj = jsNative

[<Emit("$0.byteLength")>]
let byteLength (bytes: byte[]) : int = jsNative

// Fable.Core.JS shadows Array, and only Array.init from FSharp.Core builds a real Uint8Array.
let makeBytes (n: int) : byte[] =
    Microsoft.FSharp.Collections.Array.init n (fun i -> byte ((i * 7 + 3) &&& 255))

let checksum (bytes: byte[]) : int =
    let mutable sum = 0

    for b in bytes do
        sum <- (sum + int b) % 65521

    sum

Report.publish (
    promise {
        let request = {| bytes = makeBytes size |}
        let expected = checksum request.bytes
        let before = byteLength request.bytes

        let! reply =
            client.Dispatch(WebWorker.transfer (request, [| bufferOf request.bytes |]))

        let after = byteLength request.bytes

        let plain = {| bytes = makeBytes 1024 |}
        let! _ = client.Dispatch plain
        let plainAfter = byteLength plain.bytes

        let! bytesReply = bytesClient.Dispatch 32768
        let! secondReply = bytesClient.Dispatch 32768

        return
            box {|
                beforeLength = before
                afterLength = after
                workerLength = reply.length
                workerChecksum = reply.checksum
                expectedChecksum = expected
                inWorker = reply.inWorker
                clientInWorker = client.InWorker()
                unmarkedAfterLength = plainAfter
                replyLength = bytesReply.length
                replyChecksum = bytesReply.checksum
                replyBytesLength = byteLength bytesReply.bytes
                replyRecomputed = checksum bytesReply.bytes
                secondStoredByteLength = secondReply.storedByteLength
            |}
    }
)
