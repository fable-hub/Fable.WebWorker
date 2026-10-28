// The start page lists these cards. A recipe page lives at /recipes/<slug>.
export interface Recipe {
  slug: string;
  title: string;
  summary: string;
}

export const recipes: Recipe[] = [
  {
    slug: 'responsive-computation',
    title: 'Keep the page responsive during a heavy computation',
    summary: 'A frame counter keeps running while a worker counts primes and freezes while the main thread does.',
  },
  {
    slug: 'search-while-typing',
    title: 'Search a large list while the user types',
    summary: 'A worker holds 200,000 names and answers each keystroke with ten matches and a count, and the page keeps only the newest answer.',
  },
  {
    slug: 'process-a-file',
    title: 'Process a file the user picks',
    summary: 'A picked File goes to a worker that counts lines and words and computes a SHA-256 hash.',
  },
  {
    slug: 'image-pixels',
    title: 'Edit image pixels without freezing the page',
    summary: 'ImageData goes to a worker for grayscale and a box blur with a radius slider, with the round-trip time shown.',
  },
  {
    slug: 'several-workers',
    title: 'Spread work across several workers',
    summary: 'One prime count is split into chunks for 1, 2, 4 and as many clients as the device has cores, with the elapsed times compared.',
  },
  {
    slug: 'progress',
    title: 'Show progress of a long job',
    summary: 'A long job is cut into chunks sent one after another, and a progress bar and a partial result update after each reply.',
  },
  {
    slug: 'cancel',
    title: 'Cancel a job that is no longer needed',
    summary: 'Terminate stops a running job at once, the page ignores its promise, and the next job starts on a fresh client.',
  },
  {
    slug: 'errors',
    title: 'Handle errors from the worker',
    summary: 'A throwing handler and an uncloneable request reject the promise, a worker that fails to load falls back to the main thread, and InWorker tells which.',
  },
  {
    slug: 'feliz-component',
    title: 'Run a worker from a Feliz component',
    summary: 'React.useWebWorker starts in an effect, keeps dispatch stable per definition, and stops on unmount or when the definition changes.',
  },
  {
    slug: 'ripple-component',
    title: 'Run a worker from a Fable.Ripple component',
    summary: 'Signal.WebWorker.map turns a request Var into Loading, Reloading, Loaded and Failed and drops overtaken results; start ties a worker to a scope.',
  },
  {
    slug: 'testing',
    title: 'Test code that uses workers',
    summary: 'Node and jsdom have no Worker, so handlers run on the main thread; Ctor = None forces that, and a browser runner with warmUp runs real workers.',
  },
  {
    slug: 'electron',
    title: 'Ship workers in an Electron app',
    summary: 'Vite with base "./" and worker.format es or iife for a renderer that loads from file://, plus the NODE_ENV and Fast Refresh settings.',
  },
  {
    slug: 'shared-code',
    title: 'Share types and helpers between page and worker',
    summary: 'Request and result types and pure helpers live in a module without define, ahead of the worker file in compile order, free of DOM code. One Msg union serves several operations.',
  },
];
