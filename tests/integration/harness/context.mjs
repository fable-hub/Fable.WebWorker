import path from "node:path";
import { fileURLToPath } from "node:url";

export const integrationRoot = path.resolve(path.dirname(fileURLToPath(import.meta.url)), "..");
export const repoRoot = path.resolve(integrationRoot, "..", "..");
export const fixturesRoot = path.join(repoRoot, "tests", "fixtures");

/** The version every packed package gets in a test run. */
export const testVersion = "0.0.0-test";

/**
 * Reads a variable that the pack global setup exports.
 * @param {"FWW_RUN_DIR" | "FWW_FEED"} name
 * @returns {string}
 */
export function runEnv(name) {
  const value = process.env[name];
  if (!value) {
    throw new Error(`${name} is not set. The harness needs the vitest globalSetup in harness/pack.mjs.`);
  }
  return value;
}
