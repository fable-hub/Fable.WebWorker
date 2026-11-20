module AppWorker

open Fable.Core
open Fable.WebWorker

type Reply = {
    length: int
    checksum: int
    inWorker: bool
}

/// Reports the length and a checksum of the bytes the worker received.
let Worker =
    WebWorker.define (fun (req: {| bytes: byte[] |}) ->
        let mutable sum = 0

        for b in req.bytes do
            sum <- (sum + int b) % 65521

        promise {
            return {
                length = req.bytes.Length
                checksum = sum
                inWorker = WebWorker.isWorkerScope ()
            }
        }
    )

type BytesReply = {
    bytes: byte[]
    length: int
    checksum: int
    storedByteLength: int
}

[<Emit("new Uint8Array($0)")>]
let private newBytes (length: int) : byte[] = jsNative

[<Emit("$0.buffer")>]
let private bufferOf (bytes: byte[]) : obj = jsNative

[<Emit("($0 ? $0.byteLength : 0)")>]
let private byteLengthOf (bytes: byte[]) : int = jsNative

// The array the previous request handed to postMessage. After a transfer the worker's own view of
// it is detached, so a later request can report its byteLength and prove the buffer moved.
let mutable private lastPosted: byte[] = null

/// Builds a patterned byte array and returns it with its buffer marked for transfer.
let BytesWorker =
    WebWorker.define (fun (length: int) ->
        let storedByteLength = byteLengthOf lastPosted
        let bytes = newBytes length
        let mutable sum = 0

        for i in 0 .. length - 1 do
            bytes.[i] <- byte ((i * 7 + 3) &&& 255)
            sum <- (sum + int bytes.[i]) % 65521

        lastPosted <- bytes

        promise {
            return
                WebWorker.transfer (
                    {
                        bytes = bytes
                        length = length
                        checksum = sum
                        storedByteLength = storedByteLength
                    },
                    [| bufferOf bytes |]
                )
        }
    )
