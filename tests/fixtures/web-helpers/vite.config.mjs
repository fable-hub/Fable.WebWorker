export default {
  // Relative asset URLs, so the build also loads from file:// in Electron.
  base: "./",
  worker: { format: process.env.WORKER_FORMAT ?? "es" },
};
