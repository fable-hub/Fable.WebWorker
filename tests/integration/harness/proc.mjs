import { spawn, spawnSync } from "node:child_process";
import fs from "node:fs";
import path from "node:path";

const windows = process.platform === "win32";
const dotnetRoot = windows ? undefined : "/root/.dotnet";

/**
 * Environment for child processes that run dotnet. Adds /root/.dotnet to PATH
 * when it exists, because the SDK in the dev container is not on PATH.
 * @param {Record<string, string | undefined>} [extra]
 * @returns {Record<string, string | undefined>}
 */
export function dotnetEnv(extra = {}) {
  const env = { ...process.env, DOTNET_CLI_TELEMETRY_OPTOUT: "1", DOTNET_NOLOGO: "1" };
  if (dotnetRoot && fs.existsSync(dotnetRoot)) {
    env.PATH = [dotnetRoot, path.join(dotnetRoot, "tools"), env.PATH].join(path.delimiter);
    env.DOTNET_ROOT ??= dotnetRoot;
  }
  return { ...env, ...extra };
}

/**
 * Runs a command to completion and captures stdout and stderr as one log.
 * Never rejects on a non-zero exit code. A failure to start gives exitCode -1.
 * @param {string} command
 * @param {string[]} args
 * @param {{ cwd?: string, env?: Record<string, string | undefined>, timeoutMs?: number }} [opts]
 * @returns {Promise<{ exitCode: number, log: string }>}
 */
export function run(command, args, opts = {}) {
  return new Promise((resolve) => {
    let log = "";
    const child = spawn(command, args, {
      cwd: opts.cwd,
      env: opts.env ?? process.env,
      stdio: ["ignore", "pipe", "pipe"],
    });
    const append = (chunk) => (log += chunk.toString());
    child.stdout.on("data", append);
    child.stderr.on("data", append);
    const timer = opts.timeoutMs
      ? setTimeout(() => {
          log += `\n[harness] killed after ${opts.timeoutMs} ms\n`;
          killTree(child);
        }, opts.timeoutMs)
      : undefined;
    child.on("error", (err) => {
      clearTimeout(timer);
      resolve({ exitCode: -1, log: log + String(err) });
    });
    child.on("close", (code) => {
      clearTimeout(timer);
      resolve({ exitCode: code ?? -1, log });
    });
  });
}

/**
 * Starts a long-running process and exposes its output so far.
 * @param {string} command
 * @param {string[]} args
 * @param {{ cwd?: string, env?: Record<string, string | undefined> }} [opts]
 * @returns {{ child: import("node:child_process").ChildProcess, log: () => string, exited: () => boolean, stop: () => Promise<void> }}
 */
export function start(command, args, opts = {}) {
  let log = "";
  let exited = false;
  const child = spawn(command, args, {
    cwd: opts.cwd,
    env: opts.env ?? process.env,
    stdio: ["ignore", "pipe", "pipe"],
  });
  child.stdout.on("data", (c) => (log += c.toString()));
  child.stderr.on("data", (c) => (log += c.toString()));
  const done = new Promise((resolve) => {
    child.on("close", () => {
      exited = true;
      resolve(undefined);
    });
    child.on("error", (err) => {
      log += String(err);
      exited = true;
      resolve(undefined);
    });
  });
  return {
    child,
    log: () => log,
    exited: () => exited,
    stop: async () => {
      if (!exited) killTree(child);
      await done;
    },
  };
}

/** @param {import("node:child_process").ChildProcess} child */
function killTree(child) {
  if (child.pid === undefined) return;
  if (windows) {
    spawnSync("taskkill", ["/pid", String(child.pid), "/T", "/F"]);
  } else {
    child.kill("SIGTERM");
  }
}
