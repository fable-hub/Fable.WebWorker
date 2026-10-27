import fs from "node:fs";
import path from "node:path";
import { compileFixture } from "./fable.mjs";
import { build, dev } from "./vite.mjs";

/**
 * Compiles a web-* fixture and fails with the Fable log when the compilation fails.
 * @param {string} name
 * @param {import("./fable.mjs").CompileOptions} [opts]
 */
export async function compile(name, opts) {
  const fable = await compileFixture(name, opts);
  if (fable.exitCode !== 0) throw new Error(`Fable failed on ${name}\n${fable.log}`);
  return fable;
}

/**
 * Waits until the fixture page has published its results into globalThis.__results and returns them.
 * A page that cannot finish its run publishes { failure } instead, and that becomes an error here.
 * @param {import("./browser.mjs").PageTools} tools
 * @param {number} [timeoutMs]
 * @returns {Promise<any>}
 */
export async function waitForResults(tools, timeoutMs = 20_000) {
  try {
    await tools.page.waitForFunction(() => globalThis.__results !== undefined, null, { timeout: timeoutMs });
  } catch (error) {
    throw new Error(
      `The page published no results within ${timeoutMs} ms.\n` +
        `Console:\n${tools.consoleMessages.join("\n")}\nPage errors:\n${tools.pageErrors.join("\n")}\n${error}`,
    );
  }
  const results = await tools.page.evaluate(() => globalThis.__results);
  if (results?.failure) throw new Error(`The page run failed: ${results.failure}`);
  return results;
}

/**
 * Opens a page of a served fixture and returns what it published together with the console output.
 * @param {import("./browser.mjs").PageTools} tools
 * @param {string} url
 * @param {number} [timeoutMs]
 */
export async function openPage(tools, url, timeoutMs) {
  await tools.page.goto(url);
  const results = await waitForResults(tools, timeoutMs);
  return { results, consoleMessages: tools.consoleMessages, pageErrors: tools.pageErrors };
}

/**
 * Starts a cold Vite dev server for the fixture copy, runs fn and stops the server.
 * @template T
 * @param {string} dir
 * @param {(server: Awaited<ReturnType<typeof dev>>) => Promise<T>} fn
 * @returns {Promise<T>}
 */
export async function withDev(dir, fn) {
  const server = await dev(dir);
  try {
    return await fn(server);
  } finally {
    await server.close();
  }
}

/**
 * The console errors that the runtime wrote, without the "error: " prefix of the harness.
 * @param {string[]} consoleMessages
 * @returns {string[]}
 */
export function runtimeErrors(consoleMessages) {
  return consoleMessages.filter((m) => m.startsWith("error: Fable.WebWorker:")).map((m) => m.slice("error: ".length));
}

/**
 * Runs vite build in production mode. Vitest sets NODE_ENV to "test", and Vite takes that over, which
 * makes import.meta.env.DEV true in the built code. The build then behaves like a dev build.
 * @param {string} dir
 * @param {{ outDir: string, env?: Record<string, string> }} opts
 */
export async function productionBuild(dir, opts) {
  const built = await build(dir, { outDir: opts.outDir, env: { ...opts.env, NODE_ENV: "production" } });
  if (built.exitCode !== 0) throw new Error(`vite build failed\n${built.log}`);
  return built;
}

/**
 * Builds the fixture from another page than index.html. The page is copied over index.html for the
 * build and the original comes back afterwards, because Vite starts from index.html.
 * @param {string} dir
 * @param {string} page File name of the page in the fixture folder, for example "with.html".
 * @param {string} outDir
 */
export async function buildFromPage(dir, page, outDir) {
  const index = path.join(dir, "index.html");
  const original = fs.readFileSync(index);
  fs.copyFileSync(path.join(dir, page), index);
  try {
    return await productionBuild(dir, { outDir });
  } finally {
    fs.writeFileSync(index, original);
  }
}

/**
 * The places where a script uses module syntax: import and export statements, dynamic import and
 * importScripts. import.meta is not one of them.
 * @param {string} text
 * @returns {string[]}
 */
export function moduleSyntax(text) {
  return text.match(/\b(?:import|export)\b(?!\s*\.)|\bimportScripts\b/g) ?? [];
}
