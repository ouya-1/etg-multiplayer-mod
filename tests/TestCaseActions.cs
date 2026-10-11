using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;

// One registration owns the source, method, arguments and execution order.
// Both the offline preflight and the Unity executor consume this table.
public static class TestCaseActions
{
    public sealed class Binding
    {
        public string CaseId;
        public string SourceFile;
        public string Method;
        public string PrepareMethod = "";
        public string ObserveMethod = "";
        public string ArgumentKind = "none";
        public string[] Mechanisms = new string[0];
        public bool BooleanValue;

        public string Signature()
        {
            return ArgumentKind == "mechanisms" ? "System.String[]"
                : ArgumentKind == "boolean" ? "System.Boolean" : "";
        }

        public MethodInfo Resolve(Type owner)
        {
            return ResolveMethod(owner, Method, Signature());
        }

        private MethodInfo ResolveMethod(Type owner, string name, string expectedSignature)
        {
            foreach (MethodInfo method in owner.GetMethods(BindingFlags.Instance | BindingFlags.NonPublic))
            {
                if (method.Name != name) continue;
                ParameterInfo[] parameters = method.GetParameters();
                string signature = parameters.Length == 0 ? ""
                    : parameters.Length == 1 ? parameters[0].ParameterType.FullName : "<unsupported>";
                if (signature != expectedSignature) continue;
                if (method.ReturnType.FullName != "System.Collections.IEnumerator")
                    throw new InvalidDataException(CaseId + ": action must return IEnumerator: " + name);
                return method;
            }
            throw new InvalidDataException(CaseId + ": compiled action is missing: " + name + "(" + expectedSignature + ")");
        }

        public void ValidateMethods(Type owner)
        {
            Resolve(owner);
            if (!string.IsNullOrEmpty(PrepareMethod)) ResolveMethod(owner, PrepareMethod, "");
            if (!string.IsNullOrEmpty(ObserveMethod)) ResolveMethod(owner, ObserveMethod, "");
        }

        public IEnumerator Prepare(object owner)
        {
            return string.IsNullOrEmpty(PrepareMethod) ? null
                : (IEnumerator)ResolveMethod(owner.GetType(), PrepareMethod, "").Invoke(owner, null);
        }

        public IEnumerator Observe(object owner)
        {
            return string.IsNullOrEmpty(ObserveMethod) ? null
                : (IEnumerator)ResolveMethod(owner.GetType(), ObserveMethod, "").Invoke(owner, null);
        }

        public IEnumerator Invoke(object owner)
        {
            object[] arguments = ArgumentKind == "mechanisms" ? new object[] { Mechanisms }
                : ArgumentKind == "boolean" ? new object[] { BooleanValue } : new object[0];
            return (IEnumerator)Resolve(owner.GetType()).Invoke(owner, arguments);
        }

        public string Fingerprint()
        {
            return CaseId + "\t" + SourceFile + "\t" + Method + "\t" + ArgumentKind
                + "\t" + string.Join(",", Mechanisms) + "\t" + BooleanValue + "\t" + PrepareMethod + "\t" + ObserveMethod;
        }
    }

    public static Binding ById(string id)
    {
        return All().Find(delegate(Binding binding) { return binding.CaseId == id; });
    }

    public static List<Binding> All()
    {
        List<Binding> result = new List<Binding>();
        Add(result, "HUB-01", "TestDungeonCases.cs", "RunHubDoorCase");
        Add(result, "FIXTURE-01", "TestDungeonFacilityCases.cs", "RunBodyOracleSelfTest");
        Add(result, "T01-01", "TestDungeonPlayerWeaponCases.cs", "RunPlayerPoseCase");
        Add(result, "T01-02", "TestDungeonPlayerWeaponCases.cs", "RunPlayerRollCase");
        string[][] mechanisms = {
            new[] { "single", "volley", "shotgun" }, new[] { "charge" }, new[] { "beam" },
            new[] { "bounce", "homing", "piercing" }, new[] { "explosive" },
            new[] { "fire", "poison", "ice", "electric" }, new[] { "melee", "parry" },
            new[] { "thrown" }, new[] { "transform" }, new[] { "multipart" }
        };
        for (int i = 0; i < mechanisms.Length; i++)
        {
            Binding binding = Add(result, "T02-" + (i + 1).ToString("D2"),
                "TestDungeonPlayerWeaponCases.cs", "RunWeaponSequence");
            binding.ArgumentKind = "mechanisms";
            binding.Mechanisms = mechanisms[i];
        }
        Add(result, "T03-01", "TestDungeonMechanicCases.cs", "RunProjectileBurstCase");
        Add(result, "T03-02", "TestDungeonMechanicCases.cs", "RunDeadOwnerCase");
        Add(result, "T04-01", "TestDungeonCases.cs", "RunEnemyRoomCase");
        Add(result, "T05-01", "TestDungeonMechanicCases.cs", "RunT05CoinRewardCase");
        Add(result, "T05-02", "TestDungeonMechanicCases.cs", "RunT05SpendAndReplayCase");
        Add(result, "T05-03", "TestDungeonEffectsCases.cs", "RunEquipmentCase");
        Add(result, "T05-04", "TestDungeonMechanicCases.cs", "RunClientNativeMintCase");
        Add(result, "T06-01", "TestDungeonEffectsCases.cs", "RunGoopCase");
        Add(result, "T06-02", "TestDungeonEffectsCases.cs", "RunRoomObjectCase");
        Add(result, "T06-03", "TestDungeonEffectsCases.cs", "RunBlankEventsCase");
        Add(result, "T10-01", "TestDungeonEffectsCases.cs", "RunMiniRewardRoomCase");
        Binding rescue = Add(result, "T07-01", "TestDungeonMechanicCases.cs", "RunDownRescueCase");
        rescue.ArgumentKind = "boolean";
        Binding cancel = Add(result, "T07-02", "TestDungeonMechanicCases.cs", "RunDownRescueCase");
        cancel.ArgumentKind = "boolean";
        cancel.BooleanValue = true;
        Add(result, "T08-01", "TestDungeonEffectsCases.cs", "RunReconnectStateCase");
        Add(result, "T09-01", "TestDungeonWorkloadCases.cs", "RunWorkloadCase");
        Add(result, "T09-02", "TestDungeonWorkloadCases.cs", "RunWorkloadCase");
        Add(result, "HUB-02", "TestDungeonCases.cs", "RunElevatorCase");
        // T08-04 opens a fresh run for the next case (the late joiner is a new process that has to
        // attach to the running session), so it is bound last: the catalog requires every case
        // before the last one to be SameRoomReset.
        Binding lateJoin = Add(result, "T08-04", "TestDungeonMechanicCases.cs", "RunLateJoinCase");
        lateJoin.PrepareMethod = "PrepareLateJoinMarker";
        return result;
    }

    private static Binding Add(List<Binding> entries, string id, string source, string method)
    {
        Binding binding = new Binding { CaseId = id, SourceFile = source, Method = method };
        entries.Add(binding);
        return binding;
    }

    public static void Validate(IList<TestCaseCatalog.CaseEntry> catalog, IList<Binding> bindings,
        IEnumerable<string> compiledSources)
    {
        HashSet<string> sources = new HashSet<string>(compiledSources, StringComparer.OrdinalIgnoreCase);
        HashSet<string> bound = new HashSet<string>(StringComparer.Ordinal);
        HashSet<string> ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (TestCaseCatalog.CaseEntry entry in catalog)
        {
            if (entry == null || string.IsNullOrEmpty(entry.CaseId) || !ids.Add(entry.CaseId))
                throw new InvalidDataException("Duplicate or missing caseId");
            TestCaseCatalog.ValidateContract(entry);
        }
        foreach (Binding binding in bindings)
        {
            if (!ids.Contains(binding.CaseId) || !bound.Add(binding.CaseId))
                throw new InvalidDataException("Unknown/duplicate action registration: " + binding.CaseId);
            if (string.IsNullOrEmpty(binding.SourceFile) || Path.IsPathRooted(binding.SourceFile)
                || binding.SourceFile.Contains("..") || !sources.Contains(binding.SourceFile))
                throw new InvalidDataException(binding.CaseId + ": source not in r1-fixture-sources.txt: " + binding.SourceFile);
            if (string.IsNullOrEmpty(binding.Method)
                || (binding.ArgumentKind != "none" && binding.ArgumentKind != "mechanisms" && binding.ArgumentKind != "boolean")
                || binding.Mechanisms == null || (binding.ArgumentKind == "mechanisms" && binding.Mechanisms.Length == 0))
                throw new InvalidDataException(binding.CaseId + ": invalid action method/arguments");
        }
        foreach (TestCaseCatalog.CaseEntry entry in catalog)
            if (entry.Implemented && !bound.Contains(entry.CaseId))
                throw new InvalidDataException(entry.CaseId + ": implemented contract has no action registration");
    }
}
