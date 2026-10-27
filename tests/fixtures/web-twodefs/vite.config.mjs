export default {
  // Relative asset URLs, so the build also loads from file:// in Electron.
  base: "./",
  // The format comes from the test, which builds the fixture once per format.
  worker: { format: process.env.WORKER_FORMAT ?? "es" },
};
