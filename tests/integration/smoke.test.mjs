import { afterAll, beforeAll, describe, expect, test } from "vitest";
import { compileFixture } from "./harness/fable.mjs";
import { electronSkipReason, withChromium, withElectron } from "./harness/browser.mjs";
import { build, preview } from "./harness/vite.mjs";

describe("smoke fixture", () => {
  /** @type {Awaited<ReturnType<typeof compileFixture>>} */
  let fable;
  /** @type {Awaited<ReturnType<typeof build>>} */
  let built;

  beforeAll(async () => {
    fable = await compileFixture("smoke");
    if (fable.exitCode === 0) built = await build(fable.dir);
  });

  test("Fable compiles the fixture against the packed packages", () => {
    expect(fable.exitCode, fable.log).toBe(0);
    expect(fable.files()).toContain("Smoke.js");
    expect(fable.read("Smoke.js")).toContain("fable-webworker-smoke");
  });

  test("vite build emits index.html", () => {
    expect(built?.exitCode, built?.log).toBe(0);
    expect(built.dist).toContain("index.html");
  });

  describe("built site", () => {
    /** @type {Awaited<ReturnType<typeof preview>>} */
    let server;

    beforeAll(async () => {
      server = await preview(fable.dir);
    });
    afterAll(async () => {
      await server?.close();
    });

    test("vite preview shows the title in Chromium", async () => {
      await withChromium(async ({ page, waitForTitle, pageErrors }) => {
        await page.goto(server.url);
        await waitForTitle("fable-webworker-smoke");
        expect(pageErrors).toEqual([]);
      });
    });
  });

  test("the same build from file:// shows the title in Electron", async (ctx) => {
    const reason = electronSkipReason();
    if (reason) ctx.skip(reason);
    await withElectron(fable.dir, async ({ waitForTitle, pageErrors }) => {
      await waitForTitle("fable-webworker-smoke");
      expect(pageErrors).toEqual([]);
    });
  });
});
