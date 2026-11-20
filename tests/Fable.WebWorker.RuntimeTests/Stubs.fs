/// Access to the worker-scope stubs that worker-setup.mjs installs.
module Stubs

open Fable.Core

[<Emit("self.listeners.length")>]
let listenerCount () : int = jsNative

[<Emit("self.listeners[0].type")>]
let listenerType () : string = jsNative

/// Hands one message event to the first recorded listener.
[<Emit("self.listeners[0].fn({ data: $0 })")>]
let send (data: obj) : unit = jsNative

[<Emit("self.messages")>]
let messages () : obj[] = jsNative

/// The transfer list of each posted message, in the order of messages.
[<Emit("self.transfers")>]
let transfers () : obj[][] = jsNative

/// Makes the next n calls of self.postMessage throw.
[<Emit("(self.failNext = $0)")>]
let failPosts (n: int) : unit = jsNative

[<Emit("globalThis.resetWorkerStubs()")>]
let reset () : unit = jsNative

/// Loads another copy of the compiled runtime module.
[<Emit("import('./src/Fable.WebWorker/WebWorker.js')")>]
let importRuntime () : JS.Promise<obj> = jsNative
