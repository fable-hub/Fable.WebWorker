# Playground

A single page that shows how Fable.WebWorker behaves in a browser. It is a Feliz app on React 19 and Vite 8 that compiles the runtime and the `React.useWebWorker` hook from the sources in this repository.

## Run it

You need the .NET 10 SDK and Node 22.

```sh
dotnet tool restore   # once, in the repository root
cd playground
npm install
npm run dev
```

Open http://localhost:5173/. `npm run dev` starts `dotnet fable watch`, and Vite starts after the first compile. `index.html` loads `./output/Main.fs.jsx`.

The worker files are `Primes.worker.fs`, `Strict.worker.fs`, `Echo.worker.fs`, `Toggle.worker.fs` and `Broken.worker.fs`. `Main.fs` is the page, and `vite.config.js` holds the Fast Refresh exclude for this setup.

## Panels

* Panel A counts with clients that start with the page and resets the longest frame gap at each count. A worker count keeps the gap near one frame (17 ms at 60 Hz). A main thread count freezes the page for the whole count, about 2 s with the default limit.
* Panel B starts fresh clients on each click and sends the four requests after every client has answered one small request, so the times leave out the worker start.
* Panel C sends the number cases to one `Strict.worker.fs` client that lives as long as the page. The function value case uses a fresh `Echo.worker.fs` client.
* Panel D starts a fresh client for each case.
* Panel E switches between `Toggle.Double` and `Toggle.Square`, two definitions in one file and so two workers.

## Things to try

* Rename `Primes.worker.fs` while the dev server runs, and change its `Compile Include` in `Playground.fsproj`. The plugin writes the new file name into the page, so no F# source changes. Fable leaves `output/Primes.worker.fs.jsx` behind, so delete it.
* Edit the handler in `Primes.worker.fs`. Vite reloads the page, because a module in a worker's import graph has no hot update boundary.
* Remove the `exclude` option from the `react()` call in `vite.config.js`. Fast Refresh then wraps the worker entries and the runtime in code that needs `window`. Every worker fails with a "worker script error" message in panel F, and all panels run on the main thread.
* Run `npm run build` and then `npx vite preview`. `dist/assets` holds one chunk for each worker file, and the page behaves as it does in dev.
