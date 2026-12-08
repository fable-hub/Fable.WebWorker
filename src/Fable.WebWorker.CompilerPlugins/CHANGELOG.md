## Unreleased

## 0.0.1 - 2026-12-08

* Add the `WorkerFactory` attribute. A call to the attributed member that leaves out the optional constructor argument receives a constructor that starts the worker from the output file of the calling module.
* The `WorkerFactory` attribute needs Fable 5.24 or newer.
* Give every call that receives a constructor an ID of the form `<project>/<path>:<line>:<column>:<hash>`. The hash changes with every edit of the file.
* Set the `name` option of the emitted `new Worker(...)` to the worker ID with every `:` replaced by `_` (for example `Basic/App.worker.fs_12_5_1a2b3c4d`), because webpack names worker chunks after `name` and `:` is not allowed in Windows file names. The `workerId` property keeps the original ID.
* Report an error for a member that is not a static member with exactly one optional last parameter of type `unit -> 'T`.
* Report an error for an output file name with characters outside `A-Z`, `a-z`, `0-9`, `.`, `_` and `-`, for a call without a source range, and for a source file with no `.fsproj` or `.fableproj` above it.
* Warn when the handler is a parameter or a local value (wrappers, loops and inline helpers), and when the output language is not JavaScript or TypeScript.
