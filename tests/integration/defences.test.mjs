import fs from "node:fs";
import path from "node:path";
import { afterAll, beforeAll, describe, expect, test } from "vitest";
import { withChromium } from "./harness/browser.mjs";
import { parseId, safeName } from "./harness/emitted.mjs";
import { recompile } from "./harness/fable.mjs";
import {
  installDriver,
  openFixturePage,
  pollUntil,
  runScenario,
  runtimeErrors,
  serveFixture,
  workerGraph,
} from "./harness/defences.mjs";

// Every case runs in the Vite dev server. A request that never settles ends the case after 30 seconds.
const limit = 30_000;

/**
 * The results of requests whose handler ran, as the fixtures' Probe.here reports them.
 * @param {string} label
 * @param {number[]} ns
 * @param {{ inWorker: boolean, name: string }} where
 */
const expectedFrom = (label, ns, where) =>
  ns.map((n) => ({ state: "resolved", value: { label, n, ...where }, error: undefined }));

/**
 * What a handler that ran on the main thread returns: no worker scope and the page's empty window name.
 * @param {string} label
 * @param {number[]} ns
 */
const onMainThread = (label, ns) => expectedFrom(label, ns, { inWorker: false, name: "" });

/** @typedef {Awaited<ReturnType<typeof serveFixture>>} Served */

describe("runtime defences in the dev server", () => {
  describe("def-runtime", () => {
    /** @type {Served} */
    let served;

    beforeAll(async () => {
      served = await serveFixture("def-runtime");
    });
    afterAll(async () => {
      await served?.server.close();
    });

    /**
     * Opens the page, runs one scenario and hands the report and the console to the check.
     * @param {(ctx: import("./harness/browser.mjs").PageTools) => Promise<void>} fn
     */
    const inPage = (fn) =>
      withChromium(async (ctx) => {
        await openFixturePage(ctx.page, served.server.url);
        await fn(ctx);
      });

    test("the emitted runtime copy that case e imports exists", () => {
      expect(served.compiled.files()).toContain("fable_modules/Fable.WebWorker.0.0.0-test/WebWorker.fs.js");
    });

    test(
      "a: a second registration that the page cannot see gives ambiguous and every request runs on the main thread",
      async () => {
        await inPage(async ({ page, consoleMessages }) => {
          const r = await runScenario(page, { load: "dup", path: "Def", requests: [1, 2, 3] });
          expect(r.results).toEqual(onMainThread("dup", [1, 2, 3]));
          expect(r.inWorker).toBe(false);
          expect(r.mainCalls).toEqual([1, 2, 3]);
          expect(r.replies.length).toBeGreaterThan(0);
          expect(r.replies.map((x) => x.kind)).not.toContain("ok");
          expect(r.replies[0]).toMatchObject({ version: 1, kind: "ambiguous" });
          const errors = runtimeErrors(consoleMessages);
          expect(errors).toHaveLength(1);
          expect(errors[0]).toContain(`the worker ${r.id} has one call site that ran WebWorker.define or WebWorker.defineTask more than once`);
        });
      },
      limit,
    );

    test(
      "b: a handler that finishes after the worker became ambiguous is replaced by ambiguous",
      async () => {
        await inPage(async ({ page, consoleMessages }) => {
          const r = await runScenario(page, { load: "late", path: "Def", requests: [1, 2] });
          expect(r.results).toEqual(onMainThread("late", [1, 2]));
          expect(r.inWorker).toBe(false);
          expect(r.mainCalls).toEqual([1, 2]);
          expect(r.replies.map((x) => x.kind)).toContain("ambiguous");
          expect(r.replies.map((x) => x.kind)).not.toContain("ok");
          const errors = runtimeErrors(consoleMessages);
          expect(errors).toHaveLength(1);
          expect(errors[0]).toContain("more than once");
        });
      },
      limit,
    );

    test(
      "c: a handler that throws during the fallback rerun rejects only its own request",
      async () => {
        await inPage(async ({ page, consoleMessages }) => {
          const r = await runScenario(page, { load: "page", path: "Throwing", requests: [1, 2, 3] });
          expect(r.results.map((x) => x.state)).toEqual(["resolved", "rejected", "resolved"]);
          expect(r.results[0].value).toMatchObject({ label: "throwing", n: 1, inWorker: false });
          expect(r.results[1].error?.message).toContain("handler 2 failed");
          expect(r.results[2].value).toMatchObject({ label: "throwing", n: 3, inWorker: false });
          expect(r.mainCalls).toEqual([1, 2, 3]);
          expect(r.inWorker).toBe(false);
          expect(r.replies[0]).toMatchObject({ version: 1, kind: "noHandler" });
          const errors = runtimeErrors(consoleMessages);
          expect(errors).toHaveLength(1);
          expect(errors[0]).toContain("has no handler registered for this definition");
        });
      },
      limit,
    );

    test(
      "d: a request that cannot be cloned rejects and a later fallback does not run it",
      async () => {
        await inPage(async ({ page, consoleMessages }) => {
          const r = await page.evaluate(async () => {
            const w = /** @type {any} */ (window);
            const drv = w.__drv;
            const def = w.__fww.page.Missing;
            const obs = drv.observe(def);
            const client = w.__fww.start(obs.def);
            // The function in the request makes postMessage throw.
            const bad = drv.track(client.Dispatch({ label: "unclonable", action: () => 1 }));
            // The worker has no handler for this definition, so this request triggers the fallback.
            const trigger = drv.track(client.Dispatch(2));
            await drv.settle([bad, trigger]);
            const after = drv.track(client.Dispatch(3));
            await drv.settle([after]);
            return drv.report(def, client, obs, [bad, trigger, after]);
          });
          expect(r.results[0].state).toBe("rejected");
          expect(`${r.results[0].error?.name} ${r.results[0].error?.message}`).toMatch(
            /DataCloneError|could not be cloned/,
          );
          expect(r.results[1].value).toMatchObject({ label: "missing", n: 2, inWorker: false });
          expect(r.results[2].value).toMatchObject({ label: "missing", n: 3, inWorker: false });
          // The unclonable request is not among the main-thread calls.
          expect(r.mainCalls).toEqual([2, 3]);
          expect(r.inWorker).toBe(false);
          expect(runtimeErrors(consoleMessages)).toHaveLength(1);
        });
      },
      limit,
    );

    test(
      "e: two copies of the runtime in one worker graph answer each request once (dev server only)",
      async () => {
        await withChromium(async ({ page, consoleMessages, pageErrors }) => {
          /** @type {string[]} */
          const requested = [];
          page.on("request", (req) => requested.push(req.url()));
          await openFixturePage(page, served.server.url);
          const r = await runScenario(page, { load: "twice", path: "Def", requests: [1, 2, 3] });
          // The second copy has its own URL, so the dev server really served it.
          expect(requested.some((u) => u.includes("WebWorker.fs.js?copy=2"))).toBe(true);
          expect(r.inWorker).toBe(true);
          expect(r.results).toEqual(expectedFrom("twice", [1, 2, 3], { inWorker: true, name: safeName(r.id) }));
          expect(r.mainCalls).toEqual([]);
          expect(r.replies.map((x) => x.kind)).toEqual(["ok", "ok", "ok"]);
          expect(r.replies.map((x) => x.id).sort()).toEqual([0, 1, 2]);
          expect(runtimeErrors(consoleMessages)).toEqual([]);
          expect(pageErrors).toEqual([]);
        });
      },
      limit,
    );

    test(
      "f: an explicit constructor without workerId ends in no handler and falls back",
      async () => {
        await inPage(async ({ page, consoleMessages }) => {
          const r = await runScenario(page, { load: "page", path: "NoId", requests: [1, 2] });
          expect(r.id).toBe("");
          expect(r.results).toEqual(onMainThread("no-id", [1, 2]));
          expect(r.inWorker).toBe(false);
          expect(r.mainCalls).toEqual([1, 2]);
          expect(r.replies[0]).toMatchObject({ version: 1, kind: "noHandler" });
          const errors = runtimeErrors(consoleMessages);
          expect(errors).toHaveLength(1);
          expect(errors[0]).toContain("has no handler registered for this definition");
        });
      },
      limit,
    );

    test(
      "i: a handler result that cannot be cloned rejects with a clone error and the next request still resolves",
      async () => {
        await inPage(async ({ page, consoleMessages, pageErrors }) => {
          const r = await runScenario(page, { load: "unclonable", path: "Def", requests: [1, 2] });
          expect(r.results.map((x) => x.state)).toEqual(["rejected", "resolved"]);
          expect(r.results[0].error?.message).toMatch(/DataCloneError|could not be cloned/);
          expect(r.results[1].value).toEqual({ label: "unclonable", n: 2, inWorker: true, name: safeName(r.id) });
          expect(r.inWorker).toBe(true);
          expect(r.mainCalls).toEqual([]);
          expect(r.replies.map((x) => x.kind).sort()).toEqual(["error", "ok"]);
          expect(runtimeErrors(consoleMessages)).toEqual([]);
          expect(pageErrors).toEqual([]);
        });
      },
      limit,
    );

    test(
      "j: a request with another protocol version gets noHandler and the client falls back",
      async () => {
        await inPage(async ({ page, consoleMessages }) => {
          const r = await page.evaluate(async () => {
            const w = /** @type {any} */ (window);
            const drv = w.__drv;
            const mod = await w.__fww.load.plain();
            const obs = drv.observe(mod.Def);
            const client = w.__fww.start(obs.def);
            // The hand-built message goes first, so its reply reaches the page before the real reply.
            obs.log.workers[0].postMessage({ fableWebWorker: 2, id: 99, target: mod.Def.Id, req: 5 });
            const request = drv.track(client.Dispatch(1));
            await drv.settle([request]);
            return drv.report(mod.Def, client, obs, [request]);
          });
          expect(r.replies[0]).toMatchObject({ version: 2, id: 99, kind: "noHandler" });
          expect(r.inWorker).toBe(false);
          expect(r.results).toEqual(onMainThread("plain", [1]));
          expect(r.mainCalls).toEqual([1]);
          const errors = runtimeErrors(consoleMessages);
          // The worker logs its own complaint and the page logs the mismatch of the reply.
          expect(errors.some((e) => e.includes("a request with protocol version 2 reached a worker that speaks version 1"))).toBe(
            true,
          );
          expect(errors.some((e) => e.includes("protocol version mismatch"))).toBe(true);
        });
      },
      limit,
    );

    test(
      "j: a worker that answers with protocol version 2 makes the client fall back",
      async () => {
        await inPage(async ({ page, consoleMessages }) => {
          const r = await runScenario(page, { load: "page", path: "V2", requests: [1, 2] });
          expect(r.replies[0]).toMatchObject({ version: 2, kind: "ok" });
          expect(r.inWorker).toBe(false);
          expect(r.results).toEqual(onMainThread("v2", [1, 2]));
          expect(r.mainCalls).toEqual([1, 2]);
          const errors = runtimeErrors(consoleMessages);
          expect(errors).toHaveLength(1);
          expect(errors[0]).toContain("protocol version mismatch");
        });
      },
      limit,
    );

    test(
      "k: a copied record with another constructor falls back to its own handler and never gets the other result",
      async () => {
        await inPage(async ({ page, consoleMessages }) => {
          const ids = await page.evaluate(async () => {
            const w = /** @type {any} */ (window);
            const a = await w.__fww.load.ka();
            const b = await w.__fww.load.kb();
            return { a: a.Def.Id, b: b.Def.Id, copy: w.__fww.page.Copy.Id };
          });
          expect(ids.copy).toBe(ids.a);
          expect(ids.copy).not.toBe(ids.b);
          const r = await runScenario(page, { load: "page", path: "Copy", requests: [1, 2] });
          expect(r.results).toEqual(onMainThread("A", [1, 2]));
          expect(r.inWorker).toBe(false);
          expect(r.mainCalls).toEqual([1, 2]);
          expect(r.replies[0]).toMatchObject({ version: 1, kind: "noHandler" });
          expect(r.replies.map((x) => x.kind)).not.toContain("ok");
          expect(runtimeErrors(consoleMessages)).toHaveLength(1);
        });
      },
      limit,
    );
  });

  describe("def-samepos", () => {
    /** @type {Served} */
    let served;

    beforeAll(async () => {
      served = await serveFixture("def-samepos");
    });
    afterAll(async () => {
      await served?.server.close();
    });

    test(
      "h: two definitions at the same line and column in one worker graph keep separate IDs and answer for themselves",
      async () => {
        const emitted = served.compiled.read("a/Worker.js") + served.compiled.read("b/Worker.js");
        const ids = [...emitted.matchAll(/workerId: "([^"]*)"/g)].map((m) => parseId(m[1]));
        expect(ids).toHaveLength(2);
        expect(ids[0].line).toBe(ids[1].line);
        expect(ids[0].column).toBe(ids[1].column);
        expect(ids[0].path).not.toBe(ids[1].path);

        await withChromium(async ({ page, consoleMessages, pageErrors }) => {
          await openFixturePage(page, served.server.url);
          const a = await runScenario(page, { path: "a", requests: [1, 2] });
          const b = await runScenario(page, { path: "b", requests: [1, 2] });
          expect(a.id).not.toBe(b.id);
          expect(a.inWorker).toBe(true);
          expect(b.inWorker).toBe(true);
          expect(a.results).toEqual(expectedFrom("a handler of A", [1, 2], { inWorker: true, name: safeName(a.id) }));
          // The label of B is the ID of A, read inside the worker of B, whose graph holds both modules.
          expect(b.results).toEqual(expectedFrom(a.id, [1, 2], { inWorker: true, name: safeName(b.id) }));
          expect(a.mainCalls).toEqual([]);
          expect(b.mainCalls).toEqual([]);
          expect(runtimeErrors(consoleMessages)).toEqual([]);
          expect(pageErrors).toEqual([]);
        });
      },
      limit,
    );
  });

  describe("def-stale", () => {
    /** @type {Served} */
    let served;

    beforeAll(async () => {
      served = await serveFixture("def-stale");
    });
    afterAll(async () => {
      await served?.server.close();
    });

    test(
      "g: a stale constructor after an edit of the worker file ends in no handler and never in another answer",
      async () => {
        await withChromium(async ({ page, consoleMessages }) => {
          await openFixturePage(page, served.server.url);
          const oldIds = await page.evaluate(() => {
            const w = /** @type {any} */ (window);
            return { a: w.__fww.a.Id, b: w.__fww.b.Id };
          });

          fs.appendFileSync(path.join(served.compiled.dir, "Stale.worker.fs"), "\n// edited after the page loaded\n");
          const again = await recompile(served.compiled);
          expect(again.exitCode, again.log).toBe(0);
          // The dev server has to serve the new worker file before the old definitions start.
          const entry = new URL("out/Stale.worker.js?worker_file&type=module", served.server.url).href;
          const edited = await pollUntil(
            async () => {
              const text = await (await fetch(entry)).text();
              return text.includes(oldIds.a) ? undefined : text;
            },
            { what: "the dev server to serve the edited worker file" },
          );
          expect(edited).not.toContain(oldIds.a);
          expect(edited).not.toContain(oldIds.b);

          const a = await runScenario(page, { path: "a", requests: [1, 2] });
          const b = await runScenario(page, { path: "b", requests: [1, 2] });
          expect([a.id, b.id]).toEqual([oldIds.a, oldIds.b]);
          for (const [r, label] of /** @type {const} */ ([
            [a, "A"],
            [b, "B"],
          ])) {
            expect(r.results).toEqual(onMainThread(label, [1, 2]));
            expect(r.inWorker).toBe(false);
            expect(r.mainCalls).toEqual([1, 2]);
            expect(r.replies[0]).toMatchObject({ version: 1, kind: "noHandler" });
            expect(r.replies.map((x) => x.kind)).not.toContain("ok");
          }
          const errors = runtimeErrors(consoleMessages);
          expect(errors).toHaveLength(2);
          expect(errors.every((e) => e.includes("has no handler registered for this definition"))).toBe(true);
        });
      },
      limit * 2,
    );
  });

  describe("def-hmr", () => {
    /** @type {Served} */
    let served;

    beforeAll(async () => {
      served = await serveFixture("def-hmr");
    });
    afterAll(async () => {
      await served?.server.close();
    });

    test(
      "l: an edit of a module the worker imports reloads the page and the worker still runs",
      async () => {
        await withChromium(async ({ page, consoleMessages, pageErrors }) => {
          await openFixturePage(page, served.server.url);
          const before = await runScenario(page, { path: "def", requests: [1] });
          expect(before.inWorker).toBe(true);
          expect(before.results).toEqual(expectedFrom("before", [1], { inWorker: true, name: safeName(before.id) }));

          await page.evaluate(() => {
            /** @type {any} */ (window).__marker = true;
          });
          // The edit goes into the emitted module, so the dev server sees one changed file.
          const shared = path.join(served.compiled.outDir, "Shared.js");
          expect(fs.readFileSync(shared, "utf8")).toContain('"before"');
          fs.writeFileSync(shared, fs.readFileSync(shared, "utf8").replace('"before"', '"after"'));

          // A new document has no marker. The wait survives the navigation.
          await page.waitForFunction(
            () => {
              const w = /** @type {any} */ (window);
              return w.__marker === undefined && w.__fww !== undefined;
            },
            null,
            { timeout: 30_000 },
          );
          await page.evaluate(installDriver);
          const after = await runScenario(page, { path: "def", requests: [1, 2] });
          expect(after.inWorker).toBe(true);
          expect(after.results).toEqual(expectedFrom("after", [1, 2], { inWorker: true, name: safeName(after.id) }));
          expect(after.mainCalls).toEqual([]);
          expect(runtimeErrors(consoleMessages)).toEqual([]);
          expect(consoleMessages.filter((m) => m.includes("more than once"))).toEqual([]);
          expect(pageErrors).toEqual([]);
        });
      },
      limit * 2,
    );
  });
});

describe("Fast Refresh in the dev server", () => {
  // The Fable output has the extension .fs.jsx, which @vitejs/plugin-react wraps for Fast Refresh.
  const compileOpts = { ext: ".fs.jsx" };
  const workerEntry = "out/App.worker.fs.jsx?worker_file&type=module";

  /** @param {import("playwright").Page} page */
  const results = async (page) => {
    await page.waitForFunction(() => /** @type {any} */ (window).__results, null, { timeout: 30_000 });
    return page.evaluate(() => /** @type {any} */ (window).__results);
  };

  describe("with the README exclude", () => {
    /** @type {Served} */
    let served;

    beforeAll(async () => {
      served = await serveFixture("def-fastrefresh", compileOpts);
    });
    afterAll(async () => {
      await served?.server.close();
    });

    test(
      "the worker runs and its handler runs in the worker",
      async () => {
        await withChromium(async ({ page, consoleMessages, pageErrors }) => {
          await page.goto(served.server.url);
          const r = await results(page);
          expect(r.inWorker).toBe(true);
          expect(r.result).toEqual({
            text: "point 21,42",
            inWorker: true,
            name: expect.stringMatching(/^DefFastRefresh\/App\.worker\.fs_\d+_\d+_[0-9a-f]{8}$/),
          });
          expect(runtimeErrors(consoleMessages)).toEqual([]);
          expect(pageErrors).toEqual([]);
        });
      },
      limit,
    );

    test(
      "no module of the worker graph has Fast Refresh code",
      async () => {
        const graph = await workerGraph(served.server.url, workerEntry);
        const urls = [...graph.keys()];
        // The graph has to reach the shared module and the runtime, or the check would pass on a stub.
        expect(urls.some((u) => u.includes("/out/Shared.fs.jsx"))).toBe(true);
        expect(urls.some((u) => u.includes("/fable_modules/Fable.WebWorker.0.0.0-test/WebWorker.fs.js"))).toBe(true);
        const wrapped = [...graph].filter(([, text]) => /\$RefreshReg\$|\/@react-refresh/.test(text)).map(([u]) => u);
        expect(wrapped).toEqual([]);

        // The component module of the page is wrapped, so the plugin is active in this server.
        const main = await (await fetch(new URL("out/Main.fs.jsx", served.server.url))).text();
        expect(main).toContain("$RefreshReg$");
      },
      limit,
    );
  });

  describe("without the exclude for the shared module", () => {
    /** @type {Served} */
    let served;

    beforeAll(async () => {
      served = await serveFixture("def-fastrefresh", compileOpts, {
        extraArgs: ["--config", "vite.noshared.config.mjs"],
      });
    });
    afterAll(async () => {
      await served?.server.close();
    });

    test(
      "the worker fails on window and the client falls back to the main thread",
      async () => {
        await withChromium(async ({ page, consoleMessages }) => {
          await page.goto(served.server.url);
          const r = await results(page);
          expect(r.inWorker).toBe(false);
          expect(r.result).toMatchObject({ text: "point 21,42", inWorker: false, name: "" });
          const errors = runtimeErrors(consoleMessages);
          expect(errors).toHaveLength(1);
          expect(errors[0]).toMatch(/worker script error.*window is not defined/);

          const graph = await workerGraph(served.server.url, workerEntry);
          const wrapped = [...graph.keys()].filter((u) => /\$RefreshReg\$/.test(graph.get(u) ?? ""));
          expect(wrapped.map((u) => path.basename(new URL(u).pathname))).toEqual(["Shared.fs.jsx"]);
        });
      },
      limit,
    );
  });
});
