namespace Fable.WebWorker.CompilerPlugins

open System
open System.IO
open System.Security.Cryptography
open System.Text
open System.Text.RegularExpressions
open Fable

/// Builds the ID that ties a worker definition on the page to the same definition inside the
/// worker, and the worker's output file name.
///
/// An ID has the form `<idPath>:<line>:<column>:<hash>`. The hash covers the whole source
/// file, so every edit of the file changes all of its IDs. A page that still holds a
/// constructor from before an edit (a hot-reload server keeps old references) cannot reach a
/// different definition that moved to the old line and column.
module WorkerId =

    let private normalizeSeparators (path: string) = path.Replace('\\', '/')

    let private allowedFileName = Regex(@"^[A-Za-z0-9._-]+\z", RegexOptions.Compiled)

    let private projectFilesIn (dir: string) =
        Array.append (Directory.GetFiles(dir, "*.fsproj")) (Directory.GetFiles(dir, "*.fableproj"))
        |> Array.sortWith (fun a b -> String.CompareOrdinal(Path.GetFileName a, Path.GetFileName b))

    /// The plugin adds the final period to the error texts it logs, so the exception text loses its own.
    let private messageOf (e: exn) = e.Message.TrimEnd '.'

    /// The walk behind `idPath`, with the function that lists the project files of a folder passed in.
    /// A folder that cannot be listed ends the walk with an error that names the folder.
    let idPathWith (listProjects: string -> string[]) (sourceFile: string) : Result<string, string> =
        let rec findProjectDir (dir: string) =
            if isNull dir then
                Ok None
            else
                let found =
                    try
                        Ok(if Directory.Exists dir then listProjects dir else [||])
                    with
                    | :? UnauthorizedAccessException as e -> Error(messageOf e)
                    | :? IOException as e -> Error(messageOf e)

                match found with
                | Ok files when files.Length > 0 -> Ok(Some(dir, files))
                | Ok _ -> findProjectDir (Path.GetDirectoryName dir)
                | Error message ->
                    Error $"cannot list the folder '%s{dir}' while looking for the project file: %s{message}"

        if not (Path.IsPathRooted sourceFile) then
            Error $"cannot build a worker ID because the source path '%s{sourceFile}' is not absolute"
        else
            let fullPath = Path.GetFullPath sourceFile

            match findProjectDir (Path.GetDirectoryName fullPath) with
            | Error message -> Error message
            | Ok None -> Error $"no .fsproj or .fableproj file found in any folder above '%s{sourceFile}'"
            | Ok(Some(projectDir, projectFiles)) ->
                let projectName = projectFiles |> Array.head |> Path.GetFileNameWithoutExtension

                let prefix = (normalizeSeparators projectDir).TrimEnd('/') + "/"
                let file = normalizeSeparators fullPath

                if file.StartsWith(prefix, StringComparison.Ordinal) then
                    Ok(projectName + "/" + file.Substring prefix.Length)
                else
                    Error $"'%s{sourceFile}' is not below its project folder '%s{projectDir}'"

    /// The part of an ID before the line number: the name of the nearest project file above
    /// the source file (without extension), a slash, and the source path relative to the
    /// project folder with `/` separators. The project file can be an `.fsproj` or a
    /// `.fableproj`, because Fable renames the project file of a NuGet package to
    /// `.fableproj` when it copies the package's `fable/` folder to `fable_modules`. If the
    /// folder holds several project files, the one with the smallest name (ordinal order) wins.
    let idPath (sourceFile: string) : Result<string, string> = idPathWith projectFilesIn sourceFile

    /// First 8 lowercase hex characters of the SHA-256 of the file's text as UTF-8,
    /// with CRLF and CR turned into LF so Windows and Unix checkouts agree.
    let contentHash (sourceFile: string) : Result<string, string> =
        try
            let text = File.ReadAllText(sourceFile).Replace("\r\n", "\n").Replace('\r', '\n')

            use sha = SHA256.Create()
            let bytes = sha.ComputeHash(Encoding.UTF8.GetBytes text)
            let hex = StringBuilder()

            for b in bytes |> Array.take 4 do
                hex.Append(b.ToString "x2") |> ignore

            Ok(hex.ToString())
        with ex ->
            Error $"cannot read '%s{sourceFile}': %s{messageOf ex}"

    /// The complete ID `<idPath>:<line>:<column>:<hash>` for a call at the given position.
    let create (sourceFile: string) (line: int) (column: int) : Result<string, string> =
        match idPath sourceFile, contentHash sourceFile with
        | Ok path, Ok hash -> Ok $"%s{path}:%d{line}:%d{column}:%s{hash}"
        | Error e, _
        | _, Error e -> Error e

    /// The `name` option of the worker: the ID with every `:` replaced by `_`. Webpack names the
    /// worker chunk after this option, and `:` is not allowed in a Windows file name. The ID itself
    /// is not changed, because the runtime routes requests by it.
    let safeName (id: string) : string = id.Replace(':', '_')

    /// The name of the file Fable writes for a source file, which is the last segment of the
    /// URL the worker is started from. This mirrors the output path logic of Fable.Cli (Fable 5.26).
    /// A source file inside a `fable_modules` folder is a NuGet package source, and Fable gives it
    /// the default extension (`.fs.js`, or `.fs.ts` for TypeScript) whatever `-e` and `-o` say.
    /// Every other file takes `fileExtension`, the `FileExtension` option that Fable passes to
    /// plugins. The plugin does not compile precompiled packages, so only package sources matter here.
    /// `GetOutputPath` is not used because it reports the extension of a project file for package
    /// sources too.
    let outputFileName (language: Language) (fileExtension: string) (sourceFile: string) : string =
        let segments = (normalizeSeparators sourceFile).Split '/'
        let fileName = segments[segments.Length - 1]
        let dot = fileName.LastIndexOf '.'
        let stem = if dot < 0 then fileName else fileName.Substring(0, dot)

        let ext =
            if segments |> Array.contains "fable_modules" then
                match language with
                | TypeScript -> ".fs.ts"
                | _ -> ".fs.js"
            else
                fileExtension

        stem + ext

    /// True when the name is safe inside a URL and a JavaScript string literal: ASCII letters,
    /// digits, `.`, `_` and `-`. A `#` would start a URL fragment, a quote would end the string,
    /// and spaces and `%` would need escaping.
    let isSafeFileName (name: string) : bool = allowedFileName.IsMatch name
