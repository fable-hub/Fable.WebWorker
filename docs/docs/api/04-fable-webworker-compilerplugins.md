---
title: Fable.WebWorker.CompilerPlugins
sidebar_position: 4
slug: fable-webworker-compilerplugins
description: The WorkerFactory attribute of the Fable plugin.
---

Namespace `Fable.WebWorker.CompilerPlugins`. The package contains the plugin DLL and no `fable/` folder, so a consumer needs no `--exclude`. `Fable.WebWorker` brings it along; install it on its own only to put the attribute on your own runtime ([custom runtimes](/guides/how-it-works#custom-runtimes)). It needs Fable 5.24.0 or newer.

## WorkerFactoryAttribute

```fsharp
type WorkerFactoryAttribute() =
    inherit MemberDeclarationPluginAttribute()
```

Marks the static member that defines a web worker, written `[<WorkerFactory>]`. The member must be static, and its last parameter must be its only optional one, of type `unit -> 'T`. Each call that leaves out that argument gets a constructor that starts the worker from the output file of the calling module, with the ID of the call site ([what the plugin emits](/guides/how-it-works#what-the-plugin-emits)). A call that passes the argument is left alone. The errors and warnings the plugin reports are listed in the [rules](/guides/rules).

The assembly carries `ScanForPlugins`, so Fable finds the attribute without further setup. The modules `WorkerId` and `MemberShape` are public for the plugin's tests and are not part of the supported API.
