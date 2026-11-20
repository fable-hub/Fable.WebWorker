import { compileFixture } from "./fable.mjs";
import { dev } from "./vite.mjs";

/**
 * Compiles a fixture and starts the Vite dev server in its copy.
 * @param {string} name
 * @param {import("./fable.mjs").CompileOptions} [compileOpts]
 * @param {{ extraArgs?: string[] }} [serverOpts]
 */
export async function serveFixture(name, compileOpts = {}, serverOpts = {}) {
  const compiled = await compileFixture(name, compileOpts);
  if (compiled.exitCode !== 0) throw new Error(`Fable failed on ${name}\n${compiled.log}`);
  const server = await dev(compiled.dir, serverOpts);
  return { compiled, server };
}

/**
 * The page-side tools of the defence tests. It runs inside the page, so it must not use anything
 * from this module. The fixture's main.js sets window.__fww = { start, ...definitions }.
 *
 * - observe(def) wraps a definition. It records every raw message the worker posts, every worker
 *   that the constructor creates and every request the handler gets on the main thread.
 * - track(promise) keeps the outcome of a promise as plain data.
 * - run(def, requests) starts a client, queues all requests at once and reports what happened.
 */
export function installDriver() {
  const fww = window.__fww;
  const plain = (e) =>
    e !== null && typeof e === "object" && "message" in e
      ? { name: String(e.name), message: String(e.message) }
      : { name: "", message: String(e) };
  const labelOf = (req) => (req !== null && typeof req === "object" && "label" in req ? req.label : req);

  const drv = {
    observe(def) {
      const log = { workers: [], replies: [], mainCalls: [] };
      const wrapped = Object.assign(Object.create(Object.getPrototypeOf(def)), def, {
        Ctor: () => {
          const worker = def.Ctor();
          log.workers.push(worker);
          worker.addEventListener("message", (ev) => log.replies.push(ev.data));
          return worker;
        },
        Handle: (req) => {
          log.mainCalls.push(req);
          return def.Handle(req);
        },
      });
      return { def: wrapped, log };
    },

    track(promise) {
      const t = { state: "pending", value: undefined, error: undefined };
      promise.then(
        (value) => {
          t.state = "resolved";
          t.value = value;
        },
        (error) => {
          t.state = "rejected";
          t.error = plain(error);
        },
      );
      return t;
    },

    /** Waits until nothing is pending, then a little longer so that late replies show up in the report. */
    async settle(tracked, timeoutMs = 20000) {
      const end = Date.now() + timeoutMs;
      while (tracked.some((t) => t.state === "pending") && Date.now() < end) {
        await new Promise((r) => setTimeout(r, 25));
      }
      await new Promise((r) => setTimeout(r, 400));
    },

    report(def, client, obs, tracked) {
      return {
        id: def.Id,
        inWorker: client.InWorker(),
        results: tracked.map((t) => ({
          state: t.state,
          value: t.value,
          error: t.error,
        })),
        replies: obs.log.replies.map((r) => ({ version: r.fableWebWorker, id: r.id, kind: r.kind, error: r.error })),
        mainCalls: obs.log.mainCalls.map(labelOf),
        workersStarted: obs.log.workers.length,
      };
    },

    async run(def, requests) {
      const obs = drv.observe(def);
      const client = fww.start(obs.def);
      const tracked = requests.map((r) => drv.track(client.Dispatch(r)));
      await drv.settle(tracked);
      return drv.report(def, client, obs, tracked);
    },
  };
  window.__drv = drv;
}

/**
 * Opens a fixture page and installs the page-side tools.
 * @param {import("playwright").Page} page
 * @param {string} url
 */
export async function openFixturePage(page, url) {
  await page.goto(url);
  await page.waitForFunction(() => /** @type {any} */ (window).__fww, null, { timeout: 30_000 });
  await page.evaluate(installDriver);
}

/**
 * Runs a scenario in the page: starts a client for one definition, queues the requests right after
 * the start and waits for every promise to settle.
 * @param {import("playwright").Page} page
 * @param {{ load?: string, path: string, requests: unknown[] }} spec load names an entry of
 *   window.__fww.load (or "page" for window.__fww.page), path names the definition inside it. Without
 *   load the path is read from window.__fww.
 */
export function runScenario(page, spec) {
  return page.evaluate(async ({ load, path, requests }) => {
    const w = /** @type {any} */ (window);
    const base = load === undefined ? w.__fww : load === "page" ? w.__fww.page : await w.__fww.load[load]();
    return w.__drv.run(base[path], requests);
  }, spec);
}

/**
 * Console errors that the runtime wrote, without the "error: " prefix of the harness.
 * @param {string[]} consoleMessages
 */
export function runtimeErrors(consoleMessages) {
  return consoleMessages.filter((m) => m.startsWith("error: Fable.WebWorker:")).map((m) => m.slice("error: ".length));
}

/**
 * Calls fn until it returns a truthy value.
 * @template T
 * @param {() => Promise<T> | T} fn
 * @param {{ timeoutMs?: number, what?: string }} [opts]
 * @returns {Promise<NonNullable<T>>}
 */
export async function pollUntil(fn, opts = {}) {
  const deadline = Date.now() + (opts.timeoutMs ?? 30_000);
  for (;;) {
    const value = await fn();
    if (value) return /** @type {NonNullable<T>} */ (value);
    if (Date.now() > deadline) throw new Error(`Timed out waiting for ${opts.what ?? "a condition"}`);
    await new Promise((r) => setTimeout(r, 200));
  }
}

/**
 * The modules that the dev server serves for a worker, found by following the static imports of
 * the entry URL. Absolute and relative specifiers are followed, bare ones are not.
 * @param {string} baseUrl Dev server URL, with a trailing slash.
 * @param {string} entry Path and query of the worker entry, for example "out/App.worker.fs.jsx?worker_file&type=module".
 * @returns {Promise<Map<string, string>>} Module URL to served text.
 */
export async function workerGraph(baseUrl, entry) {
  /** @type {Map<string, string>} */
  const modules = new Map();
  const queue = [new URL(entry, baseUrl).href];
  while (queue.length > 0) {
    const url = /** @type {string} */ (queue.shift());
    if (modules.has(url)) continue;
    const res = await fetch(url);
    if (!res.ok) throw new Error(`${url} answered ${res.status}`);
    const text = await res.text();
    modules.set(url, text);
    for (const m of text.matchAll(/\b(?:from|import)\s*["']([^"']+)["']/g)) {
      const spec = m[1];
      if (spec.startsWith("/") || spec.startsWith(".")) queue.push(new URL(spec, url).href);
    }
  }
  return modules;
}
