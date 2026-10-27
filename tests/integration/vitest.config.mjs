import { defineConfig } from "vitest/config";

export default defineConfig({
  test: {
    environment: "node",
    testTimeout: 300_000,
    hookTimeout: 600_000,
    // Fable runs and the shared pack must not race.
    fileParallelism: false,
    globalSetup: ["./harness/pack.mjs"],
  },
});
