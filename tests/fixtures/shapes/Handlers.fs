module Handlers

open Fable.Core.JS

let inc (x: int) : Promise<int> = promise { return x + 1 }
