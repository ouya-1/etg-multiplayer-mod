using System;
using System.IO;
using System.Reflection;

internal static class MotionRegressionRuntime
{
    public static int Main(string[] arguments)
    {
        string[] roots = new string[] { Path.GetDirectoryName(arguments[0]), arguments[1],
            Path.Combine(arguments[2], "EtG_Data", "Managed"), Path.Combine(arguments[2], "BepInEx", "core") };
        AppDomain.CurrentDomain.AssemblyResolve += delegate(object sender, ResolveEventArgs request)
        {
            string file = new AssemblyName(request.Name).Name + ".dll";
            foreach (string root in roots)
            {
                string path = Path.Combine(root, file);
                if (File.Exists(path)) return Assembly.LoadFrom(path);
            }
            return null;
        };
        Assembly tests = Assembly.LoadFrom(arguments[0]);
        return (int)tests.EntryPoint.Invoke(null, new object[] { new string[] { arguments[3] } });
    }
}
