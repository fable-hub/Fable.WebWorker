/// Minimal bindings for the parts of vitest and @testing-library/react that the tests use.
module Bindings

open Fable.Core
open Feliz

type Matchers =
    abstract toBe: obj -> unit

type RenderResult =
    abstract rerender: ReactElement -> unit
    abstract unmount: unit -> unit

[<Import("test", "vitest")>]
let test (name: string) (body: unit -> unit) : unit = jsNative

[<Import("test", "vitest")>]
let testAsync (name: string) (body: unit -> JS.Promise<unit>) : unit = jsNative

[<Import("describe", "vitest")>]
let describe (name: string) (body: unit -> unit) : unit = jsNative

[<Import("afterEach", "vitest")>]
let afterEach (body: unit -> unit) : unit = jsNative

[<Import("expect", "vitest")>]
let expect (actual: obj) : Matchers = jsNative

/// Renders an element into a new container and flushes its effects.
[<Import("render", "@testing-library/react")>]
let render (element: ReactElement) : RenderResult = jsNative

/// Unmounts everything that render mounted.
[<Import("cleanup", "@testing-library/react")>]
let cleanup () : unit = jsNative

[<Import("StrictMode", "react")>]
let private strictModeComponent: obj = jsNative

/// Wraps a child in React.StrictMode, which mounts, cleans up and mounts again.
let strictMode (child: ReactElement) : ReactElement =
    ReactInternal.createElementWithChild (unbox<ReactNode> strictModeComponent, null, child)

/// Runs a body that updates React state and flushes the render it causes.
[<Import("act", "@testing-library/react")>]
let act (body: unit -> unit) : unit = jsNative

[<Import("act", "@testing-library/react")>]
let private actThenable (body: unit -> JS.Promise<unit>) : JS.Promise<unit> = jsNative

[<Emit("Promise.resolve($0)")>]
let private adopt (thenable: JS.Promise<unit>) : JS.Promise<unit> = jsNative

/// act for a body that settles promises, so the state updates their continuations make are flushed too.
/// What act returns is a thenable whose then returns nothing, so the wrapper turns it into a promise.
let actAsync (body: unit -> JS.Promise<unit>) : JS.Promise<unit> = adopt (actThenable body)
