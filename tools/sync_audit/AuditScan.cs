using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Mono.Cecil;
using Mono.Cecil.Cil;

internal static class AuditScan
{
    static readonly JsonSerializerOptions Json = new() { WriteIndented = false };
    static StreamWriter nodes = null!, edges = null!, issues = null!;
    static int failures;
    static object? Constant(object? value) => value switch {
        float f when !float.IsFinite(f) => new { nonfinite = f.ToString(System.Globalization.CultureInfo.InvariantCulture) },
        double d when !double.IsFinite(d) => new { nonfinite = d.ToString(System.Globalization.CultureInfo.InvariantCulture) },
        _ => value
    };
    static string Hash(string path) => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path)));
    static void Write(StreamWriter writer, object row) => writer.WriteLine(JsonSerializer.Serialize(row, Json));
    static IEnumerable<TypeDefinition> Types(IEnumerable<TypeDefinition> types)
    {
        foreach (var type in types)
        {
            yield return type;
            foreach (var nested in Types(type.NestedTypes)) yield return nested;
        }
    }
    static string Scope(TypeReference type)
    {
        while (type is TypeSpecification spec) type = spec.ElementType;
        return type.Scope?.Name?.Replace(".dll", "") ?? "?";
    }
    static string TypeKey(TypeReference type) => Scope(type) + "::" + type.FullName;
    static string MethodKey(MethodReference method) => Scope(method.DeclaringType) + "::" + method.FullName;
    static string SourceType(ITypeSymbol type)
    {
        if (type is IArrayTypeSymbol array) return SourceType(array.ElementType) + "[" + new string(',', array.Rank - 1) + "]";
        if (type is ITypeParameterSymbol parameter) return parameter.Name;
        if (type is IPointerTypeSymbol pointer) return SourceType(pointer.PointedAtType) + "*";
        if (type is not INamedTypeSymbol named) return type.ToDisplayString();
        var prefix = named.ContainingType != null ? SourceType(named.ContainingType) + "/" :
            named.ContainingNamespace.IsGlobalNamespace ? "" : named.ContainingNamespace.ToDisplayString() + ".";
        return prefix + named.MetadataName + (named.IsGenericType ?
            "<" + string.Join(",", named.TypeArguments.Select(SourceType)) + ">" : "");
    }
    static string CecilBridge(MethodReference method) => Scope(method.DeclaringType) + "::" +
        method.DeclaringType.FullName + "::" + method.Name + "(" +
        string.Join(",", method.Parameters.Select(x => x.ParameterType.FullName)) + ")";
    static string? SourceBridge(ISymbol symbol) => symbol switch {
        IMethodSymbol { MethodKind: MethodKind.AnonymousFunction } => null,
        IMethodSymbol method => SymbolAssembly(symbol) + "::" + SourceType(method.ContainingType) + "::" +
            method.MetadataName + "(" + string.Join(",", method.Parameters.Select(x =>
                SourceType(x.Type) + (x.RefKind == RefKind.None ? "" : "&"))) + ")",
        INamedTypeSymbol type => SymbolAssembly(type) + "::" + SourceType(type),
        IFieldSymbol field => SymbolAssembly(field) + "::" + SourceType(field.ContainingType) + "::field::" + field.MetadataName,
        IPropertySymbol property => property.GetMethod == null ? null : SourceBridge(property.GetMethod),
        _ => null
    };
    static void Edge(string from, string to, string kind, object evidence, string confidence = "resolved")
        => Write(edges, new { from, to, kind, evidence, confidence });
    static void Issue(string kind, string subject, object evidence, string impact)
        => Write(issues, new { kind, subject, evidence, impact });

    static void Assembly(string path, bool bodies)
    {
        string? hash = null;
        try
        {
            hash = Hash(path);
            using var asm = AssemblyDefinition.ReadAssembly(path);
            var prefix = "assembly:" + hash;
            Write(nodes, new { id = prefix, kind = "assembly", path, sha256 = hash,
                name = asm.Name.Name, version = asm.Name.Version.ToString(),
                mvid = asm.MainModule.Mvid, bodies });
            foreach (var reference in asm.MainModule.AssemblyReferences)
                Edge(prefix, "assembly-name:" + reference.FullName, "assembly_reference",
                    new { path, hash, reference = reference.FullName }, "symbolic");
            foreach (var exported in asm.MainModule.ExportedTypes)
                Write(nodes, new { id = prefix + ":exported:" + exported.FullName, kind = "type_forwarder",
                    name = exported.FullName, alias = asm.Name.Name + "::" + exported.FullName,
                    target = exported.Scope.Name.Replace(".dll", "") + "::" + exported.FullName,
                    isForwarder = exported.IsForwarder, evidence = new { path, hash, token = exported.MetadataToken.ToInt32() } });
            foreach (var type in Types(asm.MainModule.Types))
            {
                var tid = prefix + ":type:" + type.FullName;
                var ev = new { path, hash, token = type.MetadataToken.ToInt32() };
                Write(nodes, new { id = tid, kind = "type", name = type.FullName,
                    symbol = TypeKey(type), assembly = asm.Name.Name, version = hash,
                    baseType = type.BaseType == null ? null : TypeKey(type.BaseType),
                    interfaces = type.Interfaces.Select(x => TypeKey(x.InterfaceType)).ToArray(),
                    evidence = ev, processed = bodies ? "full_il" : "metadata_only" });
                if (type.BaseType != null) Edge(tid, "symbol:" + TypeKey(type.BaseType), "inherits", ev, "symbolic");
                foreach (var it in type.Interfaces)
                    Edge(tid, "symbol:" + TypeKey(it.InterfaceType), "implements", ev, "symbolic");
                foreach (var field in type.Fields)
                {
                    Write(nodes, new { id = prefix + ":field:" + field.FullName, kind = "field",
                        bridge = Scope(type) + "::" + type.FullName + "::field::" + field.Name,
                        name = field.FullName, owner = tid, valueType = TypeKey(field.FieldType),
                        constant = field.HasConstant ? Constant(field.Constant) : null,
                        evidence = new { path, hash, token = field.MetadataToken.ToInt32() } });
                }
                foreach (var method in type.Methods)
                {
                    var mid = prefix + ":method:" + method.FullName;
                    var mev = new { path, hash, token = method.MetadataToken.ToInt32() };
                    Write(nodes, new { id = mid, kind = "method", name = method.FullName, bridge = CecilBridge(method),
                        symbol = MethodKey(method), owner = tid, isVirtual = method.IsVirtual,
                        hasBody = method.HasBody, evidence = mev,
                        processed = bodies ? "full_il" : "metadata_only" });
                    if (!bodies || !method.HasBody) continue;
                    if (new[] { "Awake", "Start", "Update", "LateUpdate", "FixedUpdate", "OnDestroy", "OnEnable", "OnDisable", "MoveNext" }.Contains(method.Name))
                        Issue("implicit_dispatch", mid, mev, "Unity lifecycle/coroutine scheduling is not a direct-call edge; runtime reachability unproven.");
                    foreach (var ins in method.Body.Instructions)
                    {
                        var iev = new { path, hash, token = method.MetadataToken.ToInt32(), ilOffset = ins.Offset, opcode = ins.OpCode.Name };
                        if (ins.Operand is MethodReference target)
                        {
                            var kind = ins.OpCode.Code switch {
                                Code.Ldftn or Code.Ldvirtftn => "delegate_target",
                                Code.Newobj => "construct",
                                _ => target.Name.StartsWith("add_") ? "event_subscribe" :
                                    target.Name.StartsWith("remove_") ? "event_unsubscribe" :
                                    target.Name.StartsWith("set_") ? "property_write" : "call"
                            };
                            Edge(mid, "symbol:" + MethodKey(target), kind, iev, "symbolic");
                            if (ins.OpCode.Code == Code.Callvirt)
                                Issue("virtual_dispatch", mid, new { target = MethodKey(target), site = iev },
                                    "Declared target only; concrete runtime receiver and delegate/FSM dispatch require resolution.");
                            if (target.DeclaringType.FullName.StartsWith("System.Reflection.") ||
                                target.Name is "GetType" or "SendMessage" or "Load" or "LoadAsset" or "Instantiate" or "StartCoroutine")
                                Issue("dynamic_entry", mid, new { target = MethodKey(target), site = iev },
                                    "Reflection, dynamic resource/clone or coroutine target may extend static graph.");
                        }
                        else if (ins.Operand is FieldReference field)
                        {
                            var kind = ins.OpCode.Code is Code.Stfld or Code.Stsfld ? "state_write" : "state_read";
                            Edge(mid, "field-symbol:" + Scope(field.DeclaringType) + "::" + field.FullName, kind, iev, "symbolic");
                        }
                    }
                }
            }
        }
        catch (Exception error) { failures++; Issue("assembly_parse_failure", path, new { path, hash, error = error.ToString() }, "Assembly enumeration incomplete."); }
    }

    static object Location(SyntaxNode node, string hash)
    {
        var span = node.GetLocation().GetLineSpan();
        return new { path = span.Path, hash, line = span.StartLinePosition.Line + 1,
            endLine = span.EndLinePosition.Line + 1, start = node.SpanStart, length = node.Span.Length };
    }
    static string Symbol(ISymbol symbol) => symbol.ToDisplayString(SymbolDisplayFormat.CSharpErrorMessageFormat);
    static string SourceName(ISymbol symbol)
    {
        if (symbol is not IMethodSymbol { MethodKind: MethodKind.AnonymousFunction }) return Symbol(symbol);
        var declaration = symbol.DeclaringSyntaxReferences.Single();
        return Symbol(symbol) + "@" + declaration.SyntaxTree.FilePath + ":" + declaration.Span.Start + ":" + declaration.Span.Length;
    }
    static string SymbolAssembly(ISymbol symbol) => symbol.ContainingAssembly?.Name ?? "?";
    static void Source(string root, string[] references)
    {
        var paths = Directory.GetFiles(Path.Combine(root, "src"), "*.cs", SearchOption.AllDirectories)
            .Order(StringComparer.Ordinal).ToArray();
        var hashes = paths.ToDictionary(path => path, Hash, StringComparer.Ordinal);
        var trees = paths.Select(p => CSharpSyntaxTree.ParseText(File.ReadAllText(p),
            new CSharpParseOptions(LanguageVersion.CSharp5), p)).ToArray();
        var refs = new List<MetadataReference>();
        foreach (var path in references)
            try { refs.Add(MetadataReference.CreateFromFile(path)); }
            catch (Exception error) { Issue("reference_failure", path, new { path, error = error.Message }, "Source binding may be incomplete."); }
        var compilation = CSharpCompilation.Create("CurrentProductSource", trees, refs,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, allowUnsafe: true));
        var version = Convert.ToHexString(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(
            string.Join("\n", paths.Select(p => Path.GetFileName(p) + ":" + hashes[p])))));
        foreach (var diagnostic in compilation.GetDiagnostics().Where(x => x.Severity == DiagnosticSeverity.Error))
            Issue("source_binding_error", diagnostic.Id, new { message = diagnostic.ToString() },
                "Semantic-model evidence is local, not a successful product API compile.");
        var emitted = new HashSet<string>(StringComparer.Ordinal);
        string SourceId(ISymbol symbol) => "source:" + version + ":" + SourceName(symbol);
        void EmitSource(ISymbol symbol, SyntaxNode declaration)
        {
            var id = SourceId(symbol);
            emitted.Add(id);
            Write(nodes, new { id, kind = "source_" + symbol.Kind.ToString().ToLowerInvariant(), bridge = SourceBridge(symbol),
                name = SourceName(symbol), assembly = SymbolAssembly(symbol), version,
                evidence = Location(declaration, hashes[declaration.SyntaxTree.FilePath]),
                constant = symbol is IFieldSymbol f && f.HasConstantValue ? Constant(f.ConstantValue) : null,
                constantType = symbol is IFieldSymbol cf && cf.HasConstantValue ? cf.Type.ToDisplayString() : null,
                anonymous = symbol is IMethodSymbol { MethodKind: MethodKind.AnonymousFunction },
                processed = "roslyn_semantic" });
            if (symbol is IMethodSymbol { MethodKind: MethodKind.AnonymousFunction })
                Issue("anonymous_delegate_dispatch", id, Location(declaration, hashes[declaration.SyntaxTree.FilePath]),
                    "Anonymous body identity is resolved, but delegate value flow, captured state and actual invocation remain unproven.");
        }
        string EnsureOrigin(ISymbol symbol, SyntaxNode site)
        {
            var id = SourceId(symbol);
            if (!emitted.Contains(id))
            {
                var declaration = symbol.DeclaringSyntaxReferences
                    .OrderBy(x => x.SyntaxTree.FilePath, StringComparer.Ordinal).ThenBy(x => x.Span.Start)
                    .FirstOrDefault()?.GetSyntax() ?? site;
                EmitSource(symbol, declaration);
            }
            return id;
        }
        foreach (var tree in trees)
        {
            var hash = hashes[tree.FilePath];
            var model = compilation.GetSemanticModel(tree);
            var rootNode = tree.GetRoot();
            foreach (var declaration in rootNode.DescendantNodes().Where(n =>
                n is BaseTypeDeclarationSyntax or BaseMethodDeclarationSyntax or PropertyDeclarationSyntax or
                    EventDeclarationSyntax or AccessorDeclarationSyntax or DelegateDeclarationSyntax or EnumMemberDeclarationSyntax ||
                    n is VariableDeclaratorSyntax && n.Parent?.Parent is BaseFieldDeclarationSyntax))
            {
                var symbol = model.GetDeclaredSymbol(declaration);
                if (symbol == null) continue;
                var id = SourceId(symbol);
                EmitSource(symbol, declaration);
                if (symbol is INamedTypeSymbol type)
                {
                    foreach (var ancestor in type.Interfaces.Cast<ITypeSymbol>().Concat(type.BaseType == null ? [] : new[] { type.BaseType }))
                        Edge(id, "source-symbol:" + SymbolAssembly(ancestor) + "::" + Symbol(ancestor),
                            "inherits_or_implements", Location(declaration, hash), "symbolic");
                }
            }
            foreach (var node in rootNode.DescendantNodes())
            {
                if (node is MemberAccessExpressionSyntax member &&
                    !(member.Parent is AssignmentExpressionSyntax writing && writing.Left == member) &&
                    model.GetSymbolInfo(member).Symbol is ISymbol readTarget &&
                    (readTarget is IFieldSymbol || readTarget is IPropertySymbol))
                {
                    var reader = model.GetEnclosingSymbol(node.SpanStart);
                    if (reader != null)
                        Edge(EnsureOrigin(reader, node),
                            "source-symbol:" + SymbolAssembly(readTarget) + "::" + Symbol(readTarget),
                            "state_read", new { site = Location(node, hash), text = node.ToString(),
                                bridge = SourceBridge(readTarget),
                                targetOwner = readTarget.ContainingType == null ? null :
                                    SymbolAssembly(readTarget) + "::" + SourceType(readTarget.ContainingType) }, "symbolic");
                }
                if (node is IdentifierNameSyntax identifier &&
                    model.GetSymbolInfo(identifier).Symbol is IFieldSymbol { HasConstantValue: true } constant &&
                    constant.Type.SpecialType == SpecialType.System_Byte &&
                    constant.ContainingAssembly.Name == "CurrentProductSource")
                {
                    var enclosing = model.GetEnclosingSymbol(node.SpanStart);
                    var context = node.Ancestors().FirstOrDefault(x => x is CaseSwitchLabelSyntax or
                        AssignmentExpressionSyntax or InvocationExpressionSyntax or EqualsValueClauseSyntax or
                        BinaryExpressionSyntax);
                    Write(nodes, new { id = "source-use:" + version + ":" + tree.FilePath + ":" + node.SpanStart,
                        kind = "source_constant_use", name = Symbol(constant), value = constant.ConstantValue,
                        owner = enclosing == null ? null : EnsureOrigin(enclosing, node),
                        context = context?.Kind().ToString(), expression = context?.ToString(),
                        evidence = Location(node, hash), processed = "roslyn_semantic" });
                }
                string? kind = node switch {
                    InvocationExpressionSyntax => "call",
                    ObjectCreationExpressionSyntax => "construct",
                    AssignmentExpressionSyntax assignment when assignment.IsKind(SyntaxKind.AddAssignmentExpression) => "add_assign_or_subscribe",
                    AssignmentExpressionSyntax assignment when assignment.IsKind(SyntaxKind.SubtractAssignmentExpression) => "subtract_assign_or_unsubscribe",
                    AssignmentExpressionSyntax => "state_write",
                    _ => null
                };
                if (kind == null) continue;
                var owner = model.GetEnclosingSymbol(node.SpanStart);
                if (owner == null) continue;
                SyntaxNode targetNode = node is AssignmentExpressionSyntax assign ? assign.Left : node;
                var target = model.GetSymbolInfo(targetNode).Symbol;
                var from = EnsureOrigin(owner, node);
                if (target == null)
                {
                    Issue("unbound_source_operation", from, new { site = Location(node, hash), text = node.ToString() },
                        "No resolved target; no confirmed coverage inferred.");
                    continue;
                }
                if ((target is IEventSymbol || target is IFieldSymbol { Type.TypeKind: TypeKind.Delegate }) &&
                    node is AssignmentExpressionSyntax a &&
                    (a.IsKind(SyntaxKind.AddAssignmentExpression) || a.IsKind(SyntaxKind.SubtractAssignmentExpression)))
                {
                    kind = a.IsKind(SyntaxKind.AddAssignmentExpression) ? "event_subscribe" : "event_unsubscribe";
                    if (model.GetSymbolInfo(a.Right).Symbol is IMethodSymbol handler)
                        Edge(from, "source-symbol:" + SymbolAssembly(handler) + "::" + Symbol(handler),
                            "subscription_handler", new { site = Location(node, hash), @event = Symbol(target),
                                bridge = SourceBridge(handler) }, "symbolic");
                    else
                        Issue("dynamic_event_handler", from, new { site = Location(node, hash), text = a.Right.ToString() },
                            "Lambda/delegate value requires dataflow resolution; subscription does not prove callback invocation.");
                }
                Edge(from, "source-symbol:" + SymbolAssembly(target) + "::" + Symbol(target), kind,
                    new { site = Location(node, hash), text = node.ToString(),
                        bridge = SourceBridge(target is IPropertySymbol property && kind == "state_write" && property.SetMethod != null
                            ? property.SetMethod : target),
                        targetOwner = target.ContainingType == null ? null :
                            SymbolAssembly(target) + "::" + SourceType(target.ContainingType) }, "symbolic");
            }
        }
    }

    static int Main(string[] args)
    {
        if (args.Length != 2) { Console.Error.WriteLine("AuditScan <config.json> <output-directory>"); return 2; }
        using var doc = JsonDocument.Parse(File.ReadAllText(args[0]));
        var config = doc.RootElement;
        Directory.CreateDirectory(args[1]);
        using var nw = new StreamWriter(Path.Combine(args[1], "code-inventory.jsonl"));
        using var ew = new StreamWriter(Path.Combine(args[1], "code-relations.jsonl"));
        using var iw = new StreamWriter(Path.Combine(args[1], "code-unresolved.jsonl"));
        nodes = nw; edges = ew; issues = iw;
        foreach (var item in config.GetProperty("assemblies").EnumerateArray())
            Assembly(item.GetProperty("path").GetString()!, item.GetProperty("bodies").GetBoolean());
        Source(config.GetProperty("project").GetString()!,
            config.GetProperty("sourceReferences").EnumerateArray().Select(x => x.GetString()!).ToArray());
        Console.WriteLine("Metadata, IL and current-source scan complete; inspect unresolved records.");
        return failures == 0 ? 0 : 1;
    }
}
