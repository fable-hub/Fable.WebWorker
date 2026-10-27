import { defineConfig } from "vitest/config";

// The worker projects install worker-scope stubs before the runtime module loads, which the page
// tests must not see. Each project runs its files in separate processes.
export default defineConfig({
  test: {
    projects: [
      {
        test: {
          name: "page",
          environment: "node",
          include: ["out/Runtime.test.js"],
        },
      },
      {
        test: {
          name: "worker",
          environment: "node",
          include: ["out/Worker.test.js"],
          setupFiles: ["./worker-setup.mjs"],
        },
      },
      {
        test: {
          name: "foreign",
          environment: "node",
          include: ["out/ForeignState.test.js"],
          setupFiles: ["./worker-setup.mjs", "./foreign-setup.mjs"],
        },
      },
    ],
  },
});
