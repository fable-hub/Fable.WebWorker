namespace Fable.WebWorker.CompilerPlugins

open Fable
open Fable.AST
open Fable.AST.Fable

/// Checks that a member marked with `WorkerFactory` is a static member of a type whose
/// last parameter is its only optional one and has the type `unit -> 'T`. A second optional
/// parameter would break the argument count that tells a call with the constructor from one
/// without it.
module MemberShape =

    let private numberName (kind: NumberKind) =
        match kind with
        | Int8 -> "sbyte"
        | UInt8 -> "byte"
        | Int16 -> "int16"
        | UInt16 -> "uint16"
        | Int32 -> "int"
        | UInt32 -> "uint32"
        | Int64 -> "int64"
        | UInt64 -> "uint64"
        | NativeInt -> "nativeint"
        | UNativeInt -> "unativeint"
        | Float32 -> "float32"
        | Float64 -> "float"
        | Decimal -> "decimal"
        | BigInt -> "bigint"
        | other -> (string other).ToLowerInvariant()

    /// Prints a type the way F# source writes it, for error messages. Types without a printer
    /// of their own fall back to the name of the union case.
    let rec describe (typ: Type) : string =
        // A function type inside a postfix type or a function argument needs parentheses.
        let atom t =
            match t with
            | LambdaType _
            | DelegateType _ -> $"(%s{describe t})"
            | _ -> describe t

        match typ with
        | Unit -> "unit"
        | Boolean -> "bool"
        | String -> "string"
        | Number(kind, _) -> numberName kind
        | Option(inner, _) -> $"%s{atom inner} option"
        | Array(inner, _) -> $"%s{atom inner} array"
        | List inner -> $"%s{atom inner} list"
        | LambdaType(arg, ret) -> $"%s{atom arg} -> %s{describe ret}"
        | DelegateType(args, ret) ->
            let parts = args @ [ ret ] |> List.map atom
            String.concat " -> " parts
        | GenericParam(name, _, _) -> "'" + name
        | DeclaredType(entRef, []) -> entRef.FullName
        | DeclaredType(entRef, args) ->
            let shown = args |> List.map describe |> String.concat ", "
            $"%s{entRef.FullName}<%s{shown}>"
        | other -> (sprintf "%A" other).Split('\n').[0].Trim()

    /// Returns None when the member has the required shape, or the reason it does not.
    let check (helper: PluginHelper) (memberRef: MemberRef) : string option =
        let m = helper.GetMember memberRef

        let declaredInModule =
            match m.DeclaringEntity with
            | Some entRef -> (helper.GetEntity entRef).IsFSharpModule
            | None -> false

        let parameters = m.CurriedParameterGroups |> List.concat
        let optionals = parameters |> List.filter (fun p -> p.IsOptional)

        if declaredInModule then
            Some "it is a module function"
        elif m.IsInstance then
            Some "it is an instance member"
        else
            match optionals with
            | [] -> Some "the member has no optional parameter"
            | _ :: _ :: _ -> Some $"the member has %d{optionals.Length} optional parameters"
            | [ ctor ] ->
                if not (obj.ReferenceEquals(ctor, List.last parameters)) then
                    Some "the optional parameter is not the last parameter"
                else
                    match ctor.Type with
                    | Option(LambdaType(Unit, _), _)
                    | LambdaType(Unit, _) -> None
                    | other -> Some $"the optional parameter has type %s{describe other}"
