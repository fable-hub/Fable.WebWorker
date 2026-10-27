module Vitest

open Fable.Core

type Matchers =
    abstract toBe: obj -> unit
    abstract toEqual: obj -> unit
    abstract rejects: RejectMatchers

and RejectMatchers =
    abstract toThrow: string -> JS.Promise<unit>

type SpyCalls =
    abstract calls: obj[][]

type Spy =
    abstract mock: SpyCalls
    abstract mockImplementation: (obj -> unit) -> Spy
    abstract mockRestore: unit -> unit

type Vi =
    abstract spyOn: obj * string -> Spy
    abstract restoreAllMocks: unit -> unit
    abstract resetModules: unit -> unit

[<Import("test", "vitest")>]
let test (name: string) (body: unit -> unit) : unit = jsNative

[<Import("test", "vitest")>]
let testAsync (name: string) (body: unit -> JS.Promise<unit>) : unit = jsNative

[<Import("describe", "vitest")>]
let describe (name: string) (body: unit -> unit) : unit = jsNative

[<Import("beforeEach", "vitest")>]
let beforeEach (body: unit -> unit) : unit = jsNative

[<Import("afterEach", "vitest")>]
let afterEach (body: unit -> unit) : unit = jsNative

[<Import("expect", "vitest")>]
let expect (actual: obj) : Matchers = jsNative

[<Import("vi", "vitest")>]
let vi: Vi = jsNative

/// Replaces a console method with a silent spy. The tests restore it with vi.restoreAllMocks.
let silence (target: string) : Spy =
    vi.spyOn(JS.console, target).mockImplementation(fun _ -> ())

let callCount (spy: Spy) : int = spy.mock.calls.Length

[<Emit("String($0).includes($1)")>]
let contains (text: obj) (part: string) : bool = jsNative

/// Waits a few timer ticks, long enough for every pending promise callback to run.
[<Emit("new Promise((resolve) => setTimeout(resolve, 10))")>]
let ticks () : JS.Promise<unit> = jsNative
