import { defineConfig } from "vite";
import react from "@vitejs/plugin-react";

export default defineConfig({
  plugins: [
    react({
      // Fast Refresh wraps modules in code that needs window, which a worker does not have.
      // The second pattern is for the runtime: this project compiles it from source into
      // src/fableoutput/src/ with the .jsx extension.
      exclude: [/\.worker\.jsx$/, /fableoutput[\\/]src[\\/]Fable\.WebWorker[\\/]/],
    }),
  ],
  worker: { format: "es" },
});
