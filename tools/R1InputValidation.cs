using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using System.Web.Script.Serialization;

public static class R1InputValidation
{
    public sealed class CatalogDocument
    {
        public int schemaVersion;
        public string catalogHash;
        public string evidenceLevel;
        public TestCaseCatalog.CaseEntry[] cases;
        public TestCaseActions.Binding[] bindings;
    }

    private static T Read<T>(string path)
    {
        string text = File.ReadAllText(path).TrimStart('\uFEFF');
        JavaScriptSerializer serializer = new JavaScriptSerializer();
        serializer.MaxJsonLength = 4 * 1024 * 1024;
        object data = serializer.DeserializeObject(text);
        ValidateMembers(data, typeof(T), Path.GetFileName(path));
        return serializer.Deserialize<T>(text);
    }

    private static void ValidateMembers(object data, Type type, string path)
    {
        if (data == null) throw new InvalidDataException(path + ": null value");
        if (type.IsArray)
        {
            object[] array = data as object[];
            if (array == null) throw new InvalidDataException(path + ": expected array");
            for (int i = 0; i < array.Length; i++) ValidateMembers(array[i], type.GetElementType(), path + "[" + i + "]");
            return;
        }
        if (type.IsPrimitive || type == typeof(string))
        {
            bool valid = type == typeof(string) ? data is string
                : type == typeof(bool) ? data is bool
                : type == typeof(int) ? data is int
                : (data is int || data is long || data is decimal || data is double);
            if (!valid) throw new InvalidDataException(path + ": expected " + type.Name);
            return;
        }
        Dictionary<string, object> members = data as Dictionary<string, object>;
        if (members == null) throw new InvalidDataException(path + ": expected object");
        foreach (KeyValuePair<string, object> pair in members)
        {
            FieldInfo field = type.GetField(pair.Key, BindingFlags.Public | BindingFlags.Instance);
            if (field == null) throw new InvalidDataException(path + ": unknown field " + pair.Key);
            ValidateMembers(pair.Value, field.FieldType, path + "." + pair.Key);
        }
    }

    public static R1FaultPlan Fault(string path)
    {
        R1FaultPlan plan = Read<R1FaultPlan>(path);
        plan.Validate();
        return plan;
    }

    public static R1WorkloadPlan Workload(string path)
    {
        R1WorkloadPlan plan = Read<R1WorkloadPlan>(path);
        plan.Validate();
        return plan;
    }

    public static TestDungeonAssets.Room Room(string path)
    {
        TestDungeonAssets.Room room = Read<TestDungeonAssets.Room>(path);
        TestDungeonAssets.Validate(room);
        return room;
    }

    public static string[] Rooms(string directory)
    {
        directory = Path.GetFullPath(directory);
        TestDungeonAssets.Manifest manifest = Read<TestDungeonAssets.Manifest>(Path.Combine(directory, "rooms.manifest.json"));
        if (manifest.schemaVersion != 1 || manifest.rooms == null || manifest.rooms.Length != 12)
            throw new InvalidDataException("rooms.manifest.json: expected 12 resources (Hub, group, T01..T10)");
        HashSet<string> ids = new HashSet<string>(StringComparer.Ordinal);
        HashSet<string> paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        List<string> rows = new List<string>();
        foreach (TestDungeonAssets.Asset entry in manifest.rooms)
        {
            if (entry == null || string.IsNullOrEmpty(entry.file)) throw new InvalidDataException("Missing room manifest entry");
            string path = Path.GetFullPath(Path.Combine(directory, entry.file));
            if (!path.StartsWith(directory + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Room resource escapes asset directory: " + entry.file);
            if (!ids.Add(entry.id) || !paths.Add(path)) throw new InvalidDataException("Duplicate room id/path: " + entry.id);
            string actual = R1PacketFacts.Hash(File.ReadAllBytes(path));
            if (actual != entry.sha256)
                throw new InvalidDataException("Room SHA256 mismatch: " + entry.id + " expected=" + entry.sha256 + " actual=" + actual);
            TestDungeonAssets.Room room = Room(path);
            if (room.id != entry.id) throw new InvalidDataException("Room id mismatch: " + entry.id);
            rows.Add(room.id + "\t" + room.width + "x" + room.height + "\t" + actual);
        }
        foreach (string id in new[] { "T00HUB", "GROUP", "T01", "T02", "T03", "T04", "T05", "T06", "T07", "T08", "T09" })
            if (!ids.Contains(id)) throw new InvalidDataException("Missing required room " + id);
        TestFlowTopology.ValidateShape(Read<TestFlowTopology.Document>(Path.Combine(directory, "flow.json")));
        rows.Sort(StringComparer.Ordinal);
        return rows.ToArray();
    }

    public static string CatalogJson()
    {
        JavaScriptSerializer serializer = new JavaScriptSerializer();
        return serializer.Serialize(new CatalogDocument { schemaVersion = 2, catalogHash = TestCaseCatalog.Hash(),
            evidenceLevel = "contracts-not-live-results", cases = TestCaseCatalog.All().ToArray(),
            bindings = TestCaseActions.All().ToArray() });
    }

    public static void ValidateCatalog(string path)
    {
        CatalogDocument document = Read<CatalogDocument>(path);
        if (document.schemaVersion != 2 || document.catalogHash != TestCaseCatalog.Hash()
            || document.evidenceLevel != "contracts-not-live-results" || document.cases == null || document.bindings == null)
            throw new InvalidDataException("Case catalog header/hash differs from compiled contracts");
        List<TestCaseCatalog.CaseEntry> expected = TestCaseCatalog.All();
        if (document.cases.Length != expected.Count)
            throw new InvalidDataException("Case catalog entry count differs from compiled contracts");
        for (int i = 0; i < expected.Count; i++)
            if (document.cases[i].ToTsv() != expected[i].ToTsv())
                throw new InvalidDataException("Case catalog entry differs from compiled contract: " + expected[i].CaseId);
        List<TestCaseActions.Binding> bindings = TestCaseActions.All();
        if (document.bindings.Length != bindings.Count)
            throw new InvalidDataException("Case action binding count differs from compiled contracts");
        for (int i = 0; i < bindings.Count; i++)
            if (document.bindings[i].Fingerprint() != bindings[i].Fingerprint())
                throw new InvalidDataException("Case action binding differs: " + bindings[i].CaseId);
    }

    public static string[] Authoring(string testsDirectory, string sourceList, string fixture, string[] dependencies)
    {
        testsDirectory = Path.GetFullPath(testsDirectory);
        List<string> sources = new List<string>();
        foreach (string line in File.ReadAllLines(sourceList))
        {
            if (line.Length == 0 || line.StartsWith("#", StringComparison.Ordinal)) continue;
            string path = Path.GetFullPath(Path.Combine(testsDirectory, line));
            if (!path.StartsWith(testsDirectory + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)
                || !File.Exists(path))
                throw new InvalidDataException("Missing/outside compiled fixture source: " + line);
            if (sources.Contains(line)) throw new InvalidDataException("Duplicate fixture source: " + line);
            sources.Add(line);
        }
        List<TestCaseCatalog.CaseEntry> catalog = TestCaseCatalog.All();
        List<TestCaseActions.Binding> bindings = TestCaseActions.All();
        TestCaseActions.Validate(catalog, bindings, sources);
        HashSet<string> rooms = new HashSet<string>(StringComparer.Ordinal);
        HashSet<string> anchors = new HashSet<string>(StringComparer.Ordinal);
        string assets = Path.Combine(testsDirectory, "assets/test-dungeon");
        foreach (TestDungeonAssets.Asset asset in Read<TestDungeonAssets.Manifest>(Path.Combine(assets, "rooms.manifest.json")).rooms)
        {
            TestDungeonAssets.Room room = Room(Path.Combine(assets, asset.file));
            rooms.Add(room.id);
            foreach (TestDungeonAssets.Anchor anchor in room.anchors) anchors.Add(room.id + "/" + anchor.name);
        }
        foreach (TestCaseCatalog.CaseEntry entry in catalog)
        {
            if (!rooms.Contains(entry.RoomId)) throw new InvalidDataException(entry.CaseId + ": unknown room " + entry.RoomId);
            foreach (string anchor in entry.RequiredAnchors)
                if (!anchors.Contains(anchor)) throw new InvalidDataException(entry.CaseId + ": unknown required anchor " + anchor);
        }
        // Reflection-only inspection executes no Unity constructors or game
        // code. Missing method/source registration is rejected before launch.
        ResolveEventHandler resolver = delegate(object sender, ResolveEventArgs args)
        {
            AssemblyName name = new AssemblyName(args.Name);
            foreach (Assembly assembly in AppDomain.CurrentDomain.ReflectionOnlyGetAssemblies())
                if (assembly.FullName == args.Name) return assembly;
            foreach (string path in dependencies)
                if (string.Equals(Path.GetFileNameWithoutExtension(path), name.Name, StringComparison.OrdinalIgnoreCase))
                    return Assembly.ReflectionOnlyLoadFrom(path);
            return Assembly.ReflectionOnlyLoad(args.Name);
        };
        AppDomain.CurrentDomain.ReflectionOnlyAssemblyResolve += resolver;
        List<string> rows = new List<string> { "caseId\tsuite\timplemented\tsource\tcompiledMethod" };
        try
        {
            Type owner = Assembly.ReflectionOnlyLoadFrom(fixture).GetType("FourPlayerScenario", true);
            foreach (TestCaseActions.Binding binding in bindings)
            {
                binding.ValidateMethods(owner);
                MethodInfo method = binding.Resolve(owner);
                TestCaseCatalog.CaseEntry entry = TestCaseCatalog.ById(binding.CaseId);
                rows.Add(binding.CaseId + "\t" + entry.Suite + "\t" + entry.Implemented + "\t"
                    + binding.SourceFile + "\t" + method.Name + "(" + binding.Signature() + ")");
            }
        }
        finally { AppDomain.CurrentDomain.ReflectionOnlyAssemblyResolve -= resolver; }
        return rows.ToArray();
    }
}
