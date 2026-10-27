import { spawn, spawnSync } from "node:child_process";
import path from "node:path";

const windows = process.platform === "win32";

/**
 * Environment for child processes that run dotnet. When DOTNET_ROOT is set, its folder and its
 * tools folder come first on PATH, so a dotnet that is not on PATH still starts. Without
 * DOTNET_ROOT, PATH stays as it is.
 * @param {Record<string, string | undefined>} [extra]
 * @returns {Record<string, string | undefined>}
 */
export function dotnetEnv(extra = {}) {
  const env = { ...process.env, DOTNET_CLI_TELEMETRY_OPTOUT: "1", DOTNET_NOLOGO: "1" };
  const dotnetRoot = process.env.DOTNET_ROOT;
  if (dotnetRoot) {
    // Windows spells the variable "Path", and the copy of process.env loses its case-insensitive lookup.
    const key = Object.keys(env).find((k) => k.toUpperCase() === "PATH") ?? "PATH";
    env[key] = [dotnetRoot, path.join(dotnetRoot, "tools"), env[key]].filter(Boolean).join(path.delimiter);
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
