import fs from "node:fs";
import net from "node:net";
import path from "node:path";
import { integrationRoot } from "./context.mjs";
import { listFiles } from "./fable.mjs";
import { run, start } from "./proc.mjs";

const viteBin = path.join(integrationRoot, "node_modules", "vite", "bin", "vite.js");

/**
 * Makes the harness's node_modules visible to a fixture copy. A symlink keeps
 * Vite's resolution of the config file imports and plugins working.
 * @param {string} dir
 */
function linkNodeModules(dir) {
  const link = path.join(dir, "node_modules");
  if (!fs.existsSync(link)) {
    fs.symlinkSync(path.join(integrationRoot, "node_modules"), link, "junction");
  }
}

/** @returns {Promise<number>} */
function freePort() {
  return new Promise((resolve, reject) => {
    const server = net.createServer();
    server.once("error", reject);
    server.listen(0, "127.0.0.1", () => {
      const { port } = /** @type {net.AddressInfo} */ (server.address());
      server.close(() => resolve(port));
    });
  });
}

/**
 * @param {string} url
 * @param {ReturnType<typeof start>} proc
 * @param {number} timeoutMs
 */
async function waitForServer(url, proc, timeoutMs) {
  const deadline = Date.now() + timeoutMs;
  while (Date.now() < deadline) {
    if (proc.exited()) throw new Error(`vite exited before it served ${url}\n${proc.log()}`);
    /** @type {Response | undefined} */
    let res;
    try {
      res = await fetch(url);
    } catch {
      // The server is not up yet.
    }
    if (res?.ok) return;
    if (res) {
      // A server that answers with an error keeps answering with it, so waiting longer only hides the reason.
      const body = await res.text();
      await proc.stop();
      throw new Error(`vite answered ${res.status} for ${url}\n${body.slice(0, 2000)}\n${proc.log()}`);
    }
    await new Promise((r) => setTimeout(r, 200));
  }
  await proc.stop();
  throw new Error(`vite did not serve ${url} within ${timeoutMs} ms\n${proc.log()}`);
}

/**
 * Runs "vite build" in the fixture copy. NODE_ENV is "production" unless opts.env sets another
 * value, because a NODE_ENV of "test" (set by vitest) makes import.meta.env.DEV true in the built code.
 * @param {string} dir Fixture copy, as returned by compileFixture.
 * @param {{ outDir?: string, extraArgs?: string[], env?: Record<string, string> }} [opts]
 * @returns {Promise<{ exitCode: number, log: string, distDir: string, dist: string[], read: (rel: string) => string }>}
 */
export async function build(dir, opts = {}) {
  linkNodeModules(dir);
  const outDir = opts.outDir ?? "dist";
  const result = await run(
    process.execPath,
    [viteBin, "build", "--outDir", outDir, "--emptyOutDir", ...(opts.extraArgs ?? [])],
    { cwd: dir, env: { ...process.env, NODE_ENV: "production", ...opts.env } },
  );
  const distDir = path.resolve(dir, outDir);
  return {
    exitCode: result.exitCode,
    log: result.log,
    distDir,
    dist: fs.existsSync(distDir) ? listFiles(distDir) : [],
    read: (rel) => fs.readFileSync(path.join(distDir, rel), "utf8"),
  };
}

/**
 * Starts "vite preview" on a free port. Needs a finished build in the same folder.
 * @param {string} dir
 * @param {{ outDir?: string, extraArgs?: string[] }} [opts]
 * @returns {Promise<{ url: string, close: () => Promise<void>, log: () => string }>}
 */
export function preview(dir, opts = {}) {
  return serve(dir, "preview", ["--outDir", opts.outDir ?? "dist", ...(opts.extraArgs ?? [])]);
}

/**
 * Starts the Vite dev server on a free port.
 * @param {string} dir
 * @param {{ extraArgs?: string[] }} [opts]
 * @returns {Promise<{ url: string, close: () => Promise<void>, log: () => string }>}
 */
export function dev(dir, opts = {}) {
  return serve(dir, "dev", opts.extraArgs ?? []);
}

/**
 * Starts Vite on a free port. The port is free when freePort returns it, and another process can
 * take it before Vite binds it. Vite then exits because of --strictPort, and the start is tried
 * again with a new port, up to three times.
 * @param {string} dir
 * @param {"dev" | "preview"} command
 * @param {string[]} extraArgs
 */
async function serve(dir, command, extraArgs) {
  linkNodeModules(dir);
  for (let attempt = 1; ; attempt++) {
    const port = await freePort();
    const proc = start(
      process.execPath,
      [viteBin, command, "--host", "127.0.0.1", "--port", String(port), "--strictPort", ...extraArgs],
      { cwd: dir },
    );
    const url = `http://127.0.0.1:${port}/`;
    try {
      await waitForServer(url, proc, 20_000);
    } catch (err) {
      if (attempt < 3 && proc.exited() && /Port \d+ is already in use/.test(proc.log())) continue;
      throw err;
    }
    return { url, close: () => proc.stop(), log: proc.log };
  }
}
