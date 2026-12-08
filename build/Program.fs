module Build

open System
open System.Diagnostics
open System.Globalization
open System.IO
open System.Text.Json
open System.Text.RegularExpressions

[<Literal>]
let TestRoot = "tests"

[<Literal>]
let PackSlnFile = "Fable.WebWorker.Pack.slnx"

[<Literal>]
let DefaultFeedDir = "artifacts/feed"

[<Literal>]
let Usage =
    """Usage: ./build.sh <command> [options]

Commands:
  test                          Run dotnet test and npm test for every test project under tests/
  pack [options]                Pack all packages into a local feed
  format                        Format src, tests, build, the docs examples and the playground apps with fantomas
  format-check                  Check formatting with fantomas without changing files

Options for pack:
  --timestamp yyyyMMddTHHmmss   Use this UTC time in the version instead of the current time
  --version <version>           Use this exact version (overrides --timestamp)
  --output <dir>                Feed folder (default: artifacts/feed)"""

exception BuildError of string

let printColored (color: ConsoleColor) (text: string) =
    let old = Console.ForegroundColor
    Console.ForegroundColor <- color
    Console.WriteLine text
    Console.ForegroundColor <- old

let info text = printColored ConsoleColor.Green text
let error text = printColored ConsoleColor.Red text

/// Runs a process with inherited console streams and fails on a non-zero exit code.
let run (workingDir: string) (fileName: string) (args: string list) =
    // npm is a .cmd shim on Windows, which Process cannot start without a shell.
    let fileName, args =
        if fileName = "npm" && OperatingSystem.IsWindows() then
            "cmd", "/c" :: "npm" :: args
        else
            fileName, args

    let psi = ProcessStartInfo(fileName, args)
    psi.WorkingDirectory <- workingDir
    psi.UseShellExecute <- false
    info $"> {fileName} {String.Join(' ', args)}"
    use proc = Process.Start psi
    proc.WaitForExit()

    if proc.ExitCode <> 0 then
        raise (BuildError $"{fileName} {String.Join(' ', args)} exited with code {proc.ExitCode}")

module Tests =

    let private skippedFolders = set [ "node_modules"; "fixtures"; "bin"; "obj" ]

    /// Walks tests/ without entering node_modules, fixtures, bin or obj.
    let rec private folders (root: string) : string list = [
        yield root
        for dir in Directory.GetDirectories root do
            if not (skippedFolders.Contains(Path.GetFileName dir)) then
                yield! folders dir
    ]

    let private hasTestScript (dir: string) =
        let packageJson = Path.Combine(dir, "package.json")

        File.Exists packageJson
        && (use doc = JsonDocument.Parse(File.ReadAllText packageJson)

            match doc.RootElement.TryGetProperty "scripts" with
            | true, scripts -> fst (scripts.TryGetProperty "test")
            | _ -> false)

    let runAll () =
        let all = folders TestRoot

        let testProjects =
            all
            |> List.collect (fun dir -> Directory.GetFiles(dir, "*.Tests.fsproj") |> List.ofArray)

        let npmFolders = all |> List.filter hasTestScript

        if testProjects.IsEmpty && npmFolders.IsEmpty then
            raise (BuildError "No test projects found.")

        for project in testProjects do
            info $"Running dotnet test for {project}"
            run "." "dotnet" [ "test"; project ]

        for dir in npmFolders do
            info $"Running npm test in {dir}"
            // ci needs the lock file, install creates it.
            let install =
                if File.Exists(Path.Combine(dir, "package-lock.json")) then
                    "ci"
                else
                    "install"

            run dir "npm" [ install ]
            run dir "npm" [ "test" ]

module Pack =

    type Options = {
        Timestamp: string option
        Version: string option
        Output: string
    }

    let rec private parse (opts: Options) (args: string list) =
        match args with
        | [] -> opts
        | "--timestamp" :: value :: rest -> parse { opts with Timestamp = Some value } rest
        | "--version" :: value :: rest -> parse { opts with Version = Some value } rest
        | "--output" :: value :: rest -> parse { opts with Output = value } rest
        | other :: _ -> raise (BuildError $"Unknown or incomplete pack option: {other}")

    let private versionFor (opts: Options) =
        match opts.Version, opts.Timestamp with
        | Some version, _ -> version
        | None, Some stamp ->
            match
                DateTime.TryParseExact(stamp, "yyyyMMdd'T'HHmmss", CultureInfo.InvariantCulture, DateTimeStyles.None)
            with
            | true, time -> $"0.1.0-local.{time:yyyyMMdd}.t{time:HHmmss}"
            | _ ->
                raise (
                    BuildError $"Invalid --timestamp '{stamp}', expected yyyyMMddTHHmmss, for example 20261027T093012."
                )
        | None, None ->
            let now = DateTime.UtcNow
            $"0.1.0-local.{now:yyyyMMdd}.t{now:HHmmss}"

    let private versionPattern =
        Regex(@"^(0|[1-9]\d*)\.(0|[1-9]\d*)\.(0|[1-9]\d*)(-[0-9A-Za-z-]+(\.[0-9A-Za-z-]+)*)?$")

    /// SemVer 2 forbids leading zeros in numeric prerelease identifiers, which the regex alone does not catch.
    let private validateVersion (version: string) =
        let numericWithLeadingZero (identifier: string) =
            identifier.Length > 1
            && identifier[0] = '0'
            && identifier |> Seq.forall Char.IsAsciiDigit

        let prerelease =
            match version.IndexOf '-' with
            | -1 -> []
            | index -> version.Substring(index + 1).Split('.') |> List.ofArray

        if
            not (versionPattern.IsMatch version)
            || List.exists numericWithLeadingZero prerelease
        then
            raise (
                BuildError
                    $"Version '{version}' is not a normalized SemVer version such as 1.2.3 or 0.1.0-local.20261027.t093012."
            )

    let pack (args: string list) =
        let opts =
            parse
                {
                    Timestamp = None
                    Version = None
                    Output = DefaultFeedDir
                }
                args

        let version = versionFor opts
        validateVersion version
        let output = Path.GetFullPath opts.Output

        // NuGet caches packages by ID and version, so a reused version would serve stale content.
        if
            Directory.Exists output
            && Directory.GetFiles(output, $"*.{version}.nupkg").Length > 0
        then
            raise (
                BuildError $"{output} already contains packages with version {version}. Pack again with a new version."
            )

        run "." "dotnet" [
            "pack"
            PackSlnFile
            "-c"
            "Release"
            $"-p:Version={version}"
            // Without this switch every package takes the version of its CHANGELOG.md, as a release does.
            "-p:EasyBuildPackageReleaseNotes_DisableSetVersion=true"
            "-o"
            output
        ]

        info $"Packed version {version} to {output}"

module Format =

    // Fable writes package sources into src/fableoutput of each playground app, so only the top level of each src folder is listed.
    // The docs examples are listed recursively. A Fable run writes into docs/examples/fableoutput, and a dotnet build writes generated .fs files into bin and obj, so those folders are left out.
    let private docsExamples () =
        let root = Path.Combine("docs", "examples")

        let skipped (file: string) =
            let segments = Path.GetRelativePath(root, file).Split([| '/'; '\\' |])
            segments |> Array.exists (fun s -> s = "fableoutput" || s = "bin" || s = "obj")

        Directory.GetFiles(root, "*.fs", SearchOption.AllDirectories)
        |> Array.filter (skipped >> not)
        |> Array.map (fun file -> file.Replace('\\', '/'))
        |> Array.sort

    let private targets () = [
        "src"
        "tests"
        "build"
        yield! docsExamples ()
        yield! Directory.GetFiles("playground/feliz/src", "*.fs") |> Array.sort
        yield! Directory.GetFiles("playground/ripple/src", "*.fs") |> Array.sort
    ]

    let format () =
        run "." "dotnet" ("fantomas" :: targets ())

    let check () =
        run "." "dotnet" ("fantomas" :: "--check" :: targets ())

[<EntryPoint>]
let main argv =
    try
        match List.ofArray argv with
        | [ "test" ] ->
            Tests.runAll ()
            0
        | "pack" :: rest ->
            Pack.pack rest
            0
        | [ "format" ] ->
            Format.format ()
            0
        | [ "format-check" ] ->
            Format.check ()
            0
        | _ ->
            printfn "%s" Usage
            1
    with
    | BuildError message ->
        error message
        1
    | ex ->
        error ex.Message
        1
