using System;
using System.IO;
using System.Linq;
using System.Reflection;

public static class BashelliskDeathLeaseApiTests
{
    public static int Main(string[] args)
    {
        try
        {
            string managed = Path.GetFullPath(args[0]);
            AppDomain.CurrentDomain.AssemblyResolve += delegate(object sender, ResolveEventArgs requested) {
                string path = Path.Combine(managed, new AssemblyName(requested.Name).Name + ".dll");
                return File.Exists(path) ? Assembly.LoadFrom(path) : null;
            };
            Assembly game = Assembly.LoadFrom(Path.Combine(managed, "Assembly-CSharp.dll"));
            var contracts = new[] {
                new[] { "SpawnManager", "SpawnVFX", "UnityEngine.GameObject,UnityEngine.Vector3,UnityEngine.Quaternion,System.Boolean", "UnityEngine.GameObject", "prefab,position,rotation,ignoresPools" },
                new[] { "SpawnManager", "SpawnVFX", "UnityEngine.GameObject,UnityEngine.Vector3,UnityEngine.Quaternion", "UnityEngine.GameObject", "prefab,position,rotation" },
                new[] { "SpawnManager", "SpawnVFX", "UnityEngine.GameObject,System.Boolean", "UnityEngine.GameObject", "prefab,ignoresPools" },
                new[] { "SpawnManager", "Despawn", "UnityEngine.GameObject", "System.Boolean", "instance" },
                new[] { "SpawnManager", "Despawn", "UnityEngine.GameObject,PathologicalGames.PrefabPool", "System.Boolean", "instance,prefabPool" },
                new[] { "PathologicalGames.PrefabPool", "DespawnInstance", "UnityEngine.Transform,System.Boolean", "System.Boolean", "xform,sendEventMessage" },
                new[] { "PathologicalGames.PrefabPool", "SpawnInstance", "UnityEngine.Vector3,UnityEngine.Quaternion", "UnityEngine.Transform", "pos,rot" }
            };
            int checks = 0;
            foreach (string[] contract in contracts)
            {
                Type type = game.GetType(contract[0], true);
                var methods = type.GetMethods(BindingFlags.Public | BindingFlags.NonPublic
                    | BindingFlags.Static | BindingFlags.Instance);
                var matches = methods.Where(m => m.Name == contract[1] &&
                    string.Join(",", m.GetParameters().Select(p => p.ParameterType.FullName).ToArray()) == contract[2]).ToArray();
                if (matches.Length != 1 || matches[0].ReturnType.FullName != contract[3]
                    || string.Join(",", matches[0].GetParameters().Select(p => p.Name).ToArray()) != contract[4]
                    || matches[0].IsStatic != (contract[0] == "SpawnManager"))
                    throw new InvalidOperationException("Native lease API mismatch: " + string.Join(" ", contract));
                Console.WriteLine("API " + contract[0] + "." + contract[1] + "(" + contract[2] + ")");
                checks++;
            }
            // Record assemblies actually consulted by reflection, not guessed dependencies.
            foreach (Assembly loaded in AppDomain.CurrentDomain.GetAssemblies().OrderBy(a => a.FullName))
                if (!loaded.IsDynamic && loaded.Location.StartsWith(managed + Path.DirectorySeparatorChar,
                    StringComparison.OrdinalIgnoreCase))
                    Console.WriteLine("ASSEMBLY " + loaded.Location);
            Console.WriteLine("BASHELLISK-LEASE-API checks=" + checks + " failures=0");
            return 0;
        }
        catch (Exception error) { Console.WriteLine("FAIL " + error); return 1; }
    }
}
