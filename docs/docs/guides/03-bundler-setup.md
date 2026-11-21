---
title: Bundler setup
sidebar_position: 3
slug: bundler-setup
description: Vite settings for the emitted worker form, the Fast Refresh exclude, and how webpack 5 bundles it.
---

## Vite

Set `worker.format` to `'es'` or `'iife'`. Both give one self-contained worker file. An Electron app that loads the build from `file://` also needs `base: './'`.

`NODE_ENV=development` or `test` turns `vite build` into a development build, so `import.meta.env.DEV` is true. The runtime then reports a definition as inlined when the file name in its `import.meta.url` differs from the output file name the plugin recorded. A build that keeps each worker module in its own file under that name reports nothing.

## Fast Refresh

`@vitejs/plugin-react` wraps modules for Fast Refresh, and a wrapped module fails in a worker with `window is not defined`. plugin-react 6 transforms only `.jsx` and `.tsx`, so `.fs.js` and `.fs.ts` output needs nothing. For `.fs.jsx` and `.fs.tsx`, exclude the worker entries and every project module a worker imports that exports a PascalCase name:

```js
react({
  exclude: [
    /\.worker\.(fs\.)?(jsx|tsx)$/,
    /Shared\.fs\.(jsx|tsx)$/, // a module that a worker imports
    /fable_modules[\\/]Fable\.WebWorker/, // optional: the package's runtime is .fs.js and never wrapped
  ],
}),
```

A runtime compiled from a project reference with `-e .fs.jsx` lands in your output folder as `.fs.jsx` and needs a pattern for that path instead.

Editing a module in a worker's import graph reloads the page, because the worker's copy has no hot-update boundary.

## webpack

webpack 5 also bundles the emitted form. This documentation site uses it through Docusaurus 3.10 (webpack 5.112) with `-e .jsx` output, and its live examples run in workers in the dev server and in the production build. webpack emits one worker chunk per worker file, named after the `name` of the first definition it meets in that file (the ID with `_` for `:`, so the file names are valid on Windows). It runs the chunk as a classic worker, because webpack drops `type: 'module'` from the constructor options, which does no harm for a self-contained chunk. webpack 5.112 defines `import.meta.env.DEV` from its mode: true under `docusaurus start`, false in `docusaurus build`. Docusaurus 3.10 has no Fast Refresh, so it needs no exclude. The test suite of this repository covers Vite 8 only, and these webpack facts come from this site.
