import * as Stale from "./out/Stale.worker.js";

// The page keeps the definitions it loaded here, whatever the source file says later.
window.__fww = { start: Stale.start, a: Stale.A, b: Stale.B };
