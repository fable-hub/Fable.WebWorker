module Search.Products

open Fable.Core
open Fable.WebWorker

let private words (text: string) = text.Split ' '

let private adjectives =
    words
        "Compact Rugged Silent Foldable Smart Classic Modular Vintage Slim Heavy Portable Ergonomic Wireless Solar Magnetic Stackable Waterproof Insulated Adjustable Nordic"

let private materials =
    words "Oak Steel Bamboo Copper Ceramic Linen Granite Cork Walnut Brass Felt Glass Rubber Wool Leather"

let private items =
    words
        "Lamp Chair Kettle Backpack Shelf Speaker Clock Table Bottle Stool Mirror Hammock Blender Tripod Rack Mug Planter Heater Fan Desk"

// The name and its lower-case form, so a search does not lower-case 200,000 strings per request.
let private makeProducts () =
    Array.init
        200000
        (fun i ->
            let adjective = adjectives.[i % adjectives.Length]
            let material = materials.[(i / adjectives.Length) % materials.Length]
            let item = items.[(i / (adjectives.Length * materials.Length)) % items.Length]
            let name = $"{adjective} {material} {item} {i}"
            name, name.ToLowerInvariant()
        )

// Built on the first request, inside the worker. The page never builds or receives the list.
let private products = lazy (makeProducts ())

[<Emit("performance.now()")>]
let private now () : float = jsNative

let private search (query: string) (limit: int) =
    let needle = query.Trim().ToLowerInvariant()
    let matches = ResizeArray<string>()
    let mutable total = 0

    for (name, lower) in products.Value do
        if lower.Contains needle then
            total <- total + 1

            if matches.Count < limit then
                matches.Add name

    total, matches.ToArray()

// Counts the requests this worker computed. The page compares it with the number of keystrokes to show how
// many requests coalescing dropped before they were posted. Module-level code of a worker file also runs on
// the page, so the page's own copy of this counter is what a main-thread fallback would count.
let mutable private handled = 0

// The request carries a few characters and a number. Only the matches and their count come back.
let Worker =
    WebWorker.define
        (fun
            (req:
                {|
                    query: string
                    limit: int
                    delayMs: int
                |}) -> promise {
            handled <- handled + 1
            let started = now ()
            let total, matches = search req.query req.limit
            let ms = now () - started

            // The delay keeps the worker busy longer, so more keystrokes wait and fewer requests get computed.
            if req.delayMs > 0 then
                do! Promise.sleep req.delayMs

            return {|
                query = req.query
                total = total
                matches = matches
                ms = ms
                handled = handled
                inWorker = WebWorker.isWorkerScope ()
            |}
        })
