import { defineConfig } from "vite";
import react from "@vitejs/plugin-react";

// The same setup without the exclude for Shared, which the worker imports.
export default defineConfig({
  plugins: [
    react({
      exclude: [/\.worker\.(fs\.)?(jsx|tsx)$/, /fable_modules[\\/]Fable\.WebWorker/],
    }),
  ],
  worker: { format: "es" },
  // The fixture copy links to the shared node_modules, so it keeps its own dependency cache.
  cacheDir: ".vite-cache",
  optimizeDeps: { include: ["react", "react-dom/client"] },
});
