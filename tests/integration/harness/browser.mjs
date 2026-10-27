import fs from "node:fs";
import { createRequire } from "node:module";
import path from "node:path";
import { pathToFileURL } from "node:url";
import { _electron, chromium } from "playwright";

/**
 * @typedef {object} PageTools
 * @property {import("playwright").Page} page
 * @property {string[]} consoleMessages Console output as "<type>: <text>", in arrival order.
 * @property {string[]} pageErrors Uncaught page errors, as their message text.
 * @property {(expected: string | RegExp, timeoutMs?: number) => Promise<string>} waitForTitle
 * @property {<R, A = undefined>(fn: (arg: A) => R | Promise<R>, arg?: A) => Promise<R>} evaluate
 */

/**
 * Starts collecting console messages and page errors and adds small helpers.
 * @param {import("playwright").Page} page
 * @returns {PageTools}
 */
function tools(page) {
  /** @type {string[]} */
  const consoleMessages = [];
  /** @type {string[]} */
  const pageErrors = [];
  page.on("console", (msg) => consoleMessages.push(`${msg.type()}: ${msg.text()}`));
  page.on("pageerror", (err) => pageErrors.push(err.message));

  return {
    page,
    consoleMessages,
    pageErrors,
    async waitForTitle(expected, timeoutMs = 30_000) {
      const deadline = Date.now() + timeoutMs;
      let title = "";
      while (Date.now() < deadline) {
        title = await page.title();
        if (typeof expected === "string" ? title === expected : expected.test(title)) return title;
        await new Promise((r) => setTimeout(r, 100));
      }
      throw new Error(
        `Title was "${title}" after ${timeoutMs} ms, expected ${expected}.\n` +
          `Console:\n${consoleMessages.join("\n")}\nPage errors:\n${pageErrors.join("\n")}`,
      );
    },
    evaluate: (fn, arg) => page.evaluate(fn, arg),
  };
}

/**
 * Runs fn with a headless Chromium page and closes the browser afterwards.
 * @template T
 * @param {(ctx: PageTools & { browser: import("playwright").Browser }) => Promise<T>} fn
 * @returns {Promise<T>}
 */
export async function withChromium(fn) {
  const browser = await chromium.launch();
  try {
    const page = await browser.newPage();
    return await fn({ browser, ...tools(page) });
  } finally {
    await browser.close();
  }
}

/**
 * Why Electron cannot start here, or undefined when it can. On Linux Electron
 * needs a display, which xvfb-run provides: "xvfb-run -a npm test".
 * @returns {string | undefined}
 */
export function electronSkipReason() {
  if (process.platform === "linux" && !process.env.DISPLAY && !process.env.WAYLAND_DISPLAY) {
    return "Electron needs a display and DISPLAY is unset. Run the tests with: xvfb-run -a npm test";
  }
  return undefined;
}

/**
 * Launches Electron through Playwright and loads <appDir>/<distDir>/index.html
 * from a file:// URL. Writes a small main.cjs into appDir for that.
 * @template T
 * @param {string} appDir Folder that holds the built site, normally the fixture copy.
 * @param {(ctx: PageTools & { app: import("playwright").ElectronApplication }) => Promise<T>} fn
 * @param {{ distDir?: string }} [opts]
 * @returns {Promise<T>}
 */
export async function withElectron(appDir, fn, opts = {}) {
  const reason = electronSkipReason();
  if (reason) throw new Error(reason);

  const index = pathToFileURL(path.resolve(appDir, opts.distDir ?? "dist", "index.html")).href;
  const main = path.join(appDir, "main.cjs");
  fs.writeFileSync(
    main,
    `const { app, BrowserWindow } = require("electron");
app.whenReady().then(() => {
  const win = new BrowserWindow({ show: false });
  win.loadURL(${JSON.stringify(index)});
});
app.on("window-all-closed", () => app.quit());
`,
  );

  const executablePath = createRequire(import.meta.url)("electron");
  const args = [main];
  if (process.platform === "linux") args.push("--no-sandbox");
  const app = await _electron.launch({ executablePath, args });
  try {
    const page = await app.firstWindow();
    return await fn({ app, ...tools(page) });
  } finally {
    await app.close();
  }
}
