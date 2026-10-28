---
title: Migration from a string path
sidebar_position: 6
slug: migration
description: Replace a worker started from a string path with a definition.
---

To replace `makeWorker ("./PrimesWorker" + extension) handler`:

1. Use `WebWorker.define handler` instead.
2. Rename the file to `*.worker.fs`, and its `Compile Include` with it.
3. Make the handler return `JS.Promise`.
4. Start it with `WebWorker.start`.
5. Update the [Fast Refresh exclude](/guides/bundler-setup#fast-refresh).
6. Delete the old output file.
