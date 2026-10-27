import fs from "node:fs";
import os from "node:os";
import path from "node:path";
import { repoRoot, testVersion } from "./context.mjs";
import { dotnetEnv, run } from "./proc.mjs";

/**
 * Vitest globalSetup. Packs the repo's packages once into a feed under a fresh
 * run folder and exports FWW_RUN_DIR and FWW_FEED to the test processes.
 * FWW_KEEP=1 keeps the run folder after the run.
 */
export default async function setup() {
  const runDir = path.join(os.tmpdir(), `fable-webworker-it-${Date.now()}-${process.pid}`);
  const feed = path.join(runDir, "feed");
  fs.mkdirSync(feed, { recursive: true });

  const windows = process.platform === "win32";
  const script = path.join(repoRoot, windows ? "build.cmd" : "build.sh");
  const args = ["pack", "--version", testVersion, "--output", feed];
  const result = windows
    ? await run("cmd", ["/c", script, ...args], { cwd: repoRoot, env: dotnetEnv() })
    : await run(script, args, { cwd: repoRoot, env: dotnetEnv() });

  if (result.exitCode !== 0) {
    throw new Error(`build pack exited with code ${result.exitCode}\n${result.log}`);
  }

  process.env.FWW_RUN_DIR = runDir;
  process.env.FWW_FEED = feed;
  console.log(`[harness] packed ${testVersion} into ${feed}`);

  return () => {
    if (process.env.FWW_KEEP === "1") {
      console.log(`[harness] kept run folder ${runDir}`);
      return;
    }
    fs.rmSync(runDir, { recursive: true, force: true });
  };
}
