import fs from "node:fs";
import path from "node:path";
import { integrationRoot } from "./context.mjs";
import { run } from "./proc.mjs";

const tscBin = path.join(integrationRoot, "node_modules", "typescript", "bin", "tsc");

/**
 * The three outputs the plugin supports. `dev` is the flag expression that the
 * plugin writes for the language.
 */
export const targets = [
  { name: "--lang typescript", opts: { lang: "typescript" }, ext: ".ts", dev: "(import.meta as any).env?.DEV" },
  { name: "--lang javascript", opts: { lang: "javascript" }, ext: ".js", dev: "import.meta.env?.DEV" },
  { name: "-e .fs.jsx", opts: { ext: ".fs.jsx" }, ext: ".fs.jsx", dev: "import.meta.env?.DEV" },
];

/**
 * @typedef {object} Constructor
 * @property {string} text The whole Object.assign(...) expression.
 * @property {string} url File name in new URL("./<file>", import.meta.url).
 * @property {string} name The worker name option.
 * @property {string} workerId
 * @property {string} file
 * @property {string} moduleUrl
 * @property {string} dev
 */

const constructorPattern =
  /Object\.assign\(\(\) => new Worker\(new URL\("\.\/([^"]*)", import\.meta\.url\), \{ type: 'module', name: "([^"]*)" \}\), \{ workerId: "([^"]*)", file: "([^"]*)", moduleUrl: ([^,]*), dev: (.*?) \}\)/g;

/**
 * Every constructor expression the plugin wrote into an emitted file.
 * @param {string} text
 * @returns {Constructor[]}
 */
export function constructors(text) {
  return [...text.matchAll(constructorPattern)].map((m) => ({
    text: m[0],
    url: m[1],
    name: m[2],
    workerId: m[3],
    file: m[4],
    moduleUrl: m[5],
    dev: m[6],
  }));
}

/**
 * Occurrences of "new Worker(" in a file, whatever the text around them.
 * @param {string} text
 */
export function countNewWorker(text) {
  return text.split("new Worker(").length - 1;
}

/**
 * Splits <project>/<path>:<line>:<column>:<hash>.
 * @param {string} id
 */
export function parseId(id) {
  const m = /^(.+):(\d+):(\d+):([0-9a-f]{8})$/.exec(id);
  if (!m) throw new Error(`Not a worker ID: ${id}`);
  return { path: m[1], line: Number(m[2]), column: Number(m[3]), hash: m[4] };
}

/**
 * The worker name option for an ID: every `:` replaced by `_`, because `:` is not allowed in Windows file names.
 * @param {string} id
 */
export const safeName = (id) => id.replaceAll(":", "_");

/**
 * Warnings and errors in a Fable log, with the source position of each.
 * @param {string} log
 * @returns {{ severity: string, file: string, line: number, column: number, message: string }[]}
 */
export function diagnostics(log) {
  // eslint-disable-next-line no-control-regex
  const plain = log.replace(/\u001b\[[0-9;]*m/g, "");
  const pattern = /^(.+?)\((\d+),(\d+)\): \(\d+,\d+\) (warning|error) FABLE: (.*)$/gm;
  return [...plain.matchAll(pattern)].map((m) => ({
    file: m[1],
    line: Number(m[2]),
    column: Number(m[3]),
    severity: m[4],
    message: m[5],
  }));
}

/**
 * Line numbers (1-based) of the lines in a file that contain a marker comment.
 * @param {string} file
 * @param {string} marker
 * @returns {number[]}
 */
export function linesWith(file, marker) {
  return fs
    .readFileSync(file, "utf8")
    .split("\n")
    .flatMap((text, i) => (text.includes(marker) ? [i + 1] : []));
}

/**
 * Runs tsc over entry files in the emitted folder with the options of a plain
 * strict TypeScript project that has no bundler types.
 * @param {string} outDir
 * @param {string[]} entries
 * @returns {Promise<{ exitCode: number, log: string, files: string[], errors: { file: string, text: string }[] }>}
 */
export async function typecheck(outDir, entries) {
  const result = await run(
    process.execPath,
    [
      tscBin,
      "--noEmit",
      "--strict",
      "--listFiles",
      "--module",
      "esnext",
      "--target",
      "es2022",
      "--lib",
      "es2022,dom",
      "--moduleResolution",
      "bundler",
      "--allowImportingTsExtensions",
      ...entries,
    ],
    { cwd: outDir },
  );
  const lines = result.log.split("\n").map((l) => l.trimEnd());
  // tsc prints some listed files relative to its working folder and some absolute.
  const files = lines
    .filter((l) => /\.tsx?$/.test(l) && !l.includes(" "))
    .map((l) => path.relative(outDir, path.resolve(outDir, l)).split(path.sep).join("/"));
  // A diagnostic without a file name (a bad option, for example) gets the file name "".
  const errors = lines
    .filter((l) => /error TS\d+/.test(l))
    .map((l) => {
      const m = /^(.+?)\(\d+,\d+\): error TS\d+/.exec(l);
      return { file: m ? m[1] : "", text: l };
    });
  return { exitCode: result.exitCode, log: result.log, files, errors };
}
