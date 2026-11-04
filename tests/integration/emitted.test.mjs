import fs from "node:fs";
import path from "node:path";
import { beforeAll, describe, expect, test } from "vitest";
import { compileFixture, recompile } from "./harness/fable.mjs";
import {
  constructors,
  countNewWorker,
  diagnostics,
  linesWith,
  parseId,
  safeName,
  targets,
  typecheck,
} from "./harness/emitted.mjs";

const typescript = targets[0];
const javascript = targets[1];
// The TypeScript compiles of twodefs and shapes are shared with "strict TypeScript", so checking them costs no compile.
const sharedTargets = [javascript, typescript];
const python = { name: "--lang python", opts: { lang: "python" } };

/** @type {Map<string, ReturnType<typeof compileFixture>>} */
const cache = new Map();

/**
 * Compiles a fixture once per target. Tests that edit the copy call compileFixture themselves.
 * @param {string} fixture
 * @param {{ name: string, opts: import("./harness/fable.mjs").CompileOptions }} target
 */
function compiled(fixture, target) {
  const key = `${fixture} ${target.name}`;
  if (!cache.has(key)) cache.set(key, compileFixture(fixture, target.opts));
  return /** @type {ReturnType<typeof compileFixture>} */ (cache.get(key));
}

/**
 * The text a Vite build needs to find: the literal URL with the options after it.
 * @param {string} file
 * @param {string} id
 */
const viteForm = (file, id) =>
  `new Worker(new URL("./${file}", import.meta.url), { type: 'module', name: "${id}" })`;

describe("basic", () => {
  describe.each(targets)("$name", (target) => {
    const own = `App.worker${target.ext}`;
    /** @type {Awaited<ReturnType<typeof compileFixture>>} */
    let fable;
    /** @type {string} */
    let text;

    beforeAll(async () => {
      fable = await compiled("basic", target);
      if (fable.exitCode === 0) text = fable.read(own);
    });

    test("the worker file has one constructor that points at its own file", () => {
      expect(fable.exitCode, fable.log).toBe(0);
      expect(countNewWorker(text)).toBe(1);
      const [ctor] = constructors(text);
      expect(ctor.url).toBe(own);
      expect(text).toContain(viteForm(own, ctor.name));
      expect(countNewWorker(fable.read(`Main${target.ext}`))).toBe(0);
    });

    test("the constructor object carries workerId, file, moduleUrl and the dev flag", () => {
      const [ctor] = constructors(text);
      expect(ctor.name).toBe(safeName(ctor.workerId));
      expect(ctor.file).toBe(ctor.url);
      expect(ctor.moduleUrl).toBe("import.meta.url");
      expect(ctor.dev).toBe(target.dev);
    });

    test("the ID has the project name, the path, the position and a hash", () => {
      const [ctor] = constructors(text);
      expect(ctor.workerId).toMatch(/^Basic\/App\.worker\.fs:\d+:\d+:[0-9a-f]{8}$/);
    });

    test("the worker name is the ID with every colon replaced by an underscore", () => {
      const [ctor] = constructors(text);
      expect(ctor.name).toMatch(/^Basic\/App\.worker\.fs_\d+_\d+_[0-9a-f]{8}$/);
      expect(ctor.name).toBe(ctor.workerId.replaceAll(":", "_"));
      expect(ctor.name).not.toContain(":");
    });
  });
});

describe("strict TypeScript", () => {
  test.each([
    ["basic", ["App.worker.ts", "Main.ts"]],
    ["shapes", ["Shapes.ts"]],
    ["twodefs", ["Pair.worker.ts"]],
  ])("the %s output and the runtime pass tsc --strict with no diagnostic outside fable-library", async (fixture, entries) => {
    const fable = await compiled(fixture, targets[0]);
    expect(fable.exitCode, fable.log).toBe(0);
    const tsc = await typecheck(fable.outDir, entries);
    // The check has to reach the library modules, or it would pass on an empty program.
    expect(tsc.files).toContain(entries[0]);
    expect(tsc.files.some((f) => f.startsWith("fable_modules/fable-library-ts."))).toBe(true);
    expect(tsc.files.some((f) => f.startsWith("fable_modules/Fable.WebWorker."))).toBe(true);
    // fable-library-ts has known errors of its own (for example in Date.ts), so only its files are skipped.
    const outside = tsc.errors.filter((e) => !e.file.startsWith("fable_modules/fable-library-ts."));
    expect(outside, tsc.log).toEqual([]);
  });
});

describe("twofiles", () => {
  test("each worker file gets its own URL and its own ID", async () => {
    const fable = await compiled("twofiles", javascript);
    expect(fable.exitCode, fable.log).toBe(0);
    const found = ["One", "Two"].map((stem) => {
      const own = `${stem}.worker${javascript.ext}`;
      const text = fable.read(own);
      expect(countNewWorker(text)).toBe(1);
      const [ctor] = constructors(text);
      expect(ctor.url).toBe(own);
      expect(ctor.file).toBe(own);
      expect(parseId(ctor.workerId).path).toBe(`Twofiles/${stem}.worker.fs`);
      return ctor.workerId;
    });
    expect(new Set(found).size).toBe(2);
  });
});

describe("explicitctor", () => {
  test("a call with a constructor is left alone", async () => {
    const fable = await compiled("explicitctor", javascript);
    expect(fable.exitCode, fable.log).toBe(0);
    const file = `Explicit.worker${javascript.ext}`;
    expect(fable.files()).toContain(file);
    expect(fable.read(file)).not.toContain("new Worker");
  });
});

describe("rename", () => {
  test("renaming the worker file changes the URL and the ID path and nothing else", async () => {
    const first = await compileFixture("basic", javascript.opts);
    expect(first.exitCode, first.log).toBe(0);
    const before = constructors(first.read(`App.worker${javascript.ext}`))[0];
    expect(before.url).toBe(`App.worker${javascript.ext}`);

    fs.renameSync(path.join(first.dir, "App.worker.fs"), path.join(first.dir, "Renamed.worker.fs"));
    const project = path.join(first.dir, "Basic.fsproj");
    fs.writeFileSync(project, fs.readFileSync(project, "utf8").replace("App.worker.fs", "Renamed.worker.fs"));

    const second = await recompile(first);
    expect(second.exitCode, second.log).toBe(0);
    const renamed = `Renamed.worker${javascript.ext}`;
    const text = second.read(renamed);
    expect(countNewWorker(text)).toBe(1);
    const after = constructors(text)[0];
    expect(after.url).toBe(renamed);
    expect(after.file).toBe(renamed);
    expect(parseId(after.workerId).path).toBe("Basic/Renamed.worker.fs");
    expect(parseId(before.workerId).path).toBe("Basic/App.worker.fs");
  });
});

describe("output folder", () => {
  // Without -o Fable writes App.worker.fs.js next to the source. With a nested -o it writes App.worker.js
  // into that folder. In both cases the URL is the bare file name.
  test.each([
    [null, "App.worker.fs.js"],
    ["out/a/b", "App.worker.js"],
  ])("with outDir %s the URL is the file name %s", async (outDir, file) => {
    const fable = await compileFixture("basic", { lang: "javascript", outDir });
    expect(fable.exitCode, fable.log).toBe(0);
    expect(fable.files()).toContain(file);
    const [ctor] = constructors(fable.read(file));
    expect(ctor.url).toBe(file);
    expect(ctor.file).toBe(file);
    expect(fable.read(file)).toContain(viteForm(file, ctor.name));
  });
});

describe("twodefs", () => {
  describe.each(sharedTargets)("$name", (target) => {
    test("two define calls in one file get two IDs and the same URL", async () => {
      const fable = await compiled("twodefs", target);
      expect(fable.exitCode, fable.log).toBe(0);
      const own = `Pair.worker${target.ext}`;
      const text = fable.read(own);
      expect(countNewWorker(text)).toBe(2);
      const ctors = constructors(text);
      expect(ctors).toHaveLength(2);
      expect(ctors.map((c) => c.url)).toEqual([own, own]);
      expect(ctors[0].workerId).not.toBe(ctors[1].workerId);
      expect(parseId(ctors[0].workerId).line).not.toBe(parseId(ctors[1].workerId).line);
    });
  });
});

describe("web-basic defineTask", () => {
  test("defineTask gets the worker URL factory like define", async () => {
    const fable = await compiled("web-basic", javascript);
    expect(fable.exitCode, fable.log).toBe(0);
    const text = fable.read("App.worker.js");
    expect(text).toContain("defineTask");
    expect(countNewWorker(text)).toBe(2);
    const ctors = constructors(text);
    expect(ctors).toHaveLength(2);
    expect(ctors.map((c) => c.url)).toEqual(["App.worker.js", "App.worker.js"]);
    expect(ctors[0].workerId).not.toBe(ctors[1].workerId);
  });
});

describe("ownmember", () => {
  test("a call of the project's own attributed member gets the URL", async () => {
    const fable = await compiled("ownmember", javascript);
    expect(fable.exitCode, fable.log).toBe(0);
    const text = fable.read("OwnMember.js");
    expect(countNewWorker(text)).toBe(1);
    const [ctor] = constructors(text);
    expect(ctor.url).toBe("OwnMember.js");
    expect(ctor.workerId).toMatch(/^Ownmember\/OwnMember\.fs:\d+:\d+:[0-9a-f]{8}$/);
  });
});

describe("ownmember-bad", () => {
  test("a member with two optional parameters fails the build with the plugin's error", async () => {
    const fable = await compiled("ownmember-bad", javascript);
    expect(fable.exitCode).not.toBe(0);
    expect(fable.log).toContain("Fable.WebWorker:");
    expect(fable.log).toContain("the member 'define'");
    expect(fable.log).toContain("2 optional parameters");
  });
});

describe("ownmember-module", () => {
  test("the attribute on a module function fails the build with the plugin's error", async () => {
    const fable = await compiled("ownmember-module", javascript);
    expect(fable.exitCode).not.toBe(0);
    expect(fable.log).toContain("Fable.WebWorker:");
    expect(fable.log).toContain("the member 'define'");
    expect(fable.log).toContain("module function");
  });
});

describe("python", () => {
  test("Python output compiles with a warning and has no import.meta", async () => {
    const fable = await compiled("ownmember", python);
    expect(fable.exitCode, fable.log).toBe(0);
    expect(fable.log).toContain("Fable.WebWorker: the output language is Python");
    const emitted = fable.files().filter((f) => f.endsWith(".py"));
    expect(emitted.length).toBeGreaterThan(0);
    for (const file of emitted) expect(fable.read(file)).not.toContain("import.meta");
  });
});

describe("unsafe", () => {
  test("a worker file name with a space fails the build and the message lists the allowed characters", async () => {
    const fable = await compiled("unsafe", javascript);
    expect(fable.exitCode).not.toBe(0);
    expect(fable.log).toContain("Fable.WebWorker:");
    expect(fable.log).toContain("'Bad Name.js'");
    expect(fable.log).toContain("A-Z, a-z, 0-9, '.', '_' and '-'");
  });
});

describe("shapes", () => {
  describe.each(sharedTargets)("$name", (target) => {
    // Each shape marks its define call with a comment "shape:<name>" in Shapes.fs.
    const withWorker = ["direct", "samefile", "otherfile", "piped", "nonector", "fnvalue", "listmap", "loop", "wrapper"];

    /** @type {Awaited<ReturnType<typeof compileFixture>>} */
    let fable;
    /** @type {string} */
    let source;
    /** @param {string} shape */
    const lineOf = (shape) => {
      const lines = linesWith(source, `shape:${shape}`);
      expect(lines, shape).toHaveLength(1);
      return lines[0];
    };

    beforeAll(async () => {
      fable = await compiled("shapes", target);
      source = path.join(fable.dir, "Shapes.fs");
    });

    test("every shape except the explicit constructor gets one constructor with the URL", () => {
      expect(fable.exitCode, fable.log).toBe(0);
      const own = `Shapes${target.ext}`;
      const text = fable.read(own);
      const ctors = constructors(text);
      expect(countNewWorker(text)).toBe(withWorker.length);
      expect(ctors).toHaveLength(withWorker.length);
      for (const ctor of ctors) {
        expect(ctor.url).toBe(own);
        expect(ctor.file).toBe(own);
        expect(ctor.name).toBe(safeName(ctor.workerId));
      }
      const lines = ctors.map((c) => parseId(c.workerId).line).sort((a, b) => a - b);
      expect(lines).toEqual(withWorker.map(lineOf).sort((a, b) => a - b));
      expect(lines).not.toContain(lineOf("explicit"));
      expect(countNewWorker(fable.read(`Handlers${target.ext}`))).toBe(0);
    });

    test("only the loop and the wrapper warn about the handler", () => {
      const warned = diagnostics(fable.log)
        .filter((d) => d.severity === "warning" && d.message.includes("is a parameter or a local value"))
        .map((d) => d.line)
        .sort((a, b) => a - b);
      expect(warned).toEqual([lineOf("loop"), lineOf("wrapper")].sort((a, b) => a - b));
      const errors = diagnostics(fable.log).filter((d) => d.severity === "error");
      expect(errors).toEqual([]);
    });
  });
});

describe("hash", () => {
  test("an edit of the file changes the hash and keeps the path, line and column", async () => {
    const first = await compileFixture("basic", javascript.opts);
    expect(first.exitCode, first.log).toBe(0);
    const before = parseId(constructors(first.read("App.worker.js"))[0].workerId);

    const worker = path.join(first.dir, "App.worker.fs");
    fs.appendFileSync(worker, "\n// edited after the first compile\n");

    const second = await recompile(first);
    expect(second.exitCode, second.log).toBe(0);
    const after = parseId(constructors(second.read("App.worker.js"))[0].workerId);
    expect(after.hash).not.toBe(before.hash);
    expect(after.path).toBe(before.path);
    expect(after.line).toBe(before.line);
    expect(after.column).toBe(before.column);
  });
});

describe("samepos", () => {
  test("two worker files with the define at the same position get different IDs and the same file name", async () => {
    const fable = await compiled("samepos", javascript);
    expect(fable.exitCode, fable.log).toBe(0);
    const [a, b] = ["a", "b"].map((folder) => {
      const text = fable.read(`${folder}/Worker.js`);
      expect(countNewWorker(text)).toBe(1);
      return constructors(text)[0];
    });
    expect(a.url).toBe("Worker.js");
    expect(b.url).toBe("Worker.js");
    const idA = parseId(a.workerId);
    const idB = parseId(b.workerId);
    expect(idA.path).toBe("Samepos/a/Worker.fs");
    expect(idB.path).toBe("Samepos/b/Worker.fs");
    expect(idA.line).toBe(idB.line);
    expect(idA.column).toBe(idB.column);
    expect(a.workerId).not.toBe(b.workerId);
  });
});
