import { defineConfig } from "vite";
import react from "@vitejs/plugin-react";

export default defineConfig({
  plugins: [
    react({
      // Fast Refresh wraps modules in code that needs window, which a worker does not have.
      // The second pattern is for the runtime: this project compiles it from source into
      // output/src/ with the .fs.jsx extension.
      exclude: [/\.worker\.(fs\.)?(jsx|tsx)$/, /src[\\/]Fable\.WebWorker[\\/]/],
    }),
  ],
  worker: { format: "es" },
});
