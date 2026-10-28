---
title: Rules for worker definitions
sidebar_position: 1
slug: rules
description: Where WebWorker.define may be called, and what breaks when it is not.
---

`define` must run at module level of the worker file. Inside a function, `lazy`, a class, a component or after an `await` it registers its handler too late or not at all: the worker answers "noHandler" and the client falls back.

Name worker files `*.worker.fs`, the pattern the [Fast Refresh exclude](/guides/bundler-setup#fast-refresh) matches.

One call site is one worker:

* A wrapper called more than once or a loop (`List.map WebWorker.define` included) gives duplicate IDs. `start` logs an error and runs the definition on the main thread.
* An `inline` helper copies the call into each caller's module. The dev server detects this and falls back with an error. A production build cannot, so try inline helpers in the dev server.
* A wrapper used once gets the URL of the wrapper's file, which has no handler for the ID, so the client falls back on "noHandler".

The plugin warns when the handler is a parameter or a local value, the usual sign of a wrapper. A worker file that references another worker file pulls that file's code into its bundle, so put shared types into a module without a `define`.

The build fails on an output file name with characters outside `A-Z a-z 0-9 . _ -`, a call without a source range, an argument count that matches neither form of the member, a source file with no `.fsproj` or `.fableproj` above it, and a `[<WorkerFactory>]` member of the [wrong shape](/guides/how-it-works#custom-runtimes). Targets other than JavaScript and TypeScript get a warning and no constructor.
