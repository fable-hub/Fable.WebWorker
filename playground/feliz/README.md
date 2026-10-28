# Feliz playground

A single page that shows how Fable.WebWorker behaves in a browser. It is a Feliz app on React 19 and Vite 8 that compiles the runtime and the `React.useWebWorker` hook from the sources in this repository.

## Run it

You need the .NET 10 SDK and Node 22.

```sh
dotnet tool restore   # once, in the repository root
cd playground/feliz
npm install
npm run dev
```

Open http://localhost:5173/. `npm run dev` (also `npm start`) starts `dotnet fable watch` on `src` with JSX output in `src/fableoutput`, and Vite starts after the first compile. `index.html` loads `./src/fableoutput/Main.jsx`.

The F# sources are in `src`, with `Playground.Feliz.fsproj`. The worker files are `Primes.worker.fs`, `Strict.worker.fs`, `Echo.worker.fs`, `Toggle.worker.fs` and `Broken.worker.fs`. `Main.fs` is the page, and `vite.config.js` holds the Fast Refresh exclude for this setup.

## Panels

* Panel A counts through two `React.useWebWorker` hooks, one with `Primes.Worker` and one with `{ Primes.Worker with Ctor = None }`, which runs on the main thread. The worker starts when the panel mounts. The first reply button starts a fresh client with `WebWorker.start` on each click, so its time includes the worker start. Each count resets the longest frame gap. A worker count keeps the gap near one frame (17 ms at 60 Hz). A main thread count freezes the page for the whole count, about 2 s with the default limit.
* Panel B starts fresh clients on each click and sends the four requests after every client has answered one small request, so the times leave out the worker start. A hook cannot start a variable number of clients, so the panel uses `WebWorker.start`.
* Panel C sends the number cases to one `Strict.worker.fs` client that lives as long as the page. The function value case uses a fresh `Echo.worker.fs` client. Both read `InWorker`, which the hook does not expose because it returns only the definition and a dispatch function.
* Panel D starts a fresh client for each case with `WebWorker.start`, because every case reads `InWorker` and two of them call `Terminate`.
* Panel E switches between `Toggle.Double` and `Toggle.Square`, two definitions in one file and so two workers.

## Things to try

* Rename `src/Primes.worker.fs` while the dev server runs, and change its `Compile Include` in `src/Playground.Feliz.fsproj`. The plugin writes the new file name into the page, so no F# source changes. Fable leaves `src/fableoutput/Primes.worker.jsx` behind, so delete it.
* Edit the handler in `src/Primes.worker.fs`. Vite reloads the page, because a module in a worker's import graph has no hot update boundary.
* Remove the `exclude` option from the `react()` call in `vite.config.js`. Fast Refresh then wraps the worker entries and the runtime in code that needs `window`. Every worker fails with a "worker script error" message in panel F, and all panels run on the main thread.
* Run `npm run build` and then `npm run preview`. `dist/assets` holds one chunk for each worker file, and the page behaves as it does in dev.
