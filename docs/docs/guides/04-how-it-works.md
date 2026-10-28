---
title: How the plugin works
sidebar_position: 4
slug: how-it-works
description: The constructor the plugin adds to a define call, how worker IDs are built, and how to use the plugin with your own runtime.
---

## What the plugin emits

For a `define` call without a constructor (JavaScript, no `-o`):

```js
Object.assign(
  () => new Worker(new URL("./Primes.worker.fs.js", import.meta.url), { type: 'module', name: "<name>" }),
  { workerId: "<id>", file: "Primes.worker.fs.js", moduleUrl: import.meta.url, dev: import.meta.env?.DEV }
)
```

`<name>` is the ID with every `:` replaced by `_`, because webpack names a worker chunk after the `name` of the first definition in the file and Windows does not allow `:` in file names. The runtime routes requests by `workerId`, never by `name`, which only labels the worker in DevTools and is `self.name` inside it.

TypeScript output reads `(import.meta as any).env?.DEV` and wraps the expression in `(... as any)`, so it type-checks without Vite's client types and under `strictNullChecks`.

The URL is the output file name. Without `-o` Fable writes `.fs.js` (`.fs.ts`), and with `-o` it writes `.js` (`.ts`). `-e` replaces either. Worker files from NuGet packages always get `.fs.js` (`.fs.ts`).

## Worker IDs

The ID is `<project>/<path>:<line>:<column>:<hash>`. Project and path come from the nearest `.fsproj` or `.fableproj` above the source file, and the hash is the first 8 hex digits of the file's SHA-256 with line endings normalized to LF. Every edit changes all IDs in the file, so a page that holds an old constructor after a hot reload gets "noHandler" and cannot reach a `define` that moved to the old position.

## Custom runtimes

`[<WorkerFactory>]` from `Fable.WebWorker.CompilerPlugins` works on any static member whose last parameter is the only optional one and has the type `unit -> 'T`. The plugin appends the constructor there, and the member reads `ctor?workerId`, `ctor?file`, `ctor?moduleUrl` and `ctor?dev`. Install `Fable.WebWorker.CompilerPlugins` on its own for this.

A call that passes its own constructor is left alone and takes the ID from the constructor's `workerId` property. A plain function has none, so its requests end in "noHandler" on the main thread. `?ctor = None` counts as no argument. A custom constructor must start a fresh worker that runs this runtime, or its requests never settle.

The attribute is documented in the [API reference](/api/fable-webworker-compilerplugins).
