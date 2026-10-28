import path from "node:path";
import AdmZip from "adm-zip";
import { beforeAll, describe, expect, test } from "vitest";
import { runEnv, testVersion } from "./harness/context.mjs";
import { compileFixture, packFixture } from "./harness/fable.mjs";
import { constructors } from "./harness/emitted.mjs";
import { build } from "./harness/vite.mjs";

/**
 * Reads a package from the run feed.
 * @param {string} id
 */
function readPackage(id) {
  const file = path.join(runEnv("FWW_FEED"), `${id}.${testVersion}.nupkg`);
  const zip = new AdmZip(file);
  // Some packers write "fable//X". Collapse the slashes so tests can use plain paths.
  const entries = zip.getEntries().map((e) => ({ name: e.entryName.replace(/\/{2,}/g, "/"), entry: e }));
  const nuspecEntry = entries.find((e) => e.name.endsWith(".nuspec"));
  if (!nuspecEntry) throw new Error(`${file} has no nuspec`);
  const nuspec = nuspecEntry.entry.getData().toString("utf8");
  const dependencies = [...nuspec.matchAll(/<dependency\s+([^>]*?)\/?>/g)].map((m) =>
    Object.fromEntries([...m[1].matchAll(/(\w+)="([^"]*)"/g)].map((a) => [a[1], a[2]])),
  );
  return { names: entries.map((e) => e.name), dependencies };
}

describe("nupkg contents", () => {
  test("the plugin package has only the DLL and depends on Fable.AST", () => {
    const pkg = readPackage("Fable.WebWorker.CompilerPlugins");
    expect(pkg.names).toContain("lib/netstandard2.0/Fable.WebWorker.CompilerPlugins.dll");
    expect(pkg.names.filter((n) => n.startsWith("fable/"))).toEqual([]);
    expect(pkg.names).toContain("README.md");
    expect(pkg.dependencies).toHaveLength(1);
    const [ast] = pkg.dependencies;
    expect(ast.id).toBe("Fable.AST");
    expect(ast.version).toBe("5.1.0");
    expect(ast.exclude).toContain("Build");
    expect(ast.exclude).toContain("Analyzers");
  });

  test("the runtime package ships its sources and depends on the plugin", () => {
    const pkg = readPackage("Fable.WebWorker");
    expect(pkg.names).toContain("fable/Fable.WebWorker.fsproj");
    expect(pkg.names).toContain("fable/WebWorker.fs");
    expect(pkg.names).toContain("README.md");
    const ids = pkg.dependencies.map((d) => d.id);
    expect(ids).toContain("Fable.Core");
    expect(ids).toContain("Fable.Promise");
    expect(ids).not.toContain("FSharp.Core");
    const plugin = pkg.dependencies.find((d) => d.id === "Fable.WebWorker.CompilerPlugins");
    expect(plugin?.version).toBe(testVersion);
  });

  test("the Feliz wrapper ships its sources and depends on the runtime only", () => {
    const pkg = readPackage("Feliz.UseWebWorker");
    expect(pkg.names.filter((n) => /^fable\/[^/]+\.fs$/.test(n))).not.toEqual([]);
    expect(pkg.names.filter((n) => /^fable\/[^/]+\.fsproj$/.test(n))).not.toEqual([]);
    expect(pkg.names).toContain("README.md");
    const ids = pkg.dependencies.map((d) => d.id);
    expect(ids).toContain("Feliz");
    expect(ids).not.toContain("Fable.WebWorker.CompilerPlugins");
    const runtime = pkg.dependencies.find((d) => d.id === "Fable.WebWorker");
    expect(runtime?.version).toBe(testVersion);
  });

  test("the Ripple wrapper ships its sources and depends on the runtime and Fable.Ripple", () => {
    const pkg = readPackage("Fable.Ripple.WebWorker");
    expect(pkg.names.filter((n) => /^fable\/[^/]+\.fs$/.test(n))).not.toEqual([]);
    expect(pkg.names.filter((n) => /^fable\/[^/]+\.fsproj$/.test(n))).not.toEqual([]);
    expect(pkg.names).toContain("README.md");
    expect(pkg.dependencies.map((d) => d.id).sort()).toEqual(["Fable.Ripple", "Fable.WebWorker"]);
    const runtime = pkg.dependencies.find((d) => d.id === "Fable.WebWorker");
    expect(runtime?.version).toBe(testVersion);
  });
});

/** @param {Awaited<ReturnType<typeof compileFixture>>} fable */
function expectPluginFromPackage(fable) {
  expect(fable.exitCode, fable.log).toBe(0);
  expect(fable.log).not.toContain("--exclude");
  const loaded = fable.log.match(/Loaded Fable\.WebWorker\.CompilerPlugins\.WorkerFactoryAttribute from (.+)/);
  expect(loaded, fable.log).not.toBeNull();
  const packages = path.join(runEnv("FWW_RUN_DIR"), "nuget-packages");
  // Fable prints the path relative to the folder it runs in.
  expect(path.resolve(fable.dir, loaded[1].trim()).toLowerCase()).toContain(path.resolve(packages).toLowerCase());
  expect(loaded[1].toLowerCase()).toContain("fable.webworker.compilerplugins");
}

/**
 * @param {Awaited<ReturnType<typeof compileFixture>>} fable
 * @param {string} ext Extension of the emitted files, for example ".ts".
 */
function expectWorkerUrl(fable, ext) {
  const file = fable.files().find((f) => f.endsWith(`LibWorker${ext}`));
  expect(file, fable.files().join("\n")).toBeDefined();
  const code = fable.read(file);
  expect(code).toContain(`new URL("./LibWorker${ext}", import.meta.url)`);
  expect(code).toMatch(/"Lib\/LibWorker\.fs:\d+:\d+:[0-9a-f]{8}"/);
}

/**
 * The runtime sources a consumer compiles from fable_modules must not use import.meta.
 * @param {Awaited<ReturnType<typeof compileFixture>>} fable
 */
function expectRuntimeWithoutImportMeta(fable) {
  const prefix = `fable_modules/Fable.WebWorker.${testVersion}/`;
  const runtime = fable.files().filter((f) => f.startsWith(prefix));
  expect(runtime, fable.files().join("\n")).not.toEqual([]);
  for (const file of runtime) expect(fable.read(file), file).not.toContain("import.meta");
}

describe("transitive chain app -> library -> package", () => {
  test("Fable loads the plugin from the package and emits the URL", async () => {
    const fable = await compileFixture("chain", { project: "App/App.fsproj", ext: ".fs.jsx" });
    expectPluginFromPackage(fable);
    expectWorkerUrl(fable, ".fs.jsx");
    expectRuntimeWithoutImportMeta(fable);
  });

  test("the same chain works with central package management", async () => {
    const fable = await compileFixture("chain-cpm", { project: "App/App.fsproj", lang: "typescript" });
    expectPluginFromPackage(fable);
    expectWorkerUrl(fable, ".ts");
  });
});

describe("worker definition inside a NuGet package", () => {
  /** @type {Awaited<ReturnType<typeof packFixture>>} */
  let packed;

  beforeAll(async () => {
    packed = await packFixture("pkgworker-lib");
  });

  /** @param {Awaited<ReturnType<typeof compileFixture>>} fable */
  function packageWorkerFile(fable) {
    const files = fable.files().filter((f) => /^fable_modules\/WLib\.[^/]+\/Lib\.worker\.fs\.(js|ts)$/.test(f));
    expect(files, fable.files().join("\n")).toHaveLength(1);
    return files[0];
  }

  for (const [label, opts, ext] of [
    ["javascript", { lang: "javascript" }, ".fs.js"],
    ["typescript", { lang: "typescript" }, ".fs.ts"],
    ["fs.jsx", { ext: ".fs.jsx" }, ".fs.js"],
  ]) {
    test(`the URL is the name of the package's output file (${label})`, async () => {
      expect(packed.exitCode, packed.log).toBe(0);
      const fable = await compileFixture("pkgworker-app", { project: "App.fsproj", outDir: "out2", ...opts });
      expect(fable.exitCode, fable.log).toBe(0);
      const file = packageWorkerFile(fable);
      expect(file.endsWith(`/Lib.worker${ext}`), file).toBe(true);
      const [ctor] = constructors(fable.read(file));
      expect(ctor.url).toBe(path.posix.basename(file));
      expect(ctor.file).toBe(ctor.url);
    });
  }

  test("vite build resolves the worker of a package compiled with -e .fs.jsx", async () => {
    expect(packed.exitCode, packed.log).toBe(0);
    const fable = await compileFixture("pkgworker-app", { project: "App.fsproj", outDir: "out", ext: ".fs.jsx" });
    expect(fable.exitCode, fable.log).toBe(0);
    const built = await build(fable.dir);
    expect(built.exitCode, built.log).toBe(0);
    expect(built.dist.some((f) => /Lib\.worker/.test(f)), built.dist.join("\n")).toBe(true);
  });
});
