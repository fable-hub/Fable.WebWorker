// Puts the state object of another protocol version in place before the runtime module loads.
globalThis[Symbol.for("Fable.WebWorker")] = { protocol: 2 };
