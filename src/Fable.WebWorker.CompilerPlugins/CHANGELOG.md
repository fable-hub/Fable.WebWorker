## Unreleased

* Add the `WorkerFactory` attribute. A call to the attributed member that leaves out the optional constructor argument receives a constructor that starts the worker from the output file of the calling module.
* Give every call site an ID of the form `<project>/<path>:<line>:<column>:<hash>`. The hash changes with every edit of the file.
* Report an error for a member that is not a static member with exactly one optional last parameter of type `unit -> 'T`.
* Report an error for an output file name with characters outside `A-Z`, `a-z`, `0-9`, `.`, `_` and `-`, for a call without a source range, and for a source file with no `.fsproj` or `.fableproj` above it.
* Warn when the handler is a parameter or a local value (wrappers, loops and inline helpers), and when the output language is not JavaScript or TypeScript.
