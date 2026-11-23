---
title: Troubleshooting
sidebar_position: 5
slug: troubleshooting
description: The messages of the runtime and the plugin, with their causes.
---

Runtime and build messages start with `Fable.WebWorker:`.

| Message | Cause |
|---|---|
| the compiler plugin did not run | Fable skipped the plugin (it prints "Skipping Fable plugins"). |
| ... has no handler registered for this definition | `define` or `defineTask` breaks a [rule](/guides/rules), or the worker file changed after the page loaded. |
| ... ran WebWorker.define or WebWorker.defineTask more than once | Duplicate IDs, see [rules](/guides/rules). |
| ... was inlined into another module by an inline helper | An `inline` helper around `define`, or a [development build](/guides/bundler-setup#vite). |
| worker script error | The worker file failed to load. The text after it names the reason (`window is not defined`: [Fast Refresh](/guides/bundler-setup#fast-refresh)). |
| the worker constructor threw | `new Worker` failed, for example under a content security policy. |
| the worker was terminated | A request was pending when `Terminate` ran, or `Dispatch` ran after it. The rejection is an `AbortError`, and `WebWorker.isTerminated` recognizes it. |
| protocol version mismatch | Page and worker run different runtime copies. |
| a request with protocol version ... reached a worker that speaks version ... | The worker got a request from a different runtime copy than its own. It answers "noHandler" and the client falls back. Build the page and the worker against one version of the package. |
| another copy of the runtime with protocol version | A second runtime copy is loaded in the realm. It keeps its own state and installs no worker listener, so its definitions run on the main thread. Dedupe the package so the bundler emits one copy. |
| a worker reply could not be deserialized | The reply failed to decode on the page. |
| a request without an id was ignored | Another script posted a message with the `fableWebWorker` key. |
| warm-up of the worker ... got the reply | `warmUp` got "noHandler" or "ambiguous": same causes as the "no handler" and "more than once" rows. |

Fable's cache does not report a plugin error for an unchanged file again: use `--noCache` in CI or `dotnet fable clean` after a failed build. A Fable run that rewrites `fable_modules` under a running Vite dev server can end in `Failed to resolve import "./fable_modules/Fable.WebWorker..."`: restart Vite. A renamed worker file leaves its old output file behind. Under webpack, a worker that depends on a shared chunk never reports a script error ([webpack](/guides/bundler-setup#webpack)). If it fails before the runtime has loaded, its requests wait forever with no message.
