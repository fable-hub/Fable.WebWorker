import { defineConfig } from "vite";
import react from "@vitejs/plugin-react";

export default defineConfig({
  // Relative asset URLs, as in the other web fixtures.
  base: "./",
  plugins: [
    react({
      // The worker entry must stay out of the Fast Refresh transform, which needs window.
      exclude: [/\.worker\.(fs\.)?(jsx|tsx)$/, /fable_modules[\\/]Fable\.WebWorker/],
    }),
  ],
  worker: { format: "es" },
  // The fixture copy links to the shared node_modules, so it keeps its own dependency cache.
  cacheDir: ".vite-cache",
  optimizeDeps: { include: ["react", "react-dom/client"] },
});
