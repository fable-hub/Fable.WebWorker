import { defineConfig } from "vite";
import react from "@vitejs/plugin-react";

export default defineConfig({
  plugins: [
    react({
      exclude: [
        /\.worker\.(fs\.)?(jsx|tsx)$/,
        /Shared\.fs\.(jsx|tsx)$/, // a module that a worker imports
        /fable_modules[\\/]Fable\.WebWorker/, // optional
      ],
    }),
  ],
  worker: { format: "es" },
  // The fixture copy links to the shared node_modules, so it keeps its own dependency cache.
  cacheDir: ".vite-cache",
  optimizeDeps: { include: ["react", "react-dom/client"] },
});
