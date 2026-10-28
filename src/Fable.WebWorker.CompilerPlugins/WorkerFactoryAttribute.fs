namespace Fable.WebWorker.CompilerPlugins

open Fable
open Fable.AST
open Fable.AST.Fable

[<assembly: ScanForPlugins>]
do ()

/// Marks the static member that defines a web worker. A call that leaves out the
/// optional constructor argument receives one that starts the worker from the output
/// file of the calling module.
///
/// The constructor is an `Emit` with two arguments: the call-site ID (`$0`, the `workerId` that the
/// runtime routes requests by) and the worker `name` (`$1`, the ID with every `:` replaced by `_`).
/// A bundler such as webpack names the worker chunk after `name`, and `:` is not allowed in a Windows
/// file name. Fable writes each argument as an escaped string literal, so backslashes in an ID from a
/// Windows path are safe. Splicing either text into the macro would turn `\u` into a syntax error.
///
/// Only the file name of the output file goes into the worker URL. The URL is relative to
/// the emitted module, which sits next to the worker file, so a folder part is never needed.
type WorkerFactoryAttribute() =
    inherit MemberDeclarationPluginAttribute()

    static let constructorMacro (language: Language) (file: string) =
        let devFlag =
            match language with
            | TypeScript -> "(import.meta as any).env?.DEV"
            | _ -> "import.meta.env?.DEV"

        let assign =
            "Object.assign(() => new Worker(new URL(\"./"
            + file
            + "\", import.meta.url), { type: 'module', name: $1 }), "
            + "{ workerId: $0, file: \""
            + file
            + "\", moduleUrl: import.meta.url, dev: "
            + devFlag
            + " })"

        // Under strictNullChecks the intersection type of Object.assign does not fit a parameter
        // of type '(() => WorkerInstance) | undefined', so the TypeScript output casts the whole call.
        match language with
        | TypeScript -> "(" + assign + " as any)"
        | _ -> assign

    override _.FableMinimumVersion = "5.24"

    override _.Transform(helper, _file, decl) =
        match MemberShape.check helper decl.MemberRef with
        | None -> ()
        | Some reason ->
            let m = helper.GetMember decl.MemberRef

            helper.LogError(
                $"Fable.WebWorker: [<WorkerFactory>] is on the member '%s{m.DisplayName}' that does not fit: %s{reason}. The attribute needs a static member of a type whose only optional parameter is the last one and has the type 'unit -> 'T'.",
                ?range = decl.Body.Range
            )

        decl

    override _.TransformCall(helper, _member, expr) =
        match expr with
        | Call(callee, info, typ, range) ->
            match helper.Options.Language with
            | JavaScript
            | TypeScript ->
                let argCount = info.Args.Length
                let signatureCount = info.SignatureArgTypes.Length

                if argCount = signatureCount then
                    expr
                elif argCount = signatureCount - 1 then
                    let file =
                        WorkerId.outputFileName helper.Options.Language helper.Options.FileExtension helper.CurrentFile

                    if not (WorkerId.isSafeFileName file) then
                        helper.LogError(
                            $"Fable.WebWorker: the output file name '%s{file}' contains characters that are not allowed. The worker URL is built from this name, so it may only contain the characters A-Z, a-z, 0-9, '.', '_' and '-'. Rename the source file or change the output extension.",
                            ?range = range
                        )

                        expr
                    else
                        match range with
                        | None ->
                            helper.LogError(
                                "Fable.WebWorker: the call has no source range, so no worker ID can be built. The call must come from F# source code."
                            )

                            expr
                        | Some r ->
                            match WorkerId.create helper.CurrentFile r.start.line r.start.column with
                            | Error e ->
                                helper.LogError($"Fable.WebWorker: %s{e}.", r)
                                expr
                            | Ok id ->
                                match info.Args with
                                | Fable.IdentExpr ident :: _ when not ident.IsCompilerGenerated ->
                                    helper.LogWarning(
                                        $"Fable.WebWorker: the handler '%s{ident.Name}' is a parameter or a local value. A wrapper function, loop or inline helper around this member shares one call site between several workers, which is not supported. Call the attributed member directly at module level.",
                                        r
                                    )
                                | _ -> ()

                                let ctorType =
                                    match List.last info.SignatureArgTypes with
                                    | Type.Option(inner, _) -> inner
                                    | t -> t

                                let ctor =
                                    Emit(
                                        {
                                            Macro = constructorMacro helper.Options.Language file
                                            IsStatement = false
                                            CallInfo =
                                                CallInfo.Create(
                                                    args = [
                                                        Value(StringConstant id, None)
                                                        Value(StringConstant(WorkerId.safeName id), None)
                                                    ]
                                                )
                                        },
                                        ctorType,
                                        None
                                    )

                                Call(
                                    callee,
                                    {
                                        info with
                                            Args = info.Args @ [ ctor ]
                                    },
                                    typ,
                                    range
                                )
                else
                    helper.LogError(
                        $"Fable.WebWorker: the call has %d{argCount} arguments but the member has %d{signatureCount} parameters. A call must pass either all parameters or all but the optional constructor.",
                        ?range = range
                    )

                    expr
            | other ->
                helper.LogWarning(
                    $"Fable.WebWorker: the output language is %s{string other}, so the worker constructor is not filled in. Only JavaScript and TypeScript output is supported.",
                    ?range = range
                )

                expr
        | _ -> expr
