export default {
  worker: { format: "es" },
  // Without the HMR connection the page keeps its old code after an edit.
  server: { hmr: false },
};
