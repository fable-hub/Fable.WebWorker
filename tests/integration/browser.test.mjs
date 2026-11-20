import path from "node:path";
import { afterAll, beforeAll, describe, expect, test, vi } from "vitest";
import { electronSkipReason, withChromium, withElectron } from "./harness/browser.mjs";
import { safeName } from "./harness/emitted.mjs";
import { dev, preview } from "./harness/vite.mjs";
import {
  buildFromPage,
  compile,
  moduleSyntax,
  openPage,
  productionBuild,
  runtimeErrors,
  waitForResults,
  withDev,
} from "./harness/web.mjs";

// Every fixture page publishes its results within a few seconds. A page that takes longer is hung.
vi.setConfig({ testTimeout: 60_000 });

/**
 * Opens a page of a cold dev server for the fixture copy.
 * @param {string} dir
 * @param {string} [rel] Path and query after the server root.
 */
const devPage = (dir, rel = "") => withDev(dir, (server) => withChromium((tools) => openPage(tools, server.url + rel)));

/**
 * The runtime errors that name a definition and contain the fragment.
 * @param {string[]} consoleMessages
 * @param {string} id
 * @param {string} fragment
 */
const errorsFor = (consoleMessages, id, fragment) =>
  runtimeErrors(consoleMessages).filter((m) => m.includes(id) && m.includes(fragment));

/**
 * @param {any[]} rows
 * @param {string} label
 */
const rowOf = (rows, label) => rows.find((r) => r.label === label);

describe("web-basic", () => {
  /** @type {Awaited<ReturnType<typeof compile>>} */
  let fable;

  beforeAll(async () => {
    fable = await compile("web-basic");
  });

  /** The page ran the handler in the worker, and the worker is the one of this definition. */
  const expectWorkerRun = ({ results, consoleMessages, pageErrors }) => {
    expect(results.value).toBe(42);
    expect(results.clientInWorker).toBe(true);
    expect(results.handlerInWorker).toBe(true);
    expect(results.id).toMatch(/^WebBasic\/App\.worker\.fs:\d+:\d+:[0-9a-f]{8}$/);
    expect(results.name).toBe(safeName(results.id));
    expect(results.name).toBe(results.id.replaceAll(":", "_"));
    expect(results.name).not.toContain(":");
    expect(results.taskValue).toBe(42);
    expect(results.taskHandlerInWorker).toBe(true);
    expect(results.taskClientInWorker).toBe(true);
    expect(runtimeErrors(consoleMessages)).toEqual([]);
    expect(pageErrors).toEqual([]);
  };

  describe("Vite dev server", () => {
    let page;

    beforeAll(async () => {
      page = await devPage(fable.dir);
    });

    test("the handler runs in the worker and the client reports InWorker", () => {
      expectWorkerRun(page);
    });

    test("a handler that throws rejects the promise with its message and keeps the worker", () => {
      expect(page.results.thrown).toBe("negative input");
      expect(page.results.clientInWorkerAfterThrow).toBe(true);
    });

    test("a defineTask handler with Task.Delay runs in its own worker", () => {
      expect(page.results.taskId).toMatch(/^WebBasic\/App\.worker\.fs:\d+:\d+:[0-9a-f]{8}$/);
      expect(page.results.taskId).not.toBe(page.results.id);
    });

    test("a defineTask handler that throws rejects the promise with its message", () => {
      expect(page.results.taskThrown).toBe("negative task input");
    });

    test("a defineTask definition without a constructor runs on the main thread", () => {
      expect(page.results.taskMainValue).toBe(42);
      expect(page.results.taskMainHandlerInWorker).toBe(false);
      expect(page.results.taskMainClientInWorker).toBe(false);
      expect(runtimeErrors(page.consoleMessages).filter((m) => m.includes(page.results.taskId))).toEqual([]);
    });
  });

  describe.each(["es", "iife"])("production build with worker.format %s", (format) => {
    const outDir = `dist-${format}`;
    /** @type {Awaited<ReturnType<typeof productionBuild>>} */
    let built;
    /** @type {Awaited<ReturnType<typeof preview>>} */
    let server;

    beforeAll(async () => {
      built = await productionBuild(fable.dir, { outDir, env: { WORKER_FORMAT: format } });
      server = await preview(fable.dir, { outDir });
    });
    afterAll(async () => {
      await server?.close();
    });

    test("vite preview runs the handler in the worker", async () => {
      const page = await withChromium((tools) => openPage(tools, server.url));
      expectWorkerRun(page);
    });

    test("the worker file imports no other chunk", () => {
      const workerFile = built.dist.find((f) => /^assets\/App\.worker-[\w-]+\.js$/.test(f));
      expect(workerFile, built.dist.join("\n")).toBeDefined();
      const text = built.read(workerFile);
      // The matcher has to see module syntax at all, or an empty result proves nothing.
      expect(moduleSyntax('import{a}from"./x.js";export{b};import("./y.js")')).toHaveLength(3);
      expect(moduleSyntax(text)).toEqual([]);
      for (const other of built.dist.filter((f) => f.endsWith(".js") && f !== workerFile)) {
        expect(text).not.toContain(path.posix.basename(other));
      }
    });

    test("the same build loaded from file:// runs the handler in the worker in Electron", async (ctx) => {
      const reason = electronSkipReason();
      if (reason) ctx.skip(reason);
      await withElectron(
        fable.dir,
        async (tools) => {
          const results = await waitForResults(tools);
          expectWorkerRun({ results, consoleMessages: tools.consoleMessages, pageErrors: tools.pageErrors });
        },
        { distDir: outDir },
      );
    });
  });
});

describe("web-transfer", () => {
  /** @type {Awaited<ReturnType<typeof compile>>} */
  let fable;
  let page;

  beforeAll(async () => {
    fable = await compile("web-transfer");
    page = await devPage(fable.dir);
  });

  test("a transferred request moves its buffer to the worker", () => {
    const r = page.results;
    expect(r.beforeLength).toBe(65536);
    expect(r.afterLength).toBe(0);
    expect(r.workerLength).toBe(65536);
    expect(r.workerChecksum).toBe(r.expectedChecksum);
  });

  test("the handler ran in the worker", () => {
    expect(page.results.inWorker).toBe(true);
    expect(page.results.clientInWorker).toBe(true);
    expect(runtimeErrors(page.consoleMessages)).toEqual([]);
    expect(page.pageErrors).toEqual([]);
  });

  test("an unmarked request is copied and the page keeps its buffer", () => {
    expect(page.results.unmarkedAfterLength).toBe(1024);
  });

  test("a transferred reply arrives intact on the page", () => {
    const r = page.results;
    expect(r.replyBytesLength).toBe(32768);
    expect(r.replyLength).toBe(32768);
    expect(r.replyRecomputed).toBe(r.replyChecksum);
  });

  test("the worker's own view of a transferred reply buffer is detached", () => {
    // The second request reports the byteLength of the array the first one posted.
    // A copy instead of a move leaves it at 32768.
    expect(page.results.secondStoredByteLength).toBe(0);
  });
});

describe("web-missing", () => {
  let page;

  beforeAll(async () => {
    const fable = await compile("web-missing");
    page = await devPage(fable.dir);
  });

  test("the request resolves with the handler result on the main thread", () => {
    expect(page.results.value).toBe(42);
    expect(page.results.handlerInWorker).toBe(false);
  });

  test("InWorker is false after the script error", () => {
    expect(page.results.clientInWorker).toBe(false);
  });

  test("the runtime logs the worker script error", () => {
    const errors = runtimeErrors(page.consoleMessages);
    expect(errors).toHaveLength(1);
    expect(errors[0]).toContain("Fable.WebWorker: worker script error");
  });
});

describe("web-warmup", () => {
  /** @type {Awaited<ReturnType<typeof compile>>} */
  let fable;

  beforeAll(async () => {
    fable = await compile("web-warmup");
  });

  test("warmUp resolves after the first reply of a cold dev server and the handler ran once", async () => {
    const { results, consoleMessages } = await devPage(fable.dir, "?case=ok");
    expect(results.resolved).toBe(true);
    expect(results.ran).toBe(1);
    expect(runtimeErrors(consoleMessages)).toEqual([]);
  });

  test("warmUp resolves after a script error", async () => {
    const { results } = await devPage(fable.dir, "?case=missing");
    expect(results.resolved).toBe(true);
    expect(results.ran).toBe(0);
  });
});

describe("web-twodefs", () => {
  let page;

  beforeAll(async () => {
    const fable = await compile("web-twodefs");
    page = await devPage(fable.dir);
  });

  test("two definitions in one worker file answer in their own workers with their own results", () => {
    const { first, second } = page.results;
    expect(first).toMatchObject({ who: "first", value: 11, handlerInWorker: true, clientInWorker: true });
    expect(second).toMatchObject({ who: "second", value: 20, handlerInWorker: true, clientInWorker: true });
    expect(first.id).not.toBe(second.id);
    expect(first.name).toBe(safeName(first.id));
    expect(second.name).toBe(safeName(second.id));
    expect(runtimeErrors(page.consoleMessages)).toEqual([]);
  });

  test("a worker file that references another worker file answers with its own handler and registers both definitions", () => {
    const { referrer, cross } = page.results;
    expect(referrer).toMatchObject({ who: "referrer", value: 110, handlerInWorker: true, clientInWorker: true });
    expect(referrer.name).toBe(safeName(referrer.id));
    // The request targets the first definition and runs in the referrer's worker. Its handler is registered there.
    expect(cross).toMatchObject({ who: "first", value: 11, handlerInWorker: true, clientInWorker: true });
    expect(cross.id).toBe(page.results.first.id);
    expect(cross.name).toBe(safeName(referrer.id));
    expect(runtimeErrors(page.consoleMessages)).toEqual([]);
  });
});

describe("web-late", () => {
  /** @type {Awaited<ReturnType<typeof compile>>} */
  let fable;

  beforeAll(async () => {
    fable = await compile("web-late");
  });

  const cases = [
    { place: "inside a function body", query: "function", who: "function", value: 11 },
    { place: "inside lazy", query: "lazy", who: "lazy", value: 21 },
    { place: "after a top-level await of a timer", query: "await", who: "await", value: 31 },
  ];

  describe.each(cases)("define $place", ({ query, who, value }) => {
    test(
      "the worker answers no handler and the request runs on the main thread with its own result",
      { timeout: 30_000 },
      async () => {
        const { results: row, consoleMessages } = await devPage(fable.dir, `?case=${query}`);
        expect(row).toMatchObject({ who, value, handlerInWorker: false, clientInWorker: false });
        expect(errorsFor(consoleMessages, row.id, "has no handler registered")).toHaveLength(1);
        expect(runtimeErrors(consoleMessages)).toHaveLength(1);
      },
    );
  });
});

describe("web-shapes", () => {
  let page;
  /** @type {any[]} */
  let rows;

  beforeAll(async () => {
    const fable = await compile("web-shapes");
    page = await devPage(fable.dir);
    rows = page.results;
  });

  describe.each([
    { shape: "listMap", place: "List.map WebWorker.define" },
    { shape: "loop", place: "a loop over two handlers" },
    { shape: "twice", place: "a function value used twice" },
  ])("$place", ({ shape }) => {
    test("both definitions are ambiguous and answer on the main thread with their own results", () => {
      const own = rows.filter((r) => r.shape === shape);
      expect(own.map((r) => [r.who, r.value, r.handlerInWorker, r.clientInWorker])).toEqual([
        ["h1", 11, false, false],
        ["h2", 20, false, false],
      ]);
      // One call site gives one ID, and every start logs the error.
      expect(own[0].id).toBe(own[1].id);
      expect(errorsFor(page.consoleMessages, own[0].id, "more than once")).toHaveLength(2);
    });
  });

  test("a function value used once from another file ends in no handler and answers on the main thread", () => {
    const once = rows.find((r) => r.shape === "once");
    expect(once).toMatchObject({ who: "once", value: 15, handlerInWorker: false, clientInWorker: false });
    expect(errorsFor(page.consoleMessages, once.id, "has no handler registered")).toHaveLength(1);
  });
});

describe("web-helpers", () => {
  /** @type {Awaited<ReturnType<typeof compile>>} */
  let fable;

  beforeAll(async () => {
    fable = await compile("web-helpers");
  });

  /** Every row ran on the main thread with the result of its own handler. */
  const expectOwnResults = (rows, expected) => {
    expect(rows.map((r) => [r.label, r.who, r.value, r.handlerInWorker, r.clientInWorker])).toEqual(
      expected.map(([label, who, value]) => [label, who, value, false, false]),
    );
  };

  describe("Vite dev server", () => {
    /** @type {Awaited<ReturnType<typeof dev>>} */
    let server;
    const load = (rel) => withChromium((tools) => openPage(tools, server.url + rel));

    beforeAll(async () => {
      server = await dev(fable.dir);
    });
    afterAll(async () => {
      await server?.close();
    });

    describe("a wrapper function", () => {
      let page;

      beforeAll(async () => {
        page = await load("index.html");
      });

      test("called from two files marks both definitions ambiguous and each answers with its own result", () => {
        const [a, b] = page.results;
        expectOwnResults([a, b], [["A", "k1", 11], ["B", "k2", 12]]);
        expect(a.id).toBe(b.id);
        expect(errorsFor(page.consoleMessages, a.id, "more than once")).toHaveLength(2);
      });

      test("used once ends in no handler and answers on the main thread", () => {
        const wrapped = rowOf(page.results, "wrapped");
        expectOwnResults([wrapped], [["wrapped", "wrapped", 13]]);
        expect(errorsFor(page.consoleMessages, wrapped.id, "has no handler registered")).toHaveLength(1);
      });
    });

    describe("inline helpers", () => {
      test("with the helper module on the page run on the main thread with their own results", async () => {
        const { results, consoleMessages } = await load("with.html");
        expectOwnResults(results, [
          ["A", "inlineK1", 11],
          ["B", "inlineK2", 12],
          ["AMk", "inlineMkA", 110],
          ["BMk", "inlineMkB", 210],
        ]);
        // Both copies of a call site run on the page, so the duplicate check logs before the inlining check can.
        for (const id of [results[0].id, results[2].id]) {
          expect(errorsFor(consoleMessages, id, "more than once")).toHaveLength(2);
        }
      });

      test("without the helper module on the page run on the main thread with the inlined error", async () => {
        const { results, consoleMessages } = await load("without.html");
        expectOwnResults(results, [
          ["B", "inlineK2", 12],
          ["BMk", "inlineMkB", 210],
        ]);
        for (const row of results) {
          expect(errorsFor(consoleMessages, row.id, "was inlined into another module")).toHaveLength(1);
        }
      });
    });
  });

  describe("production build", () => {
    /** @type {Record<string, Awaited<ReturnType<typeof preview>>>} */
    const servers = {};

    beforeAll(async () => {
      for (const page of ["with", "without"]) {
        await buildFromPage(fable.dir, `${page}.html`, `dist-${page}`);
        servers[page] = await preview(fable.dir, { outDir: `dist-${page}` });
      }
    });
    afterAll(async () => {
      await Promise.all(Object.values(servers).map((s) => s.close()));
    });

    test("inline helpers with the helper module on the page are ambiguous and answer on the main thread with their own results", async () => {
      const { results, consoleMessages } = await withChromium((tools) => openPage(tools, servers.with.url));
      expectOwnResults(results, [
        ["A", "inlineK1", 11],
        ["B", "inlineK2", 12],
        ["AMk", "inlineMkA", 110],
        ["BMk", "inlineMkB", 210],
      ]);
      for (const id of [results[0].id, results[2].id]) {
        expect(errorsFor(consoleMessages, id, "more than once")).toHaveLength(2);
      }
    });

    // The documented exception. A production build cannot compare file names, and the page never runs
    // the helper module, so the worker of the inlined definition loads the helper module and
    // registers the helper's own definition under the shared ID. B and BMk can then be answered in a
    // worker with the results of A and AMk. The test only asserts that both requests settle and that the
    // reply is one of the two handlers' results.
    test("inline helpers without the helper module on the page never hang and the reply can come from the helper's own definition", async () => {
      const { results } = await withChromium((tools) => openPage(tools, servers.without.url));
      expect(results.map((r) => r.label)).toEqual(["B", "BMk"]);
      expect(rowOf(results, "B").who).toMatch(/^inlineK[12]$/);
      expect(rowOf(results, "BMk").who).toMatch(/^inlineMk[AB]$/);
    });
  });
});

describe("web-ownproto", () => {
  let page;

  beforeAll(async () => {
    const fable = await compile("web-ownproto");
    page = await devPage(fable.dir);
  });

  test("the page gets only the replies of the worker's own protocol", () => {
    expect(page.results).toEqual([
      { own: true, echo: "hello" },
      { own: true, echo: { note: "untagged" } },
      { own: true, echo: { id: 1, target: "x", req: 2 } },
    ]);
  });

  test("no tagged runtime reply arrives and the runtime logs no error", () => {
    expect(page.results.filter((m) => "fableWebWorker" in m)).toEqual([]);
    expect(runtimeErrors(page.consoleMessages)).toEqual([]);
  });
});

describe("web-hook", () => {
  /** @type {Awaited<ReturnType<typeof compile>>} */
  let fable;

  beforeAll(async () => {
    // The output has the extension .fs.jsx, which the fixture's vite.config.mjs excludes for worker entries.
    fable = await compile("web-hook", { ext: ".fs.jsx" });
  });

  // Counts the Worker constructions and terminate calls of the page, before any page script runs.
  const spyOnWorkers = () => {
    const counts = { constructed: 0, terminated: 0 };
    globalThis.__workers = counts;
    const NativeWorker = globalThis.Worker;
    const terminate = NativeWorker.prototype.terminate;
    NativeWorker.prototype.terminate = function () {
      counts.terminated++;
      return terminate.call(this);
    };
    globalThis.Worker = new Proxy(NativeWorker, {
      construct(target, args, newTarget) {
        counts.constructed++;
        return Reflect.construct(target, args, newTarget);
      },
    });
  };

  /**
   * Walks the whole life of the hook on a served fixture: the first request, a switch to the second
   * definition and the unmount. The worker spy counts each step.
   * @param {string} url
   */
  const walkHookFlow = (url) =>
    withChromium(async (tools) => {
      const { page } = tools;
      await page.addInitScript(spyOnWorkers);
      await openPage(tools, url);
      const counts = () => page.evaluate(() => ({ ...globalThis.__workers }));
      const waitForCount = (counter, value) =>
        page.waitForFunction(([c, v]) => globalThis.__workers[c] >= v, [counter, value], { timeout: 20_000 });

      // The page records two replies under separate keys, and openPage returns as soon as the first key
      // appears, so wait for both before reading them.
      await page.waitForFunction(() => globalThis.__results.first !== undefined && globalThis.__results.child !== undefined, null, {
        timeout: 20_000,
      });
      const published = await page.evaluate(() => globalThis.__results);
      expect(published.first).toEqual({ value: 42, handlerInWorker: true });
      // The child dispatches from its passive effect, which runs before the effect that starts the worker.
      expect(published.child).toEqual({ value: 6, handlerInWorker: true });
      expect(await counts()).toEqual({ constructed: 1, terminated: 0 });

      await page.click("#switch");
      await page.waitForFunction(() => globalThis.__results.second !== undefined, null, { timeout: 20_000 });
      expect((await page.evaluate(() => globalThis.__results)).second).toEqual({ value: 82, handlerInWorker: true });
      expect(await counts()).toEqual({ constructed: 2, terminated: 1 });

      await page.click("#unmount");
      await waitForCount("terminated", 2);
      expect(await counts()).toEqual({ constructed: 2, terminated: 2 });

      expect(runtimeErrors(tools.consoleMessages)).toEqual([]);
      expect(tools.pageErrors).toEqual([]);
    });

  describe("Vite dev server", () => {
    /** @type {Awaited<ReturnType<typeof dev>>} */
    let server;

    beforeAll(async () => {
      server = await dev(fable.dir);
    });
    afterAll(async () => {
      await server?.close();
    });

    test("the hook runs its requests in workers, starts a new worker on a definition switch and terminates it on unmount", () =>
      walkHookFlow(server.url));
  });

  describe("production build", () => {
    /** @type {Awaited<ReturnType<typeof productionBuild>>} */
    let built;
    /** @type {Awaited<ReturnType<typeof preview>>} */
    let server;

    beforeAll(async () => {
      built = await productionBuild(fable.dir, { outDir: "dist" });
      server = await preview(fable.dir, { outDir: "dist" });
    });
    afterAll(async () => {
      await server?.close();
    });

    test("the hook runs its requests in workers, starts a new worker on a definition switch and terminates it on unmount", () =>
      walkHookFlow(server.url));

    test("the worker chunk contains no React code", () => {
      const workerFile = built.dist.find((f) => /^assets\/App\.worker\.fs-[\w-]+\.js$/.test(f));
      expect(workerFile, built.dist.join("\n")).toBeDefined();
      const worker = built.read(workerFile);
      const markers = ["useState", "useEffect", "createElement", "react.transitional.element"];
      // The markers have to occur in the main chunk, or their absence from the worker chunk proves nothing.
      const mainFiles = built.dist.filter((f) => /^assets\/index-[\w-]+\.js$/.test(f));
      expect(mainFiles, built.dist.join("\n")).toHaveLength(1);
      const main = built.read(mainFiles[0]);
      for (const marker of markers) {
        expect(main, `main chunk should contain ${marker}`).toContain(marker);
        expect(worker, `worker chunk should not contain ${marker}`).not.toContain(marker);
      }
    });
  });
});

describe("web-ripple", () => {
  /** @type {Awaited<ReturnType<typeof compile>>} */
  let fable;

  beforeAll(async () => {
    fable = await compile("web-ripple");
  });

  /**
   * Walks the page: the first result arrives from the worker, and a change of the request signal
   * gives the new result.
   * @param {string} url
   */
  const walkRippleFlow = (url) =>
    withChromium(async (tools) => {
      const { page } = tools;
      const { results } = await openPage(tools, url);
      expect(results["42"]).toEqual({ handlerInWorker: true });
      expect(await page.textContent("#state")).toBe("loaded 42");
      // Signal.map of Fable.Ripple runs on the same page.
      expect(await page.textContent("#doubled")).toBe("82");

      await page.click("#next");
      await page.waitForFunction(() => globalThis.__results["82"] !== undefined, null, { timeout: 20_000 });
      expect((await page.evaluate(() => globalThis.__results))["82"]).toEqual({ handlerInWorker: true });
      expect(await page.textContent("#state")).toBe("loaded 82");
      expect(await page.textContent("#doubled")).toBe("162");

      expect(runtimeErrors(tools.consoleMessages)).toEqual([]);
      expect(tools.pageErrors).toEqual([]);
    });

  describe("Vite dev server", () => {
    /** @type {Awaited<ReturnType<typeof dev>>} */
    let server;

    beforeAll(async () => {
      server = await dev(fable.dir);
    });
    afterAll(async () => {
      await server?.close();
    });

    test("the signal gets its results from the worker and follows the request signal", () =>
      walkRippleFlow(server.url));
  });

  describe("production build", () => {
    /** @type {Awaited<ReturnType<typeof productionBuild>>} */
    let built;
    /** @type {Awaited<ReturnType<typeof preview>>} */
    let server;

    beforeAll(async () => {
      built = await productionBuild(fable.dir, { outDir: "dist" });
      server = await preview(fable.dir, { outDir: "dist" });
    });
    afterAll(async () => {
      await server?.close();
    });

    test("the signal gets its results from the worker and follows the request signal", () =>
      walkRippleFlow(server.url));

    test("the worker chunk contains no Fable.Ripple code", () => {
      const workerFile = built.dist.find((f) => /^assets\/App\.worker-[\w-]+\.js$/.test(f));
      expect(workerFile, built.dist.join("\n")).toBeDefined();
      const worker = built.read(workerFile);
      // Member names of Fable.Ripple's reactive nodes. WorkerResult.Reloading is no marker: the worker
      // imports the core package, so that class is in the worker chunk without Fable.Ripple.
      const markers = ["FirstObserver", "DeadObservers", "EffectFn"];
      // The markers have to occur in the main chunk, or their absence from the worker chunk proves nothing.
      const mainFiles = built.dist.filter((f) => /^assets\/index-[\w-]+\.js$/.test(f));
      expect(mainFiles, built.dist.join("\n")).toHaveLength(1);
      const main = built.read(mainFiles[0]);
      for (const marker of markers) {
        expect(main, `main chunk should contain ${marker}`).toContain(marker);
        expect(worker, `worker chunk should not contain ${marker}`).not.toContain(marker);
      }
    });
  });
});
