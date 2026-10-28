# Ripple playground

A single page that shows how Fable.Ripple.WebWorker behaves in a browser. It is a Fable.Ripple app on Vite 8 that compiles the runtime and the signals from the sources in this repository. Ripple writes the DOM directly, so the app has no React and no Vite plugin.

## Run it

You need the .NET 10 SDK and Node 22.

```sh
dotnet tool restore   # once, in the repository root
cd playground/ripple
npm install
npm run dev
```

Open http://localhost:5173/. `npm run dev` (also `npm start`) starts `dotnet fable watch` on `src` with JavaScript output in `src/fableoutput`, and Vite starts after the first compile. `index.html` loads `./src/fableoutput/Main.js`.

The F# sources are in `src`, with `Playground.Ripple.fsproj`. The worker files are `Primes.worker.fs` and `Delay.worker.fs`. `Main.fs` is the page, and `vite.config.js` sets the worker format to ES modules and keeps Fable's watch output on screen: Vite would otherwise clear the terminal that `fable watch --run vite` shares.

## Panels

* In panel A a range input writes a `Var<int>`, and `Signal.WebWorker.map` sends each value to `Primes.worker.fs`. Its handler is synchronous, so the worker runs the requests one after another, and the requests that a newer one overtook still occupy it until they finish. The two counters are `Signal.subscribe` calls on the limit and on the result, which counts the `WorkerResult.Loaded` states.
* Panel B maps a request signal through `Delay.worker.fs`, which waits for the requested time. The log has one `Signal.subscribe` on the request and one on the state.
* Panel C has its own `Signal.WebWorker.map` over `Delay.worker.fs`, so it runs in a second worker. The handler throws with `failwith`, and `WorkerResult.Failed` holds the error message.
* Panel D calls `Signal.WebWorker.start` in the function that `Html.show` runs on each mount, so every mount starts a worker. The runtime has no event for a started or terminated worker, so the page does not count them. The check is the Threads pane of the Sources panel in Chrome DevTools.

## Things to try

* Drag the slider from one end to the other in one move. The state stays at Reloading for a few seconds until the last request finishes, and results shown stays far below requests sent.
* Run `npm run build` and then `npm run preview`. `dist/assets` holds one chunk for each worker file next to the page chunk, and the worker chunks contain no Fable.Ripple code.
