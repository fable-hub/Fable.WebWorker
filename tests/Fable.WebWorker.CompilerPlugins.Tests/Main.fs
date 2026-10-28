module Main

open System
open System.IO
open Expecto
open Fable
open Fable.AST
open Fable.AST.Fable
open Fable.WebWorker.CompilerPlugins

/// Creates a temp folder, runs the test body with it and deletes the folder afterwards.
let private withTempDir (body: string -> unit) =
    let dir = Path.Combine(Path.GetTempPath(), "ww-" + Guid.NewGuid().ToString "N")
    Directory.CreateDirectory dir |> ignore

    try
        body dir
    finally
        Directory.Delete(dir, true)

let private touch (path: string) (content: string) =
    Directory.CreateDirectory(Path.GetDirectoryName path) |> ignore
    File.WriteAllText(path, content)

let private expectOk (result: Result<string, string>) =
    match result with
    | Ok value -> value
    | Error e -> failtestf "expected Ok but got Error: %s" e

let private expectError (result: Result<string, string>) =
    match result with
    | Ok value -> failtestf "expected Error but got Ok: %s" value
    | Error e -> e

[<Tests>]
let idPathTests =
    testList "WorkerId.idPath" [
        testCase "uses an .fsproj in the same folder"
        <| fun () ->
            withTempDir (fun dir ->
                touch (Path.Combine(dir, "App.fsproj")) ""
                let source = Path.Combine(dir, "Worker.fs")
                touch source ""
                Expect.equal (expectOk (WorkerId.idPath source)) "App/Worker.fs" "project name and file"
            )

        testCase "walks up to an .fsproj in a parent folder"
        <| fun () ->
            withTempDir (fun dir ->
                touch (Path.Combine(dir, "App.fsproj")) ""
                let source = Path.Combine(dir, "src", "workers", "Worker.fs")
                touch source ""

                Expect.equal
                    (expectOk (WorkerId.idPath source))
                    "App/src/workers/Worker.fs"
                    "relative path with slashes"
            )

        testCase "accepts a .fableproj"
        <| fun () ->
            withTempDir (fun dir ->
                touch (Path.Combine(dir, "Package.fableproj")) ""
                let source = Path.Combine(dir, "Worker.fs")
                touch source ""
                Expect.equal (expectOk (WorkerId.idPath source)) "Package/Worker.fs" "fableproj name"
            )

        testCase "takes the ordinally smallest project file when there are several"
        <| fun () ->
            withTempDir (fun dir ->
                touch (Path.Combine(dir, "b.fsproj")) ""
                touch (Path.Combine(dir, "B.fableproj")) ""
                touch (Path.Combine(dir, "C.fsproj")) ""
                let source = Path.Combine(dir, "Worker.fs")
                touch source ""

                Expect.equal
                    (expectOk (WorkerId.idPath source))
                    "B/Worker.fs"
                    "'B.fableproj' sorts before 'C.fsproj' and 'b.fsproj'"
            )

        testCase "fails when no project file exists above the source"
        <| fun () ->
            withTempDir (fun dir ->
                let source = Path.Combine(dir, "Worker.fs")
                touch source ""
                let message = expectError (WorkerId.idPath source)
                Expect.stringContains message "no .fsproj or .fableproj file found" "message"
            )

        testCase "names the folder when listing it is denied"
        <| fun () ->
            withTempDir (fun dir ->
                let source = Path.Combine(dir, "Worker.fs")
                touch source ""

                let denied (folder: string) : string[] =
                    if folder = dir then
                        raise (UnauthorizedAccessException "Access to the path is denied.")
                    else
                        [||]

                let message = expectError (WorkerId.idPathWith denied source)
                Expect.stringContains message $"'{dir}'" "folder name"
                Expect.isFalse (message.EndsWith ".") "the plugin adds the final period"
            )

        testCase "fails for a relative source path"
        <| fun () ->
            let message = expectError (WorkerId.idPath "src/Worker.fs")
            Expect.stringContains message "is not absolute" "message"
    ]

[<Tests>]
let contentHashTests =
    testList "WorkerId.contentHash" [
        testCase "is the same for LF and CRLF content"
        <| fun () ->
            withTempDir (fun dir ->
                let lf = Path.Combine(dir, "lf.fs")
                let crlf = Path.Combine(dir, "crlf.fs")
                touch lf "let a = 1\nlet b = 2\n"
                touch crlf "let a = 1\r\nlet b = 2\r\n"
                Expect.equal (expectOk (WorkerId.contentHash crlf)) (expectOk (WorkerId.contentHash lf)) "same hash"
            )

        testCase "changes after a one-character edit"
        <| fun () ->
            withTempDir (fun dir ->
                let file = Path.Combine(dir, "a.fs")
                touch file "let a = 1\n"
                let before = expectOk (WorkerId.contentHash file)
                touch file "let a = 2\n"
                Expect.notEqual (expectOk (WorkerId.contentHash file)) before "different hash"
            )

        testCase "is 8 lowercase hex characters"
        <| fun () ->
            withTempDir (fun dir ->
                let file = Path.Combine(dir, "a.fs")
                touch file "let a = 1\n"
                let hash = expectOk (WorkerId.contentHash file)

                Expect.isTrue
                    (Text.RegularExpressions.Regex.IsMatch(hash, "^[0-9a-f]{8}$"))
                    $"'{hash}' has the wrong format"
            )
    ]

[<Tests>]
let createTests =
    testList "WorkerId.create" [
        testCase "joins idPath, line, column and hash with colons"
        <| fun () ->
            withTempDir (fun dir ->
                touch (Path.Combine(dir, "App.fsproj")) ""
                let source = Path.Combine(dir, "src", "Worker.fs")
                touch source "let a = 1\n"
                let id = expectOk (WorkerId.create source 12 7)
                let hash = expectOk (WorkerId.contentHash source)
                Expect.equal id $"App/src/Worker.fs:12:7:{hash}" "ID format"
            )
    ]

[<Tests>]
let outputFileNameTests =
    testList "WorkerId.outputFileName" [
        for (label, language, ext, source, expected) in
            [
                "project file, no -o, JavaScript", JavaScript, ".fs.js", "/p/App/Lib.worker.fs", "Lib.worker.fs.js"
                "project file, no -o, TypeScript", TypeScript, ".fs.ts", "/p/App/Lib.worker.fs", "Lib.worker.fs.ts"
                "project file, -o, JavaScript", JavaScript, ".js", "/p/App/Lib.worker.fs", "Lib.worker.js"
                "project file, -o, TypeScript", TypeScript, ".ts", "/p/App/Lib.worker.fs", "Lib.worker.ts"
                "project file, -e .fs.jsx", JavaScript, ".fs.jsx", "/p/App/Lib.worker.fs", "Lib.worker.fs.jsx"
                "project file, -e .jsx", JavaScript, ".jsx", "/p/App/Lib.worker.fs", "Lib.worker.jsx"
                "project file, -e .fs.tsx", TypeScript, ".fs.tsx", "/p/App/Lib.worker.fs", "Lib.worker.fs.tsx"
                "package file, no -o, JavaScript",
                JavaScript,
                ".fs.js",
                "/p/out/fable_modules/WLib.1.0.0/Lib.worker.fs",
                "Lib.worker.fs.js"
                "package file, -o, JavaScript",
                JavaScript,
                ".js",
                "/p/out/fable_modules/WLib.1.0.0/Lib.worker.fs",
                "Lib.worker.fs.js"
                "package file, -e .fs.jsx",
                JavaScript,
                ".fs.jsx",
                "/p/out/fable_modules/WLib.1.0.0/Lib.worker.fs",
                "Lib.worker.fs.js"
                "package file, no -o, TypeScript",
                TypeScript,
                ".fs.ts",
                "/p/out/fable_modules/WLib.1.0.0/Lib.worker.fs",
                "Lib.worker.fs.ts"
                "package file, -o, TypeScript",
                TypeScript,
                ".ts",
                "/p/out/fable_modules/WLib.1.0.0/Lib.worker.fs",
                "Lib.worker.fs.ts"
                "package file, -e .fs.tsx",
                TypeScript,
                ".fs.tsx",
                "/p/out/fable_modules/WLib.1.0.0/Lib.worker.fs",
                "Lib.worker.fs.ts"
            ] do
            testCase $"gives {expected} for a {label}"
            <| fun () -> Expect.equal (WorkerId.outputFileName language ext source) expected "file name"

        testCase "reads backslashes as separators"
        <| fun () ->
            Expect.equal
                (WorkerId.outputFileName TypeScript ".ts" "C:\\x\\fable_modules\\WLib.1.0.0\\Worker.fs")
                "Worker.fs.ts"
                "file name"

        testCase "does not treat a folder that only contains the word as a package folder"
        <| fun () ->
            Expect.equal
                (WorkerId.outputFileName JavaScript ".js" "/p/my_fable_modules/Worker.fs")
                "Worker.js"
                "file name"
    ]

[<Tests>]
let safeNameTests =
    testList "WorkerId.safeName" [
        testCase "replaces every colon with an underscore and keeps the rest"
        <| fun () ->
            let name = WorkerId.safeName "Basic/App.worker.fs:12:5:1a2b3c4d"
            Expect.equal name "Basic/App.worker.fs_12_5_1a2b3c4d" "name"
            Expect.isFalse (name.Contains ':') "no colon"
    ]

[<Tests>]
let isSafeFileNameTests =
    testList "WorkerId.isSafeFileName" [
        testCase "accepts letters, digits, dots, underscores and hyphens"
        <| fun () -> Expect.isTrue (WorkerId.isSafeFileName "App.worker.fs.jsx") "allowed name"

        testCase "rejects names with characters outside the allowed set"
        <| fun () ->
            for name in
                [
                    "My Worker.js"
                    "Bad#Name.js"
                    "a%20b.js"
                    "q'uote.js"
                    "a.js\n"
                ] do
                Expect.isFalse (WorkerId.isSafeFileName name) $"'{name}' must be rejected"
    ]

[<Tests>]
let describeTypeTests =
    let int32 = Type.Number(Int32, NumberInfo.Empty)

    testList "MemberShape.describe" [
        for (label, typ, expected) in
            [
                "an option", Type.Option(Type.String, false), "string option"
                "a function", Type.LambdaType(int32, Type.String), "int -> string"
                "a function in an option",
                Type.Option(Type.LambdaType(int32, Type.String), false),
                "(int -> string) option"
                "a function argument",
                Type.LambdaType(Type.LambdaType(Type.Unit, Type.Boolean), int32),
                "(unit -> bool) -> int"
                "an array of lists", Type.Array(Type.List Type.String, ArrayKind.ResizeArray), "string list array"
                "a generic parameter", Type.GenericParam("T", false, []), "'T"
            ] do
            testCase $"prints {label}"
            <| fun () -> Expect.equal (MemberShape.describe typ) expected "text"
    ]
