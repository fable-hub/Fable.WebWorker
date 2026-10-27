import * as Page from "./out/Page.js";

// The tests load one worker file at a time, so each scenario starts from a fresh module state.
window.__fww = {
  start: Page.start,
  page: Page,
  load: {
    dup: () => import("./out/Dup.worker.js"),
    late: () => import("./out/Late.worker.js"),
    plain: () => import("./out/Plain.worker.js"),
    twice: () => import("./out/Twice.worker.js"),
    unclonable: () => import("./out/Unclonable.worker.js"),
    ka: () => import("./out/KA.worker.js"),
    kb: () => import("./out/KB.worker.js"),
  },
};
