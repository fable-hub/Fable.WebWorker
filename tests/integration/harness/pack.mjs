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
  // GitHub's Windows runners report the temp folder by its 8.3 short name (C:\Users\RUNNER~1\...), and
  // the Vite dev server refuses to serve any path with such a segment. fs.realpathSync.native returns
  // the long name.
  const tmp = fs.realpathSync.native(os.tmpdir());
  const runDir = path.join(tmp, `fable-webworker-it-${Date.now()}-${process.pid}`);
  const feed = path.join(runDir, "feed");
  fs.mkdirSync(feed, { recursive: true });

  // FWW_PREPACKED_FEED points to a folder that already holds the 0.0.0-test packages. Parallel test
  // runs use it so that they do not build the same projects at the same time.
  const prepacked = process.env.FWW_PREPACKED_FEED;
  if (prepacked) {
    fs.cpSync(prepacked, feed, { recursive: true });
  } else {
    const windows = process.platform === "win32";
    const script = path.join(repoRoot, windows ? "build.cmd" : "build.sh");
    const args = ["pack", "--version", testVersion, "--output", feed];
    const result = windows
      ? await run("cmd", ["/c", script, ...args], { cwd: repoRoot, env: dotnetEnv() })
      : await run(script, args, { cwd: repoRoot, env: dotnetEnv() });

    if (result.exitCode !== 0) {
      throw new Error(`build pack exited with code ${result.exitCode}\n${result.log}`);
    }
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
