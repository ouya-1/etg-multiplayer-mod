using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Mono.Cecil;
using Mono.Cecil.Cil;

namespace DispatchResolution;

internal sealed record Identity(string Path, string? Sha256, long? Bytes, string? Error = null);
internal sealed record Target(string Path, string Sha256, uint Token, string Signature,
    bool IsVirtual, bool IsFinal, bool DeclaringTypeSealed);
internal sealed record Resolution(JsonElement? RawId, long SourceLine, string RawLineSha256, string Status, string Reason,
    JsonElement? Site, string? DeclaredTarget, Target? Target, string? FailureCategory = null);
internal sealed class ScopeFailure(string reason, string category = "invalid-input") : Exception(reason)
{
    public string Category { get; } = category;
}

// A lease hashes the very stream Cecil reads. It denies writes/deletes on Windows and
// remains open through the final integrity check. No code in an input assembly executes.
internal sealed class Lease : IDisposable
{
    public string Path { get; }
    public FileStream Stream { get; }
    public Identity Identity { get; }
    public Lease(string path)
    {
        Path = System.IO.Path.GetFullPath(path);
        Stream = new FileStream(Path, FileMode.Open, FileAccess.Read, FileShare.Read);
        try { Identity = new(Path, Hash(Stream), Stream.Length); }
        catch { Stream.Dispose(); throw; }
    }
    public static string Hash(Stream stream)
    {
        long position = stream.Position;
        try { stream.Position = 0; return Convert.ToHexString(SHA256.HashData(stream)); }
        finally { stream.Position = position; }
    }
    public bool Unchanged()
    {
        using var current = new FileStream(Path, FileMode.Open, FileAccess.Read, FileShare.Read);
        return current.Length == Identity.Bytes && Hash(current) == Identity.Sha256 &&
            Stream.Length == Identity.Bytes && Hash(Stream) == Identity.Sha256;
    }
    public void Dispose() => Stream.Dispose();
}

internal sealed class InputEntry
{
    public required string Path { get; init; }
    public required string ExpectedSha256 { get; init; }
    public string? AssemblyIdentity { get; set; }
    public string? Error { get; set; }
    public Lease? Lease { get; set; }
    public AssemblyDefinition? Assembly { get; set; }
    public object Receipt() => new { path = Path, role = "managed_assembly", expectedSha256 = ExpectedSha256,
        sha256 = Lease?.Identity.Sha256, bytes = Lease?.Identity.Bytes, assemblyIdentity = AssemblyIdentity,
        hashMatched = Lease != null && Program.SameHash(ExpectedSha256, Lease.Identity.Sha256), error = Error };
}

// Never inherits DefaultAssemblyResolver: neither the host framework, GAC, adjacent
// DLLs nor search directories can supply a target. Exact full assembly identity only.
internal sealed class InputResolver : IAssemblyResolver
{
    readonly Dictionary<string, List<InputEntry>> byIdentity = new(StringComparer.Ordinal);
    readonly Dictionary<ModuleDefinition, InputEntry> modules = new();
    readonly Dictionary<ModuleDefinition, Dictionary<string, int>> typeCounts = new();
    readonly ScopedMetadataResolver metadata;
    public InputResolver() => metadata = new(this);
    public void Load(InputEntry entry)
    {
        var assembly = AssemblyDefinition.ReadAssembly(entry.Lease!.Stream, new ReaderParameters {
            AssemblyResolver = this, MetadataResolver = metadata, ReadingMode = ReadingMode.Deferred,
            ReadSymbols = false, InMemory = false });
        entry.Assembly = assembly;
        entry.AssemblyIdentity = assembly.Name.FullName;
        modules.Add(assembly.MainModule, entry);
        if (!byIdentity.TryGetValue(assembly.Name.FullName, out var candidates))
            byIdentity.Add(assembly.Name.FullName, candidates = []);
        candidates.Add(entry);
    }
    public AssemblyDefinition Resolve(AssemblyNameReference name) => Resolve(name, new ReaderParameters());
    public AssemblyDefinition Resolve(AssemblyNameReference name, ReaderParameters parameters)
    {
        if (!byIdentity.TryGetValue(name.FullName, out var entries))
            throw new ScopeFailure("assembly-not-input-listed-or-not-hash-matched: " + name.FullName, "resolution-unavailable");
        if (entries.Count != 1) throw new ScopeFailure("ambiguous-input-assembly: " + name.FullName, "resolution-unavailable");
        return entries[0].Assembly!;
    }
    public InputEntry Entry(ModuleDefinition module)
    {
        if (!modules.TryGetValue(module, out var entry) || entry.Error != null)
            throw new ScopeFailure("resolved-definition-outside-hash-matched-inputs", "resolution-unavailable");
        return entry;
    }
    void VerifyReferenceType(ModuleDefinition module, string fullName)
    {
        Entry(module);
        if (!typeCounts.TryGetValue(module, out var counts))
        {
            counts = module.GetTypes().Select(x => x.FullName).Concat(module.ExportedTypes.Select(x => x.FullName))
                .GroupBy(x => x, StringComparer.Ordinal).ToDictionary(x => x.Key, x => x.Count(), StringComparer.Ordinal);
            typeCounts.Add(module, counts);
        }
        if (counts.GetValueOrDefault(fullName) > 1)
            throw new ScopeFailure("ambiguous-type-definitions", "resolution-unavailable");
    }
    void VerifyType(TypeDefinition definition) => VerifyReferenceType(definition.Module, definition.FullName);
    public void Dispose()
    {
        foreach (var entry in modules.Values) entry.Assembly?.Dispose();
        modules.Clear();
        typeCounts.Clear();
        byIdentity.Clear();
    }

    sealed class ScopedMetadataResolver(InputResolver owner) : MetadataResolver(owner)
    {
        readonly HashSet<string> resolving = new(StringComparer.Ordinal);
        public override TypeDefinition Resolve(TypeReference type)
        {
            var element = type.GetElementType();
            if (element.Scope is ModuleReference)
                throw new ScopeFailure("external-netmodule-unsupported", "resolution-unavailable");
            if (element.Scope is ModuleDefinition module) owner.VerifyReferenceType(module, element.FullName);
            if (element.Scope is AssemblyNameReference assembly)
                owner.VerifyReferenceType(owner.Resolve(assembly).MainModule, element.FullName);
            string key = element.Scope + "::" + element.FullName;
            if (resolving.Count >= 64 || !resolving.Add(key))
                throw new ScopeFailure("cyclic-or-excessive-type-forwarding", "resolution-unavailable");
            try
            {
                var definition = base.Resolve(type);
                if (definition != null) owner.VerifyType(definition);
                return definition!;
            }
            finally { resolving.Remove(key); }
        }
        public override MethodDefinition Resolve(MethodReference method)
        {
            var definition = base.Resolve(method);
            if (definition == null) return null!;
            owner.VerifyType(definition.DeclaringType);
            // Resolution itself is Cecil's (including generic substitution/forwarding).
            // Reject duplicate definition signatures rather than accepting Cecil's first
            // match. FullName omits parameter type scopes, so even distinct scope-only
            // overloads are conservatively unresolved, never guessed from names.
            if (definition.DeclaringType.Methods.Count(x => x.FullName == definition.FullName) != 1)
                throw new ScopeFailure("ambiguous-method-definitions", "resolution-unavailable");
            SignatureVerifier.Verify(method, definition);
            return definition;
        }
    }
}

internal static class Program
{
    internal static readonly JsonSerializerOptions Json = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
    static readonly StringComparer Paths = OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;
    internal static bool SameHash(string? a, string? b) => ValidHash(a) && ValidHash(b) &&
        string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
    static bool ValidHash(string? hash) => hash is { Length: 64 } && hash.All(Uri.IsHexDigit);
    static JsonElement? Part(JsonElement value, string key) => value.ValueKind == JsonValueKind.Object &&
        value.TryGetProperty(key, out var part) ? part.Clone() : null;
    static string? Text(JsonElement? value) => value is { ValueKind: JsonValueKind.String } ? value.Value.GetString() : null;
    static string NeedText(JsonElement value, string key) => Text(Part(value, key)) is { Length: > 0 } text ? text :
        throw new ScopeFailure("missing-or-invalid-" + key);
    static uint Token(JsonElement? value)
    {
        if (value is { ValueKind: JsonValueKind.Number } && value.Value.TryGetUInt32(out uint token)) return token;
        string? text = Text(value);
        if (text != null && text.StartsWith("0x", StringComparison.OrdinalIgnoreCase) &&
            uint.TryParse(text.AsSpan(2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out token)) return token;
        throw new ScopeFailure("invalid-method-token");
    }
    static string DeclaredKey(MethodReference method)
    {
        TypeReference type = method.DeclaringType;
        while (type is TypeSpecification spec) type = spec.ElementType;
        // Match the historical AuditScan serialization, not an assembly lookup heuristic.
        return (type.Scope?.Name?.Replace(".dll", "", StringComparison.Ordinal) ?? "?") + "::" + method.FullName;
    }
    static void UniqueKeys(JsonElement value)
    {
        if (value.ValueKind == JsonValueKind.Object)
        {
            var names = new HashSet<string>(StringComparer.Ordinal);
            foreach (var prop in value.EnumerateObject())
            {
                if (!names.Add(prop.Name)) throw new ScopeFailure("duplicate-json-key");
                UniqueKeys(prop.Value);
            }
        }
        else if (value.ValueKind == JsonValueKind.Array)
            foreach (var item in value.EnumerateArray()) UniqueKeys(item);
    }
    static Resolution Classify(JsonElement issue, long line, string rawLine, Dictionary<string, List<InputEntry>> entries,
        InputResolver resolver, string basePath, string? manifestError)
    {
        var evidence = Part(issue, "evidence");
        var site = evidence.HasValue ? Part(evidence.Value, "site") : null;
        string? declared = evidence.HasValue ? Text(Part(evidence.Value, "target")) : null;
        var row = new Resolution(Part(issue, "id"), line, Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(rawLine))),
            "unresolved", "unclassified", site, declared, null);
        try
        {
            UniqueKeys(issue);
            NeedText(issue, "id");
            NeedText(issue, "subject");
            if (site is not { ValueKind: JsonValueKind.Object }) throw new ScopeFailure("missing-or-invalid-site");
            if (declared is not { Length: > 0 }) throw new ScopeFailure("missing-or-invalid-declared-target");
            if (manifestError != null) throw new ScopeFailure(manifestError);
            string path = Path.GetFullPath(NeedText(site.Value, "path"), basePath);
            if (!entries.TryGetValue(path, out var sourceEntries)) throw new ScopeFailure("source-not-input-listed");
            if (sourceEntries.Count != 1) throw new ScopeFailure("ambiguous-source-input-path");
            var source = sourceEntries[0];
            if (source.Error != null) throw new ScopeFailure("source-" + source.Error);
            if (!SameHash(NeedText(site.Value, "hash"), source.ExpectedSha256) ||
                !SameHash(source.ExpectedSha256, source.Lease?.Identity.Sha256))
                throw new ScopeFailure("source-site-hash-mismatch");
            uint token = Token(Part(site.Value, "token"));
            if ((token & 0xFF000000) != 0x06000000 || (token & 0x00FFFFFF) == 0)
                throw new ScopeFailure("invalid-method-token");
            MethodDefinition? caller;
            try { caller = source.Assembly!.MainModule.LookupToken(new MetadataToken(token)) as MethodDefinition; }
            catch { throw new ScopeFailure("invalid-method-token"); }
            if (caller == null || caller.MetadataToken.ToUInt32() != token || caller.Module != source.Assembly!.MainModule)
                throw new ScopeFailure("invalid-method-token");
            // Historical subjects bind the source definition as well as its integer token.
            string subject = NeedText(issue, "subject");
            string prefix = "assembly:" + NeedText(site.Value, "hash") + ":method:";
            if (!subject.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) ||
                subject[prefix.Length..] != caller.FullName)
                throw new ScopeFailure("source-subject-token-mismatch");
            var offsetValue = Part(site.Value, "ilOffset");
            if (offsetValue is not { ValueKind: JsonValueKind.Number } ||
                !offsetValue.Value.TryGetInt32(out int offset) || offset < 0)
                throw new ScopeFailure("invalid-il-offset");
            if (NeedText(site.Value, "opcode") != "callvirt") throw new ScopeFailure("invalid-evidence-opcode");
            if (!caller.HasBody) throw new ScopeFailure("source-method-has-no-body");
            var instruction = caller.Body.Instructions.SingleOrDefault(x => x.Offset == offset);
            if (instruction == null) throw new ScopeFailure("il-offset-not-an-instruction");
            if (instruction.OpCode.Code != Code.Callvirt) throw new ScopeFailure("callsite-is-not-callvirt");
            if (instruction.Operand is not MethodReference operand) throw new ScopeFailure("callsite-operand-not-method");
            if (!string.Equals(DeclaredKey(operand), declared, StringComparison.Ordinal))
                throw new ScopeFailure("declared-operand-signature-mismatch");
            if (operand is GenericInstanceMethod generic &&
                generic.GenericArguments.Count != generic.ElementMethod.GenericParameters.Count)
                throw new ScopeFailure("invalid-generic-method-arity");
            var target = operand.Resolve();
            if (target == null) throw new ScopeFailure("declared-target-not-resolved", "resolution-unavailable");
            var targetEntry = resolver.Entry(target.Module);
            if (target.MetadataToken.TokenType != TokenType.Method || target.MetadataToken.RID == 0)
                throw new ScopeFailure("invalid-resolved-target-token");
            if (target.IsStatic || !operand.HasThis || target.IsConstructor ||
                (target.IsAbstract && (!target.IsVirtual || target.IsFinal || target.DeclaringType.IsSealed)))
                throw new ScopeFailure("invalid-callvirt-target-metadata");
            var identity = new Target(targetEntry.Path, targetEntry.Lease!.Identity.Sha256!,
                target.MetadataToken.ToUInt32(), target.FullName, target.IsVirtual, target.IsFinal, target.DeclaringType.IsSealed);
            if (target.DeclaringType.IsInterface)
                return row with { Status = "runtime-dispatch", Reason = "interface-target", Target = identity };
            if (!target.IsVirtual)
                return row with { Status = "fixed-declared-target", Reason = "nonvirtual-declared-method", Target = identity };
            if (target.IsFinal)
                return row with { Status = "fixed-declared-target", Reason = "final-virtual-declared-method", Target = identity };
            if (target.DeclaringType.IsSealed)
                return row with { Status = "fixed-declared-target", Reason = "sealed-declaring-type", Target = identity };
            return row with { Status = "runtime-dispatch", Reason = "overridable-virtual-target", Target = identity };
        }
        catch (ScopeFailure error) { return row with { Reason = error.Message, FailureCategory = error.Category }; }
        catch (Exception error) { return row with { Reason = "callsite-resolution-error: " + error.GetType().Name, FailureCategory = "tool-error" }; }
    }

    static Identity IdentityOf(string path)
    {
        try { using var lease = new Lease(path); return lease.Identity; }
        catch (Exception e) { return new(Path.GetFullPath(path), null, null, e.GetType().Name); }
    }
    static void WriteJson(string path, object data)
    {
        using var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        JsonSerializer.Serialize(stream, data, Json);
        stream.Flush(true);
    }
    static string FreshOutput(string output)
    {
        string full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(output));
        if (Directory.Exists(full) || File.Exists(full)) throw new ScopeFailure("output-already-exists");
        string parent = Path.GetDirectoryName(full) ?? throw new ScopeFailure("output-parent-missing");
        Directory.CreateDirectory(parent);
        string staging = Path.Combine(parent, ".dispatch-resolution-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(staging);
        try { Directory.Move(staging, full); } // Atomic fail-if-exists, including competing runs.
        catch { Directory.Delete(staging); throw; }
        return full;
    }
    static int Main(string[] args)
    {
        string? output = null;
        try
        {
            var parsed = new Dictionary<string, string>(StringComparer.Ordinal);
            if (args.Length != 6) throw new ScopeFailure("usage: --inputs <inputs.json> --unresolved <unresolved.jsonl> --out <fresh-directory>");
            for (int i = 0; i < args.Length; i += 2)
                if (args[i] is not ("--inputs" or "--unresolved" or "--out") || !parsed.TryAdd(args[i], args[i + 1]))
                    throw new ScopeFailure("invalid-or-duplicate-cli-option");
            output = FreshOutput(parsed["--out"]);
            return Run(parsed["--inputs"], parsed["--unresolved"], output);
        }
        catch (Exception error)
        {
            // Never synthesize an exit=0 receipt after setup/output/I/O failure.
            Console.Error.WriteLine(error is ScopeFailure ? error.Message : "fatal-error: " + error.GetType().Name);
            return 2;
        }
    }
    static int Run(string inputPath, string unresolvedPath, string output)
    {
        inputPath = Path.GetFullPath(inputPath);
        unresolvedPath = Path.GetFullPath(unresolvedPath);
        string basePath = Path.GetDirectoryName(inputPath)!;
        var problems = new List<object>();
        long problemCount = 0;
        void Problem(string code, string? path = null, long? line = null)
        {
            problemCount++;
            if (problems.Count < 1000) problems.Add(new { code, path, sourceLine = line });
        }
        var inputs = new List<InputEntry>();
        var byPath = new Dictionary<string, List<InputEntry>>(Paths);
        var otherRoles = new Dictionary<string, long>(StringComparer.Ordinal);
        using var resolver = new InputResolver();
        Lease? manifest = null, unresolved = null;
        string? manifestError = null;
        bool readComplete = false;
        long inputRows = 0, virtualIssues = 0, otherRows = 0, invalidRows = 0, duplicateRawIds = 0;
        var otherKinds = new Dictionary<string, long>(StringComparer.Ordinal);
        var seenIds = new HashSet<string>(StringComparer.Ordinal);
        var counts = new Dictionary<string, long> { ["fixed-declared-target"] = 0, ["runtime-dispatch"] = 0, ["unresolved"] = 0 };
        var unresolvedCategories = new Dictionary<string, long>(StringComparer.Ordinal);
        var unresolvedReasons = new Dictionary<string, long>(StringComparer.Ordinal);
        Identity inputIdentity = IdentityOf(inputPath), unresolvedIdentity = IdentityOf(unresolvedPath);
        // Only virtual rows are spooled, never the potentially huge nonvirtual file.
        using var pending = new FileStream(Path.Combine(output, ".pending-" + Guid.NewGuid().ToString("N")),
            FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None, 65536, FileOptions.DeleteOnClose);
        try
        {
            try
            {
                manifest = new Lease(inputPath);
                inputIdentity = manifest.Identity;
                using var doc = JsonDocument.Parse(manifest.Stream);
                UniqueKeys(doc.RootElement);
                var files = doc.RootElement.GetProperty("files");
                if (files.ValueKind != JsonValueKind.Array) throw new ScopeFailure("inputs-files-not-array");
                foreach (var file in files.EnumerateArray())
                {
                    string role = NeedText(file, "role");
                    if (role != "managed_assembly") { otherRoles[role] = otherRoles.GetValueOrDefault(role) + 1; continue; }
                    string path = Path.GetFullPath(NeedText(file, "path"), basePath);
                    var entry = new InputEntry { Path = path, ExpectedSha256 = NeedText(file, "sha256") };
                    inputs.Add(entry);
                    if (!byPath.TryGetValue(path, out var samePath)) byPath.Add(path, samePath = []);
                    samePath.Add(entry);
                }
                foreach (var entry in inputs)
                {
                    try
                    {
                        if (byPath[entry.Path].Count != 1) throw new ScopeFailure("duplicate-input-path");
                        if (!ValidHash(entry.ExpectedSha256)) throw new ScopeFailure("invalid-input-sha256");
                        entry.Lease = new Lease(entry.Path);
                        if (!SameHash(entry.ExpectedSha256, entry.Lease.Identity.Sha256)) throw new ScopeFailure("input-hash-mismatch");
                        resolver.Load(entry);
                    }
                    catch (Exception error)
                    {
                        entry.Error = error is ScopeFailure ? error.Message : "input-read-error: " + error.GetType().Name;
                        Problem(entry.Error, entry.Path);
                    }
                }
            }
            catch (Exception error)
            {
                manifestError = error is ScopeFailure ? error.Message : "inputs-read-error: " + error.GetType().Name;
                Problem(manifestError, inputPath);
            }
            using (var writer = new StreamWriter(pending, new UTF8Encoding(false), 65536, leaveOpen: true))
            {
                try
                {
                    unresolved = new Lease(unresolvedPath);
                    unresolvedIdentity = unresolved.Identity;
                    // Accept an optional UTF8 BOM, not silent UTF16/UTF32 transcoding.
                    int first = unresolved.Stream.ReadByte(), second = unresolved.Stream.ReadByte(), third = unresolved.Stream.ReadByte();
                    unresolved.Stream.Position = first == 0xEF && second == 0xBB && third == 0xBF ? 3 : 0;
                    using var reader = new StreamReader(unresolved.Stream, new UTF8Encoding(false, true), false, 65536, leaveOpen: true);
                    string? line;
                    while ((line = reader.ReadLine()) != null)
                    {
                        inputRows++;
                        try
                        {
                            using var doc = JsonDocument.Parse(line);
                            var issue = doc.RootElement;
                            // Duplicate kind keys cannot hide a virtual occurrence by
                            // placing a different value last. Such a row is preserved as
                            // unresolved by Classify's duplicate-key validation.
                            bool virtualRow = issue.ValueKind == JsonValueKind.Object && issue.EnumerateObject()
                                .Any(x => x.Name == "kind" && x.Value.ValueKind == JsonValueKind.String && x.Value.GetString() == "virtual_dispatch");
                            if (!virtualRow)
                            {
                                string kind = NeedText(issue, "kind");
                                UniqueKeys(issue);
                                otherRows++;
                                otherKinds[kind] = otherKinds.GetValueOrDefault(kind) + 1;
                                continue;
                            }
                            virtualIssues++;
                            string? id = Text(Part(issue, "id"));
                            if (id != null && !seenIds.Add(id)) duplicateRawIds++;
                            var row = Classify(issue, inputRows, line, byPath, resolver, basePath, manifestError);
                            writer.WriteLine(JsonSerializer.Serialize(row, Json));
                        }
                        catch (Exception error)
                        {
                            invalidRows++;
                            Problem(error is ScopeFailure ? error.Message : "invalid-jsonl-row: " + error.GetType().Name,
                                unresolvedPath, inputRows);
                        }
                    }
                    readComplete = true;
                }
                catch (Exception error) { Problem("unresolved-read-error: " + error.GetType().Name, unresolvedPath); }
            }
            bool changed = false;
            foreach (var lease in inputs.Select(x => x.Lease).Append(manifest).Append(unresolved).OfType<Lease>())
            {
                try
                {
                    if (lease.Unchanged()) continue;
                    changed = true;
                    Problem("input-changed-during-run", lease.Path);
                }
                catch (Exception error)
                {
                    changed = true;
                    Problem("integrity-recheck-failed: " + error.GetType().Name, lease.Path);
                }
            }
            pending.Position = 0;
            using (var final = new FileStream(Path.Combine(output, "resolutions.jsonl"), FileMode.CreateNew, FileAccess.Write, FileShare.None))
            using (var writer = new StreamWriter(final, new UTF8Encoding(false), 65536, leaveOpen: true))
            using (var reader = new StreamReader(pending, new UTF8Encoding(false, true), true, 65536, leaveOpen: true))
            {
                string? line;
                while ((line = reader.ReadLine()) != null)
                {
                    var row = JsonSerializer.Deserialize<Resolution>(line, Json)!;
                    // Any integrity drift invalidates all positive classifications, including
                    // those that traversed forwarders. No stale fixed rows escape the spool.
                    if (changed) row = row with { Status = "unresolved", Reason = "input-changed-during-run", Target = null, FailureCategory = "integrity-failure" };
                    counts[row.Status]++;
                    if (row.Status == "unresolved")
                    {
                        string category = row.FailureCategory ?? "tool-error";
                        unresolvedCategories[category] = unresolvedCategories.GetValueOrDefault(category) + 1;
                        unresolvedReasons[row.Reason] = unresolvedReasons.GetValueOrDefault(row.Reason) + 1;
                    }
                    writer.WriteLine(JsonSerializer.Serialize(row, Json));
                }
                writer.Flush();
                final.Flush(true);
            }
            bool rowConservation = counts.Values.Sum() == virtualIssues;
            if (!rowConservation) Problem("virtual-row-conservation-failed");
            bool outputComplete = readComplete && rowConservation && invalidRows == 0;
            int exit = problemCount != 0 || counts["unresolved"] != 0 || !outputComplete ? 1 : 0;
            var tool = IdentityOf(typeof(Program).Assembly.Location);
            var references = AppDomain.CurrentDomain.GetAssemblies().Where(x => !x.IsDynamic &&
                !string.IsNullOrEmpty(x.Location) && x != typeof(Program).Assembly)
                .Select(x => x.Location).Distinct(Paths).Order(StringComparer.Ordinal).Select(IdentityOf).ToArray();
            if (tool.Error != null || references.Any(x => x.Error != null)) { Problem("tool-identity-failed"); exit = 1; }
            counts["virtualIssues"] = virtualIssues;
            counts["inputRows"] = inputRows;
            counts["otherRows"] = otherRows;
            counts["invalidRows"] = invalidRows;
            counts["duplicateRawIds"] = duplicateRawIds;
            string outcome = !outputComplete || unresolvedCategories.GetValueOrDefault("tool-error") != 0 ? "failed" :
                problemCount != 0 || unresolvedCategories.GetValueOrDefault("invalid-input") != 0 ||
                unresolvedCategories.GetValueOrDefault("integrity-failure") != 0 ? "invalid-input" :
                counts["unresolved"] != 0 ? "partial-resolution" : "completed";
            WriteJson(Path.Combine(output, "result.json"), new {
                schema = 1, toolName = "dispatch-resolution", command = Environment.GetCommandLineArgs(),
                processPath = Environment.ProcessPath, exit, outcome, counts, otherKinds, readComplete, rowConservation, outputComplete,
                unresolvedCategories, unresolvedReasons,
                identities = new { inputs = inputIdentity, unresolved = unresolvedIdentity, tool, references },
                nativeInputs = inputs.Select(x => x.Receipt()).ToArray(), ignoredInputRoles = otherRoles,
                problems, problemCount, problemsTruncated = problemCount > problems.Count,
                resolutions = IdentityOf(Path.Combine(output, "resolutions.jsonl")),
                gameLaunched = false, deployed = false, productVerification = false,
                scope = "Exact declared-method dispatch only; receivers, return values, lookup results, callbacks, resource reachability and synchronization acceptance are not proven.",
                policy = new { assemblyResolution = "explicit-inputs-only", hashValidation = "leased-stream-and-final-recheck",
                    relativePaths = "relative-to-inputs-manifest-directory", otherIssueHandling = "count-only",
                    rawLineSha256 = "UTF8-decoded-line-reencoded-as-UTF8-excluding-BOM-and-line-terminator",
                    unresolvedExit = 1, netmodules = "unsupported", noGameLaunch = true, noDeployment = true }
            });
            Console.WriteLine(JsonSerializer.Serialize(new { exit, counts, output, productVerification = false }, Json));
            return exit;
        }
        finally
        {
            resolver.Dispose();
            foreach (var entry in inputs) entry.Lease?.Dispose();
            manifest?.Dispose();
            unresolved?.Dispose();
        }
    }
}
