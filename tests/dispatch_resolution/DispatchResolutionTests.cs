using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Mono.Cecil;
using Mono.Cecil.Cil;

namespace DispatchResolutionTests;

// An executable black-box test driver, not a second resolver/classifier. Expected
// method definitions are chosen explicitly when building each synthetic fixture.
internal static class Program
{
    static readonly JsonSerializerOptions Json = new() { WriteIndented = false };
    static string root = "", resolver = "", dotnet = "";
    static readonly List<object> checks = [];
    static readonly List<object> commands = [];
    static int failed;
    static string Hash(string path) { using var f = File.OpenRead(path); return Convert.ToHexString(SHA256.HashData(f)); }
    static string HashText(string text) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)));
    static void NewText(string path, string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        using var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        using var writer = new StreamWriter(file, new UTF8Encoding(false));
        writer.Write(text);
    }
    static void Save(string path, object value) => NewText(path, JsonSerializer.Serialize(value, Json));
    static void Require(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
    static string S(JsonNode? node) => node!.GetValue<string>();
    static int N(JsonNode? node) => node!.GetValue<int>();
    static JsonObject Clone(JsonObject row) => (JsonObject)row.DeepClone();
    static void Test(string name, Action action)
    {
        try { action(); checks.Add(new { name, passed = true }); Console.WriteLine("PASS " + name); }
        catch (Exception ex) { failed++; checks.Add(new { name, passed = false, error = ex.ToString() }); Console.WriteLine("FAIL " + name + ": " + ex.Message); }
    }
    sealed record Expected(string Label, MethodDefinition Definition, string Status, string Reason);
    sealed class Fixtures
    {
        public required string Caller { get; init; }
        public required string Targets { get; init; }
        public required string Facade { get; init; }
        public required string Foreign { get; init; }
        public required string Duplicate { get; init; }
        public required string CycleA { get; init; }
        public required string CycleB { get; init; }
        public required Dictionary<string, JsonObject> Issues { get; init; }
        public required Dictionary<string, Expected> Expected { get; init; }
        public string[] NormalInputs => [Caller, Targets, Facade];
    }
    static TypeDefinition Type(ModuleDefinition module, string ns, string name, TypeAttributes extra = 0)
    {
        var type = new TypeDefinition(ns, name, TypeAttributes.Public | TypeAttributes.Class | extra,
            (extra & TypeAttributes.Interface) != 0 ? null : module.TypeSystem.Object);
        module.Types.Add(type);
        return type;
    }
    static MethodDefinition Method(TypeDefinition type, string name, MethodAttributes extra = 0, params TypeReference[] args)
    {
        var method = new MethodDefinition(name, MethodAttributes.Public | MethodAttributes.HideBySig | extra, type.Module.TypeSystem.Void);
        foreach (var arg in args) method.Parameters.Add(new ParameterDefinition(arg));
        type.Methods.Add(method);
        if (!method.IsAbstract) method.Body.Instructions.Add(Instruction.Create(OpCodes.Ret));
        return method;
    }
    static AssemblyDefinition Assembly(string name) => AssemblyDefinition.CreateAssembly(new AssemblyNameDefinition(name, new Version(1, 2, 3, 4)), name + ".dll", ModuleKind.Dll);
    static void EmitCaller(TypeDefinition callers, string label, MethodReference target, OpCode? opcode = null)
    {
        var method = Method(callers, label, MethodAttributes.Static);
        method.Body.Instructions.Clear();
        var il = method.Body.GetILProcessor();
        if (target.HasThis) il.Append(il.Create(OpCodes.Ldnull));
        foreach (var p in target.Parameters)
            il.Append(p.ParameterType.MetadataType == MetadataType.Int32 ? il.Create(OpCodes.Ldc_I4_0) : il.Create(OpCodes.Ldnull));
        il.Append(il.Create(opcode ?? OpCodes.Callvirt, target));
        if (target.ReturnType.MetadataType != MetadataType.Void) il.Append(il.Create(OpCodes.Pop));
        il.Append(il.Create(OpCodes.Ret));
    }
    static AssemblyNameReference Ref(ModuleDefinition module, string name)
    {
        var reference = new AssemblyNameReference(name, new Version(1, 2, 3, 4));
        module.AssemblyReferences.Add(reference);
        return reference;
    }
    static void Forward(ModuleDefinition module, string ns, string name, AssemblyNameReference scope)
    {
        var type = new ExportedType(ns, name, module, scope) { Attributes = TypeAttributes.Public, IsForwarder = true };
        module.ExportedTypes.Add(type);
    }
    static string Declared(MethodReference method)
    {
        var type = method.DeclaringType.GetElementType();
        return type.Scope.Name.Replace(".dll", "", StringComparison.Ordinal) + "::" + method.FullName;
    }
    static Fixtures BuildFixtures()
    {
        string dir = Path.Combine(root, "fixtures");
        Directory.CreateDirectory(dir);
        using var targets = Assembly("DispatchTargets");
        var normal = Type(targets.MainModule, "Synthetic", "Normal");
        var plain = Method(normal, "Plain");
        var open = Method(normal, "Open", MethodAttributes.Virtual | MethodAttributes.NewSlot);
        var derived = Type(targets.MainModule, "Synthetic", "Derived");
        derived.BaseType = normal;
        var final = Method(derived, "Open", MethodAttributes.Virtual | MethodAttributes.Final);
        final.Overrides.Add(open);
        var sealedType = Type(targets.MainModule, "Synthetic", "Sealed", TypeAttributes.Sealed);
        var sealedMethod = Method(sealedType, "SealedMethod", MethodAttributes.Virtual | MethodAttributes.NewSlot);
        var sealedChild = Type(targets.MainModule, "Synthetic", "SealedChild", TypeAttributes.Sealed);
        sealedChild.BaseType = normal;
        var contract = Type(targets.MainModule, "Synthetic", "IContract", TypeAttributes.Interface | TypeAttributes.Abstract);
        var interfaceMethod = Method(contract, "Invoke", MethodAttributes.Virtual | MethodAttributes.NewSlot | MethodAttributes.Abstract);
        var box = Type(targets.MainModule, "Synthetic", "Box`1");
        var t = new GenericParameter("T", box);
        box.GenericParameters.Add(t);
        var pickT = Method(box, "Pick", 0, t);
        var pickInt = Method(box, "Pick", 0, targets.MainModule.TypeSystem.Int32);
        var genericOne = Method(normal, "Transform");
        var oneT = new GenericParameter("T", genericOne);
        genericOne.GenericParameters.Add(oneT);
        genericOne.Parameters.Add(new ParameterDefinition(oneT));
        var genericTwo = Method(normal, "Transform");
        var twoT = new GenericParameter("T", genericTwo);
        genericTwo.GenericParameters.Add(twoT);
        genericTwo.Parameters.Add(new ParameterDefinition(twoT));
        genericTwo.Parameters.Add(new ParameterDefinition(targets.MainModule.TypeSystem.Int32));
        var forwarded = Method(Type(targets.MainModule, "Forwarded", "Widget"), "Ping");
        Method(Type(targets.MainModule, "Forwarded", "Ambiguous"), "Ping");
        var invalidStatic = Method(normal, "Static", MethodAttributes.Static);
        string targetsPath = Path.Combine(dir, "DispatchTargets.dll");
        targets.Write(targetsPath);
        using var facade = Assembly("DispatchFacade");
        Forward(facade.MainModule, "Forwarded", "Widget", Ref(facade.MainModule, "DispatchTargets"));
        Forward(facade.MainModule, "Forwarded", "Ambiguous", Ref(facade.MainModule, "DispatchTargets"));
        Forward(facade.MainModule, "Forwarded", "Ambiguous", Ref(facade.MainModule, "DispatchTargets"));
        string facadePath = Path.Combine(dir, "DispatchFacade.dll");
        facade.Write(facadePath);
        using var foreign = Assembly("AdjacentOnly");
        var foreignMethod = Method(Type(foreign.MainModule, "Foreign", "Hidden"), "Ping");
        string foreignPath = Path.Combine(dir, "AdjacentOnly.dll");
        foreign.Write(foreignPath);
        using var duplicate = Assembly("DuplicateMembers");
        var duplicateType = Type(duplicate.MainModule, "Synthetic", "Duplicate");
        var duplicateMethod = Method(duplicateType, "Same");
        Method(duplicateType, "Same");
        var repeatedTypeMethod = Method(Type(duplicate.MainModule, "Synthetic", "RepeatedType"), "Ping");
        Method(Type(duplicate.MainModule, "Synthetic", "RepeatedType"), "Ping", MethodAttributes.Virtual | MethodAttributes.NewSlot);
        string duplicatePath = Path.Combine(dir, "DuplicateMembers.dll");
        duplicate.Write(duplicatePath);
        using var cycleA = Assembly("CycleA");
        using var cycleB = Assembly("CycleB");
        Forward(cycleA.MainModule, "Cyclic", "Widget", Ref(cycleA.MainModule, "CycleB"));
        Forward(cycleB.MainModule, "Cyclic", "Widget", Ref(cycleB.MainModule, "CycleA"));
        string cycleAPath = Path.Combine(dir, "CycleA.dll"), cycleBPath = Path.Combine(dir, "CycleB.dll");
        cycleA.Write(cycleAPath); cycleB.Write(cycleBPath);

        using var caller = Assembly("DispatchCaller");
        var module = caller.MainModule;
        var callers = Type(module, "Synthetic", "Calls");
        var expectations = new Dictionary<string, Expected>(StringComparer.Ordinal);
        void Add(string label, MethodDefinition target, string status, string reason, MethodReference? reference = null)
        {
            EmitCaller(callers, label, reference ?? module.ImportReference(target));
            expectations.Add(label, new(label, target, status, reason));
        }
        Add("nonvirtual", plain, "fixed-declared-target", "nonvirtual-declared-method");
        Add("overridable", open, "runtime-dispatch", "overridable-virtual-target");
        Add("final_override", final, "fixed-declared-target", "final-virtual-declared-method");
        Add("sealed_declaration", sealedMethod, "fixed-declared-target", "sealed-declaring-type");
        Add("interface", interfaceMethod, "runtime-dispatch", "interface-target");
        EmitCaller(callers, "sealed_receiver_inherited_virtual",
            new MethodReference("Open", module.TypeSystem.Void, module.ImportReference(sealedChild)) { HasThis = true });
        MethodReference OnBox(MethodDefinition method)
        {
            var imported = module.ImportReference(method);
            var instance = new GenericInstanceType(imported.DeclaringType);
            instance.GenericArguments.Add(module.TypeSystem.String);
            imported.DeclaringType = instance;
            return imported;
        }
        Add("generic_type_parameter", pickT, "fixed-declared-target", "nonvirtual-declared-method", OnBox(pickT));
        Add("generic_type_overload", pickInt, "fixed-declared-target", "nonvirtual-declared-method", OnBox(pickInt));
        MethodReference Instantiate(MethodDefinition method)
        {
            var instance = new GenericInstanceMethod(module.ImportReference(method));
            instance.GenericArguments.Add(module.TypeSystem.String);
            return instance;
        }
        Add("generic_method_one", genericOne, "fixed-declared-target", "nonvirtual-declared-method", Instantiate(genericOne));
        Add("generic_method_two", genericTwo, "fixed-declared-target", "nonvirtual-declared-method", Instantiate(genericTwo));
        var forwardedType = new TypeReference("Forwarded", "Widget", module, Ref(module, "DispatchFacade"));
        Add("forwarded", forwarded, "fixed-declared-target", "nonvirtual-declared-method",
            new MethodReference("Ping", module.TypeSystem.Void, forwardedType) { HasThis = true });
        var missingType = new TypeReference("Missing", "Ghost", module, Ref(module, "MissingDependency"));
        EmitCaller(callers, "missing_dependency", new MethodReference("Ping", module.TypeSystem.Void, missingType) { HasThis = true });
        EmitCaller(callers, "adjacent_not_input", module.ImportReference(foreignMethod));
        var moduleReference = new ModuleReference("OfflineExtra.netmodule");
        module.ModuleReferences.Add(moduleReference);
        var moduleScopedType = new TypeReference("Synthetic", "ModuleScoped", module, moduleReference);
        EmitCaller(callers, "module_reference_scope", new MethodReference("Ping", module.TypeSystem.Void, moduleScopedType) { HasThis = true });
        EmitCaller(callers, "host_fallback", module.ImportReference(typeof(object).GetMethod("GetType")!));
        EmitCaller(callers, "actual_call", module.ImportReference(plain), OpCodes.Call);
        EmitCaller(callers, "static_callvirt", module.ImportReference(invalidStatic));
        var badBox = (GenericInstanceType)OnBox(pickT).DeclaringType;
        badBox.GenericArguments.Add(module.TypeSystem.Int32);
        var badArity = module.ImportReference(pickT); badArity.DeclaringType = badBox;
        EmitCaller(callers, "generic_type_bad_arity", badArity);
        var badConvention = module.ImportReference(plain); badConvention.ExplicitThis = true;
        EmitCaller(callers, "bad_calling_convention", badConvention);
        EmitCaller(callers, "ambiguous_member", module.ImportReference(duplicateMethod));
        EmitCaller(callers, "ambiguous_type", module.ImportReference(repeatedTypeMethod));
        var ambiguousForward = new TypeReference("Forwarded", "Ambiguous", module, Ref(module, "DispatchFacade"));
        EmitCaller(callers, "ambiguous_forwarding", new MethodReference("Ping", module.TypeSystem.Void, ambiguousForward) { HasThis = true });
        var cyclicType = new TypeReference("Cyclic", "Widget", module, Ref(module, "CycleA"));
        EmitCaller(callers, "cyclic_forwarding", new MethodReference("Ping", module.TypeSystem.Void, cyclicType) { HasThis = true });
        string callerPath = Path.Combine(dir, "DispatchCaller.dll");
        caller.Write(callerPath);
        // Read only synthetic output to capture actual post-write MethodDef tokens and offsets.
        using var saved = AssemblyDefinition.ReadAssembly(callerPath);
        var issues = new Dictionary<string, JsonObject>(StringComparer.Ordinal);
        foreach (var method in saved.MainModule.Types.Single(x => x.Name == "Calls").Methods)
        {
            var instruction = method.Body.Instructions.Single(x => x.Operand is MethodReference);
            issues.Add(method.Name, new JsonObject {
                ["id"] = "synthetic:" + method.Name, ["kind"] = "virtual_dispatch",
                ["subject"] = "assembly:" + Hash(callerPath) + ":method:" + method.FullName,
                ["evidence"] = new JsonObject { ["target"] = Declared((MethodReference)instruction.Operand),
                    ["site"] = new JsonObject { ["path"] = callerPath, ["hash"] = Hash(callerPath),
                        ["token"] = method.MetadataToken.ToUInt32(), ["ilOffset"] = instruction.Offset, ["opcode"] = instruction.OpCode.Name } }
            });
        }
        Save(Path.Combine(dir, "expected-definitions.json"), expectations.Values.Select(x => new {
            label = x.Label, token = x.Definition.MetadataToken.ToUInt32(), signature = x.Definition.FullName,
            path = targetsPath, sha256 = Hash(targetsPath), status = x.Status, reason = x.Reason,
            isVirtual = x.Definition.IsVirtual, isFinal = x.Definition.IsFinal, declaringTypeSealed = x.Definition.DeclaringType.IsSealed }).ToArray());
        return new Fixtures { Caller = callerPath, Targets = targetsPath, Facade = facadePath, Foreign = foreignPath,
            Duplicate = duplicatePath, CycleA = cycleAPath, CycleB = cycleBPath, Issues = issues, Expected = expectations };
    }

    sealed record RunResult(int Exit, JsonObject? Receipt, JsonObject[] Rows, string Output, string[] InputLines);
    static int Exec(string name, params string[] args)
    {
        string logDir = Path.Combine(root, "commands", name);
        Directory.CreateDirectory(logDir);
        Save(Path.Combine(logDir, "start.json"), new { executable = dotnet, arguments = args, cwd = Environment.CurrentDirectory });
        var info = new ProcessStartInfo(dotnet) { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
        foreach (var arg in args) info.ArgumentList.Add(arg);
        using var process = Process.Start(info) ?? throw new InvalidOperationException("process did not start");
        var stdout = process.StandardOutput.ReadToEndAsync();
        var stderr = process.StandardError.ReadToEndAsync();
        if (!process.WaitForExit(120000)) { process.Kill(entireProcessTree: true); throw new TimeoutException("resolver exceeded 120s"); }
        string outPath = Path.Combine(logDir, "stdout.txt"), errPath = Path.Combine(logDir, "stderr.txt");
        NewText(outPath, stdout.GetAwaiter().GetResult()); NewText(errPath, stderr.GetAwaiter().GetResult());
        var command = new { name, executable = dotnet, arguments = args, exit = process.ExitCode,
            stdout = outPath, stdoutSha256 = Hash(outPath), stderr = errPath, stderrSha256 = Hash(errPath) };
        commands.Add(command); Save(Path.Combine(logDir, "result.json"), command);
        return process.ExitCode;
    }
    static RunResult Run(string name, IEnumerable<JsonObject> rows, string[] files, Action<JsonObject>? mutateManifest = null,
        Func<string[], string[]>? mutateLines = null)
    {
        string dir = Path.Combine(root, "cases", name), output = Path.Combine(dir, "out");
        Directory.CreateDirectory(dir);
        var manifest = new JsonObject { ["files"] = new JsonArray(files.Select(path => (JsonNode)new JsonObject {
            ["path"] = path, ["sha256"] = Hash(path), ["role"] = "managed_assembly" }).ToArray()) };
        mutateManifest?.Invoke(manifest);
        string inputPath = Path.Combine(dir, "inputs.json"), unresolvedPath = Path.Combine(dir, "unresolved.jsonl");
        NewText(inputPath, manifest.ToJsonString(Json));
        string[] lines = rows.Select(x => x.ToJsonString(Json)).ToArray();
        if (mutateLines != null) lines = mutateLines(lines);
        NewText(unresolvedPath, string.Join("\n", lines) + "\n");
        int exit = Exec(name, resolver, "--inputs", inputPath, "--unresolved", unresolvedPath, "--out", output);
        var receipt = File.Exists(Path.Combine(output, "result.json")) ? JsonNode.Parse(File.ReadAllText(Path.Combine(output, "result.json"))) as JsonObject : null;
        var resolutions = File.Exists(Path.Combine(output, "resolutions.jsonl")) ? File.ReadLines(Path.Combine(output, "resolutions.jsonl")).Select(x => (JsonObject)JsonNode.Parse(x)!).ToArray() : [];
        if (receipt != null)
        {
            Require(N(receipt["exit"]) == exit, "receipt/process exit differ");
            Require(receipt["productVerification"]!.GetValue<bool>() == false && receipt["gameLaunched"]!.GetValue<bool>() == false &&
                receipt["deployed"]!.GetValue<bool>() == false, "scope flags");
            Require(S(receipt["identities"]!["inputs"]!["sha256"]) == Hash(inputPath), "inputs identity");
            Require(S(receipt["identities"]!["unresolved"]!["sha256"]) == Hash(unresolvedPath), "unresolved identity");
            Require(S(receipt["identities"]!["tool"]!["sha256"]) == Hash(resolver), "tool identity");
            Require(S(receipt["resolutions"]!["sha256"]) == Hash(Path.Combine(output, "resolutions.jsonl")), "output identity");
            Require(receipt["identities"]!["references"]!.AsArray().Any(x => S(x!["path"]).EndsWith("Mono.Cecil.dll", StringComparison.OrdinalIgnoreCase)), "Cecil reference identity");
            Require(N(receipt["counts"]!["inputRows"]) == lines.Length, "physical input row conservation");
            Require(N(receipt["counts"]!["virtualIssues"]) == resolutions.Length && receipt["rowConservation"]!.GetValue<bool>(), "virtual issue conservation");
            Require(receipt["outputComplete"]!.GetValue<bool>() == (N(receipt["counts"]!["invalidRows"]) == 0), "output completeness");
        }
        foreach (var row in resolutions)
            Require(S(row["rawLineSha256"]) == HashText(lines[N(row["sourceLine"]) - 1]), "original line hash");
        return new(exit, receipt, resolutions, output, lines);
    }
    static void Exact(RunResult run, int index, Expected expected, string targetPath)
    {
        var row = run.Rows[index];
        Require(S(row["status"]) == expected.Status, $"{expected.Label}: status: {row["reason"]}");
        Require(S(row["reason"]) == expected.Reason, expected.Label + ": reason");
        var target = row["target"]!;
        Require(target["token"]!.GetValue<uint>() == expected.Definition.MetadataToken.ToUInt32(), expected.Label + ": exact token");
        Require(S(target["signature"]) == expected.Definition.FullName, expected.Label + ": exact definition signature");
        Require(S(target["path"]) == targetPath && S(target["sha256"]) == Hash(targetPath), expected.Label + ": exact target input identity");
        Require(target["isVirtual"]!.GetValue<bool>() == expected.Definition.IsVirtual, "isVirtual");
        Require(target["isFinal"]!.GetValue<bool>() == expected.Definition.IsFinal, "isFinal");
        Require(target["declaringTypeSealed"]!.GetValue<bool>() == expected.Definition.DeclaringType.IsSealed, "declaringTypeSealed");
    }
    static void Unresolved(RunResult run, string reason)
    {
        Require(run.Exit != 0 && run.Receipt != null, "failure must have nonzero receipt");
        Require(run.Rows.Length > 0, "failure rows were lost");
        foreach (var row in run.Rows)
        {
            Require(S(row["status"]) == "unresolved" && row["target"] == null, "false promotion of invalid/unresolved callsite");
            Require(S(row["reason"]).Contains(reason, StringComparison.Ordinal), "expected reason " + reason + ", actual " + row["reason"]);
        }
    }
    static JsonObject Site(JsonObject row) => row["evidence"]!["site"]!.AsObject();
    static void Before(string scanner)
    {
        string[] lines = File.ReadAllLines(scanner);
        int index = Array.FindIndex(lines, x => x.Trim() == "if (ins.OpCode.Code == Code.Callvirt)");
        Require(index >= 0 && lines[index + 1].Contains("Issue(\"virtual_dispatch\"", StringComparison.Ordinal), "current scanner branch differs; re-review required");
        Save(Path.Combine(root, "before-scanner.json"), new { path = scanner, sha256 = Hash(scanner), startLine = index + 1,
            endLine = index + 3, sourceExcerpt = string.Join("\n", lines.Skip(index).Take(3)),
            observation = "This exact current tool branch emits virtual_dispatch for every callvirt, with no target.IsVirtual guard. Synthetic nonvirtual fixture and actual resolver test demonstrate enumeration refinement only.",
            gameDefectClaim = false, mechanismAcceptance = false, productVerification = false });
    }
    static int Main(string[] args)
    {
        if (args.Length != 6 || args[0] != "--resolver" || args[2] != "--out" || args[4] != "--scanner-source") return 2;
        resolver = Path.GetFullPath(args[1]); root = Path.GetFullPath(args[3]);
        if (Directory.Exists(root) || File.Exists(root)) { Console.Error.WriteLine("test output already exists"); return 2; }
        Directory.CreateDirectory(root);
        dotnet = Environment.GetEnvironmentVariable("DOTNET_HOST_PATH") ?? Environment.ProcessPath!;
        try
        {
            Before(Path.GetFullPath(args[5]));
            var f = BuildFixtures();
            JsonObject Row(string label = "nonvirtual") => Clone(f.Issues[label]);
            Test("valid-dispatch-matrix", () => {
                var expected = f.Expected.Values.ToArray();
                var run = Run("valid-dispatch-matrix", expected.Select(x => Row(x.Label)), f.NormalInputs);
                Require(run.Exit == 0 && run.Rows.Length == expected.Length, "valid matrix failed");
                for (int i = 0; i < expected.Length; i++) Exact(run, i, expected[i], f.Targets);
                Require(N(run.Receipt!["counts"]!["fixed-declared-target"]) == 8 && N(run.Receipt["counts"]!["runtime-dispatch"]) == 2 &&
                    S(run.Receipt["outcome"]) == "completed", "matrix counts/verdict");
            });
            Test("duplicate-identity-and-other-kinds", () => {
                var a = Row(); var b = Row("overridable"); b["id"] = S(a["id"]);
                var run = Run("duplicate-identity-and-other-kinds", [a, new JsonObject { ["kind"] = "dynamic_entry", ["id"] = "other" }, b, Clone(a)], f.NormalInputs);
                Require(run.Exit == 0 && run.Rows.Length == 3 && N(run.Receipt!["counts"]!["otherRows"]) == 1 && N(run.Receipt["counts"]!["duplicateRawIds"]) == 2, "duplicate/nonvirtual accounting");
                Require(run.Rows.Select(x => N(x["sourceLine"])).SequenceEqual([1, 3, 4]), "sourceLine must disambiguate duplicates");
                Exact(run, 0, f.Expected["nonvirtual"], f.Targets); Exact(run, 1, f.Expected["overridable"], f.Targets); Exact(run, 2, f.Expected["nonvirtual"], f.Targets);
            });
            void Negative(string name, string label, string reason, Action<JsonObject>? mutate = null, string[]? files = null, Action<JsonObject>? manifest = null)
                => Test(name, () => { var row = Row(label); mutate?.Invoke(row); Unresolved(Run(name, [row], files ?? f.NormalInputs, manifest), reason); });
            Negative("missing-dependency", "missing_dependency", "assembly-not-input-listed-or-not-hash-matched");
            Negative("inherited-member-not-guessed", "sealed_receiver_inherited_virtual", "declared-target-not-resolved");
            Negative("adjacent-fallback-forbidden", "adjacent_not_input", "assembly-not-input-listed-or-not-hash-matched");
            Negative("module-reference-scope-explicitly-unresolved", "module_reference_scope", "external-netmodule-unsupported");
            Negative("host-framework-fallback-forbidden", "host_fallback", "assembly-not-input-listed-or-not-hash-matched");
            Negative("source-not-input", "nonvirtual", "source-not-input-listed", files: [f.Targets, f.Facade]);
            Negative("source-hash-manifest-drift", "nonvirtual", "source-input-hash-mismatch", manifest: m => m["files"]![0]!["sha256"] = new string('0', 64));
            Negative("source-site-hash-drift", "nonvirtual", "source-site-hash-mismatch", r => Site(r)["hash"] = new string('0', 64));
            Negative("bad-token-table", "nonvirtual", "invalid-method-token", r => Site(r)["token"] = 0x02000001);
            Negative("bad-token-rid", "nonvirtual", "invalid-method-token", r => Site(r)["token"] = 0x06FFFFFF);
            Negative("neighbor-method-not-accepted", "nonvirtual", "source-subject-token-mismatch", r => Site(r)["token"] = Site(Row("overridable"))["token"]!.DeepClone());
            Negative("bad-il-offset", "nonvirtual", "il-offset-not-an-instruction", r => Site(r)["ilOffset"] = N(Site(r)["ilOffset"]) + 1);
            Negative("bad-evidence-opcode", "nonvirtual", "invalid-evidence-opcode", r => Site(r)["opcode"] = "call");
            Negative("bad-actual-opcode", "actual_call", "callsite-is-not-callvirt", r => Site(r)["opcode"] = "callvirt");
            Negative("bad-operand-signature", "generic_type_parameter", "declared-operand-signature-mismatch", r => r["evidence"]!["target"] = Row("generic_type_overload")["evidence"]!["target"]!.DeepClone());
            Negative("bad-source-subject", "nonvirtual", "source-subject-token-mismatch", r => r["subject"] = "unrelated-source");
            Negative("invalid-static-callvirt", "static_callvirt", "invalid-callvirt-target-metadata");
            Negative("invalid-generic-type-arity", "generic_type_bad_arity", "invalid-generic-type-arity");
            Negative("invalid-calling-convention", "bad_calling_convention", "resolved-method-signature-mismatch");
            Negative("forwarded-dependency-not-input", "forwarded", "assembly-not-input-listed-or-not-hash-matched", files: [f.Caller, f.Facade]);
            Negative("duplicate-member-is-ambiguous", "ambiguous_member", "ambiguous-method-definitions", files: [.. f.NormalInputs, f.Duplicate]);
            Negative("duplicate-type-is-ambiguous", "ambiguous_type", "ambiguous-type-definitions", files: [.. f.NormalInputs, f.Duplicate]);
            Negative("duplicate-forwarder-is-ambiguous", "ambiguous_forwarding", "ambiguous-type-definitions");
            Negative("forwarding-cycle-is-unresolved", "cyclic_forwarding", "cyclic-or-excessive-type-forwarding", files: [.. f.NormalInputs, f.CycleA, f.CycleB]);
            Negative("duplicate-input-path", "nonvirtual", "ambiguous-source-input-path", files: [f.Caller, f.Caller, f.Targets]);
            Negative("missing-id-preserved-unresolved", "nonvirtual", "missing-or-invalid-id", r => r.Remove("id"));
            Negative("invalid-input-manifest", "nonvirtual", "inputs-files-not-array", manifest: m => m["files"] = "invalid");
            Test("target-current-hash-drift", () => {
                string path = Path.Combine(root, "mutations", "target-drift.dll"); Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                File.Copy(f.Targets, path); using (var append = new FileStream(path, FileMode.Append)) append.WriteByte(0);
                var run = Run("target-current-hash-drift", [Row()], [f.Caller, path, f.Facade], m => m["files"]![1]!["sha256"] = Hash(f.Targets));
                Unresolved(run, "assembly-not-input-listed-or-not-hash-matched");
                Require(run.Receipt!["problems"]!.AsArray().Any(x => S(x!["code"]) == "input-hash-mismatch"), "target hash drift not recorded");
            });
            Test("source-current-hash-drift", () => {
                string path = Path.Combine(root, "mutations", "source-drift.dll"); File.Copy(f.Caller, path);
                using (var append = new FileStream(path, FileMode.Append)) append.WriteByte(0);
                var row = Row(); Site(row)["path"] = path;
                Unresolved(Run("source-current-hash-drift", [row], [path, f.Targets], m => m["files"]![0]!["sha256"] = Hash(f.Caller)), "source-input-hash-mismatch");
            });
            Test("ambiguous-assembly-identity", () => {
                string path = Path.Combine(root, "mutations", "same-identity.dll"); File.Copy(f.Targets, path);
                Unresolved(Run("ambiguous-assembly-identity", [Row()], [.. f.NormalInputs, path]), "ambiguous-input-assembly");
            });
            Test("assembly-version-not-guessed", () => {
                string path = Path.Combine(root, "mutations", "wrong-version.dll");
                using (var a = AssemblyDefinition.ReadAssembly(f.Targets)) { a.Name.Version = new Version(9, 9, 9, 9); a.Write(path); }
                Unresolved(Run("assembly-version-not-guessed", [Row()], [f.Caller, path, f.Facade]), "assembly-not-input-listed-or-not-hash-matched");
            });
            Test("malformed-line-conserves-following-rows", () => {
                var run = Run("malformed-line-conserves-following-rows", [Row(), Row("overridable")], f.NormalInputs, mutateLines: x => [x[0], "{not-json", x[1]]);
                Require(run.Exit != 0 && run.Rows.Length == 2 && N(run.Receipt!["counts"]!["invalidRows"]) == 1, "malformed line must fail but conserve readable rows");
                Require(N(run.Rows[1]["sourceLine"]) == 3, "line after malformed row"); Exact(run, 0, f.Expected["nonvirtual"], f.Targets); Exact(run, 1, f.Expected["overridable"], f.Targets);
            });
            Test("duplicate-json-key-not-promoted", () => {
                var run = Run("duplicate-json-key-not-promoted", [Row()], f.NormalInputs,
                    mutateLines: x => [x[0].Replace("\"kind\":\"virtual_dispatch\"", "\"kind\":\"virtual_dispatch\",\"kind\":\"virtual_dispatch\"", StringComparison.Ordinal)]);
                Unresolved(run, "duplicate-json-key");
            });
            Test("mixed-partial-resolution-receipt", () => {
                var run = Run("mixed-partial-resolution-receipt", [Row(), Row("overridable"), Row("missing_dependency")], f.NormalInputs);
                Require(run.Exit == 1 && run.Rows.Length == 3 && S(run.Receipt!["outcome"]) == "partial-resolution" &&
                    run.Receipt["outputComplete"]!.GetValue<bool>() && N(run.Receipt["problemCount"]) == 0, "partial resolution is not tool/input failure");
                Require(N(run.Receipt["unresolvedCategories"]!["resolution-unavailable"]) == 1, "partial resolution category");
                Exact(run, 0, f.Expected["nonvirtual"], f.Targets); Exact(run, 1, f.Expected["overridable"], f.Targets);
                Require(S(run.Rows[2]["status"]) == "unresolved" && run.Rows[2]["target"] == null, "missing target promotion");
            });
            Test("invalid-input-verdict", () => {
                var row = Row(); Site(row)["hash"] = new string('0', 64);
                var run = Run("invalid-input-verdict", [row], f.NormalInputs);
                Unresolved(run, "source-site-hash-mismatch");
                Require(S(run.Receipt!["outcome"]) == "invalid-input" && run.Receipt["outputComplete"]!.GetValue<bool>(), "invalid input verdict");
            });
            Test("duplicate-kind-different-last-value", () => {
                var run = Run("duplicate-kind-different-last-value", [Row()], f.NormalInputs,
                    mutateLines: x => [x[0].Replace("\"kind\":\"virtual_dispatch\"", "\"kind\":\"virtual_dispatch\",\"kind\":\"dynamic_entry\"", StringComparison.Ordinal)]);
                Unresolved(run, "duplicate-json-key");
            });
            Test("unicode-raw-row-identity", () => {
                var run = Run("unicode-raw-row-identity", [Row()], f.NormalInputs,
                    mutateLines: x => [x[0].Replace("synthetic:nonvirtual", "synthetic:非虚方法😀", StringComparison.Ordinal)]);
                Require(run.Exit == 0 && S(run.Rows[0]["rawId"]) == "synthetic:非虚方法😀", "Unicode id/line hash preservation");
                Exact(run, 0, f.Expected["nonvirtual"], f.Targets);
            });
            Test("relative-input-paths", () => {
                var row = Row();
                string dir = Path.Combine(root, "cases", "relative-input-paths");
                Site(row)["path"] = Path.GetRelativePath(dir, f.Caller);
                var run = Run("relative-input-paths", [row], f.NormalInputs, m => {
                    foreach (var item in m["files"]!.AsArray()) item!["path"] = Path.GetRelativePath(dir, S(item["path"])); });
                Require(run.Exit == 0, "relative paths failed"); Exact(run, 0, f.Expected["nonvirtual"], f.Targets);
            });
            Test("existing-output-directory-protected", () => {
                string dir = Path.Combine(root, "preexisting"); Directory.CreateDirectory(dir);
                string sentinel = Path.Combine(dir, "sentinel.txt"); NewText(sentinel, "do not overwrite"); string before = Hash(sentinel);
                int exit = Exec("existing-output-directory-protected", resolver, "--inputs", "absent", "--unresolved", "absent", "--out", dir);
                Require(exit != 0 && Hash(sentinel) == before && Directory.GetFiles(dir).Length == 1, "existing directory touched");
            });
            Test("existing-output-file-protected", () => {
                string path = Path.Combine(root, "preexisting-file"); NewText(path, "do not overwrite"); string before = Hash(path);
                int exit = Exec("existing-output-file-protected", resolver, "--inputs", "absent", "--unresolved", "absent", "--out", path);
                Require(exit != 0 && Hash(path) == before, "existing file touched");
            });
            Test("completed-output-repeat-protected", () => {
                string dir = Path.Combine(root, "cases", "valid-dispatch-matrix"); string output = Path.Combine(dir, "out");
                var before = Directory.GetFiles(output).ToDictionary(x => x, Hash);
                int exit = Exec("completed-output-repeat-protected", resolver, "--inputs", Path.Combine(dir, "inputs.json"), "--unresolved", Path.Combine(dir, "unresolved.jsonl"), "--out", output);
                Require(exit != 0 && before.All(x => Hash(x.Key) == x.Value) && Directory.GetFiles(output).Length == before.Count, "completed evidence overwritten");
            });
        }
        catch (Exception ex) { failed++; checks.Add(new { name = "test-driver", passed = false, error = ex.ToString() }); Console.Error.WriteLine(ex); }
        Save(Path.Combine(root, "test-result.json"), new { schema = 1, exit = failed == 0 ? 0 : 1, passed = checks.Count - failed, failed,
            checks, commands, resolver = new { path = resolver, sha256 = Hash(resolver) },
            testTool = new { path = typeof(Program).Assembly.Location, sha256 = Hash(typeof(Program).Assembly.Location) },
            cecil = new { path = typeof(AssemblyDefinition).Assembly.Location, sha256 = Hash(typeof(AssemblyDefinition).Assembly.Location) },
            syntheticOnly = true, gameLaunched = false, deployed = false, productVerification = false });
        Console.WriteLine($"Tests: {checks.Count - failed} passed; {failed} failed. Evidence: {root}");
        return failed == 0 ? 0 : 1;
    }
}
