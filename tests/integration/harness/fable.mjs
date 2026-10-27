import fs from "node:fs";
import path from "node:path";
import { fixturesRoot, repoRoot, runEnv } from "./context.mjs";
import { dotnetEnv, run } from "./proc.mjs";

let counter = 0;

// Build output and tool folders that never belong in a fixture copy.
const skipped = new Set(["bin", "obj", "node_modules", "fable_modules", ".fable", "out", "dist"]);

/**
 * @typedef {object} CompileOptions
 * @property {"javascript" | "typescript" | "python"} [lang] Passed as --lang when set.
 * @property {string} [ext] Passed as -e when set, for example ".fs.jsx".
 * @property {string | null} [outDir] Output folder relative to the fixture copy, nested paths allowed. Default "out". Null passes no -o, so Fable writes next to the sources.
 * @property {string} [project] Project file relative to the fixture root. Default is the only fsproj there.
 * @property {string[]} [extraArgs] Appended to the dotnet fable command line.
 */

/**
 * @typedef {object} CompiledFixture
 * @property {string} dir Fresh copy of the fixture.
 * @property {string} outDir Absolute output folder. The fixture copy itself when compiled without -o.
 * @property {number} exitCode Exit code of dotnet fable.
 * @property {string} log stdout and stderr of dotnet tool restore and dotnet fable.
 * @property {() => string[]} files Emitted files relative to outDir, with forward slashes.
 * @property {(rel: string) => string} read Reads an emitted file as UTF-8.
 * @property {{ args: string[], env: Record<string, string | undefined> }} command What recompile runs.
 */

/**
 * Copies tests/fixtures/<name> into the run folder and compiles it with Fable
 * against the packages in the run feed. Every call makes a new copy, so edits
 * that a test makes in place never reach another test. Never throws on a
 * non-zero exit code.
 * @param {string} name
 * @param {CompileOptions} [opts]
 * @returns {Promise<CompiledFixture>}
 */
export async function compileFixture(name, opts = {}) {
  const runDir = runEnv("FWW_RUN_DIR");
  const feed = runEnv("FWW_FEED");
  const source = path.join(fixturesRoot, name);
  if (!fs.existsSync(source)) {
    throw new Error(`Fixture ${name} not found at ${source}`);
  }

  const dir = path.join(runDir, "fixtures", `${name}-${++counter}`);
  copyDir(source, dir);
  fs.writeFileSync(path.join(dir, "nuget.config"), nugetConfig(feed));
  fs.mkdirSync(path.join(dir, ".config"), { recursive: true });
  fs.copyFileSync(path.join(repoRoot, ".config", "dotnet-tools.json"), path.join(dir, ".config", "dotnet-tools.json"));
  fs.copyFileSync(path.join(repoRoot, "global.json"), path.join(dir, "global.json"));

  const project = opts.project ?? onlyProject(dir);
  const outName = opts.outDir === undefined ? "out" : opts.outDir;
  const args = ["fable", project, ...(outName === null ? [] : ["-o", outName])];
  if (opts.lang) args.push("--lang", opts.lang);
  if (opts.ext) args.push("-e", opts.ext);
  args.push("--noCache", ...(opts.extraArgs ?? []));

  // One package folder per run, shared by every fixture of the run.
  const env = dotnetEnv({ NUGET_PACKAGES: path.join(runDir, "nuget-packages") });
  const restore = await run("dotnet", ["tool", "restore"], { cwd: dir, env });
  let exitCode = restore.exitCode;
  let log = `> dotnet tool restore\n${restore.log}`;
  if (exitCode === 0) {
    const fable = await run("dotnet", args, { cwd: dir, env });
    exitCode = fable.exitCode;
    log += `\n> dotnet ${args.join(" ")}\n${fable.log}`;
  }

  const outDir = path.resolve(dir, outName ?? ".");
  return {
    dir,
    outDir,
    exitCode,
    log,
    files: () => (fs.existsSync(outDir) ? listFiles(outDir) : []),
    read: (rel) => fs.readFileSync(path.join(outDir, rel), "utf8"),
    command: { args, env },
  };
}

/**
 * Copies tests/fixtures/<name> into the run folder and packs it with dotnet pack into the run
 * feed. Fixtures compiled afterwards can reference the package by its id and the test version.
 * @param {string} name
 * @returns {Promise<{ exitCode: number, log: string }>}
 */
export async function packFixture(name) {
  const runDir = runEnv("FWW_RUN_DIR");
  const feed = runEnv("FWW_FEED");
  const source = path.join(fixturesRoot, name);
  if (!fs.existsSync(source)) {
    throw new Error(`Fixture ${name} not found at ${source}`);
  }

  const dir = path.join(runDir, "fixtures", `${name}-pack-${++counter}`);
  copyDir(source, dir);
  fs.writeFileSync(path.join(dir, "nuget.config"), nugetConfig(feed));
  fs.copyFileSync(path.join(repoRoot, "global.json"), path.join(dir, "global.json"));

  const env = dotnetEnv({ NUGET_PACKAGES: path.join(runDir, "nuget-packages") });
  const result = await run("dotnet", ["pack", onlyProject(dir), "--output", feed], { cwd: dir, env });
  return { exitCode: result.exitCode, log: `> dotnet pack\n${result.log}` };
}

/**
 * Runs the same dotnet fable command again in the fixture copy, after the test
 * edited files there. The emitted files of the first run stay in the output folder.
 * @param {CompiledFixture} compiled
 * @returns {Promise<CompiledFixture>}
 */
export async function recompile(compiled) {
  const { args, env } = compiled.command;
  const fable = await run("dotnet", args, { cwd: compiled.dir, env });
  return { ...compiled, exitCode: fable.exitCode, log: `> dotnet ${args.join(" ")}\n${fable.log}` };
}

/** @param {string} feed */
function nugetConfig(feed) {
  return `<?xml version="1.0" encoding="utf-8"?>
<configuration>
  <packageSources>
    <clear />
    <add key="run-feed" value="${feed}" />
    <add key="nuget.org" value="https://api.nuget.org/v3/index.json" />
  </packageSources>
</configuration>
`;
}

/** @param {string} dir */
function onlyProject(dir) {
  const projects = fs.readdirSync(dir).filter((f) => f.endsWith(".fsproj"));
  if (projects.length !== 1) {
    throw new Error(`Expected exactly one fsproj in ${dir}, found ${projects.length}. Pass opts.project.`);
  }
  return projects[0];
}

/**
 * @param {string} from
 * @param {string} to
 */
function copyDir(from, to) {
  fs.cpSync(from, to, {
    recursive: true,
    filter: (src) => src === from || !skipped.has(path.basename(src)),
  });
}

/**
 * @param {string} root
 * @returns {string[]}
 */
export function listFiles(root) {
  /** @type {string[]} */
  const result = [];
  const walk = (current) => {
    for (const entry of fs.readdirSync(current, { withFileTypes: true })) {
      const full = path.join(current, entry.name);
      if (entry.isDirectory()) walk(full);
      else result.push(path.relative(root, full).split(path.sep).join("/"));
    }
  };
  walk(root);
  return result.sort();
}
