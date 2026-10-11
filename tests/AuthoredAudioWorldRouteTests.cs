using System;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;

internal static class AuthoredAudioWorldRouteTests
{
    private static Assembly product;
    private static string[] directories;
    private static int checks, failures;
    private const byte Revision = 127;
    private const BindingFlags Static = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
    private const BindingFlags Fields = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

    private static Assembly Resolve(object sender, ResolveEventArgs args)
    {
        string name = new AssemblyName(args.Name).Name;
        if (name.EndsWith(".resources", StringComparison.OrdinalIgnoreCase)) return null;
        foreach (string directory in directories)
        {
            string path = Path.Combine(directory, name + ".dll");
            if (File.Exists(path)) return Assembly.LoadFrom(path);
        }
        return null;
    }
    private static object Call(string type, string method, params object[] args)
    {
        return product.GetType("EtgMultiplayer." + type, true).GetMethod(method, Static).Invoke(null, args);
    }
    private static byte[] EventPacket(byte kind, ulong sequence)
    {
        Type type = product.GetType("EtgMultiplayer.AuthoredAudioDeliveryWire+Frame", true);
        object frame = Activator.CreateInstance(type);
        string[] names = { "Kind", "Stream", "Sequence", "CaptureSequence", "OwnerLease", "EmitterLease",
            "OwnerId", "Site", "CreatedMs", "X", "Y", "Z", "Guid", "Name" };
        object[] values = { kind, 7UL, sequence, 11UL, 13UL, 17UL, (ushort)23, (byte)1,
            29U, 1f, 2f, 3f, "native-owner-guid", "Play_ENM_test_01" };
        for (int i = 0; i < names.Length; i++) type.GetField(names[i], Fields).SetValue(frame, values[i]);
        return (byte[])Call("AuthoredAudioDeliveryWire", "Encode", frame, Revision);
    }
    private static byte[] Wrap(byte[] packet)
    {
        return (byte[])Call("EnvelopeCodec", "Write", packet, (byte)2, (ushort)3, 5U,
            new Guid("59ec9944-393e-40b7-932d-3e4185c27c80"), 19U);
    }
    private static bool Complete(byte[] packet)
    { return (bool)Call("EtgMultiplayerPlugin", "IsCompletePacket", packet); }
    private static void Check(string name, Func<bool> test)
    {
        checks++;
        try
        {
            if (test()) { Console.WriteLine("PASS " + name); return; }
            Console.WriteLine("FAIL " + name + " assertion");
        }
        catch (Exception e)
        {
            while (e is TargetInvocationException && e.InnerException != null) e = e.InnerException;
            Console.WriteLine("FAIL " + name + " " + e.GetType().Name + ": " + e.Message);
        }
        failures++;
    }
    private static string Digest(string path)
    {
        using (SHA256 hash = SHA256.Create())
        using (FileStream stream = File.OpenRead(path))
            return BitConverter.ToString(hash.ComputeHash(stream)).Replace("-", "");
    }
    public static int Main(string[] args)
    {
        directories = new[] { Path.GetDirectoryName(args[0]), args[1], args[2] };
        AppDomain.CurrentDomain.AssemblyResolve += Resolve;
        product = Assembly.LoadFrom(args[0]);
        Check("route-real-product-revision-127", delegate {
            return (byte)product.GetType("EtgMultiplayer.WireProtocol").GetField("Revision").GetRawConstantValue() == Revision;
        });
        string[] names = { "open", "event", "open-ack", "event-ack", "position", "end" };
        byte[] kinds = { 0, 1, 2, 2, 3, 4 };
        for (int i = 0; i < names.Length; i++)
        {
            byte[] packet = EventPacket(kinds[i], i == 0 || i == 2 ? 0UL : 1UL);
            string name = names[i];
            Check("route-" + name + "-real-encode", delegate { return packet != null; });
            Check("route-" + name + "-world-allowlist", delegate {
                return (bool)Call("EtgMultiplayerPlugin", "IsWorldPayload", packet[4]);
            });
            Check("route-" + name + "-floor-scope", delegate {
                return (byte)Call("WireProtocol", "ScopeOf", packet[4]) == 2;
            });
            Check("route-" + name + "-inner-complete", delegate { return Complete(packet); });
            Check("route-" + name + "-envelope-complete", delegate {
                return (bool)Call("EtgMultiplayerPlugin", "IsCompleteWorldEnvelope", Wrap(packet));
            });
            Check("route-" + name + "-outer-entry-complete", delegate { return Complete(Wrap(packet)); });
            Check("route-" + name + "-old-revision-refused", delegate {
                byte[] old = (byte[])packet.Clone(); old[7] = 126;
                return !Complete(old) && !Complete(Wrap(old));
            });
            Check("route-" + name + "-reserved-refused", delegate {
                byte[] bad = (byte[])packet.Clone(); bad[9] = 1;
                return !Complete(bad) && !Complete(Wrap(bad));
            });
            Check("route-" + name + "-outer-reserved-refused", delegate {
                byte[] bad = Wrap(packet); bad[34] = 1; return !Complete(bad);
            });
            Check("route-" + name + "-outer-truncated-refused", delegate {
                byte[] full = Wrap(packet), bad = new byte[full.Length - 1];
                Array.Copy(full, bad, bad.Length); return !Complete(bad);
            });
            if (i >= 4) {
                Check("route-" + name + "-zero-sequence-refused", delegate {
                    byte[] bad = (byte[])packet.Clone(); Array.Clear(bad, 24, 8);
                    return !Complete(bad) && !Complete(Wrap(bad));
                });
                Check("route-" + name + "-nonfinite-position-refused", delegate {
                    byte[] bad = (byte[])packet.Clone(); BitConverter.GetBytes(float.NaN).CopyTo(bad, 68);
                    return !Complete(bad) && !Complete(Wrap(bad));
                });
                Check("route-" + name + "-trailing-byte-refused", delegate {
                    byte[] bad = new byte[packet.Length + 1]; packet.CopyTo(bad, 0);
                    return !Complete(bad) && !Complete(Wrap(bad));
                });
            }
        }
        Check("route-unknown-kind-refused", delegate {
            byte[] bad = EventPacket(1, 1); bad[8] = 5;
            return !Complete(bad) && !Complete(Wrap(bad));
        });
        Check("route-unknown-opcode-refused", delegate {
            byte[] bad = EventPacket(0, 0); bad[4] = 0xFF;
            return !(bool)Call("EtgMultiplayerPlugin", "IsWorldPayload", bad[4])
                && !Complete(bad) && !Complete(Wrap(bad));
        });
        foreach (Assembly assembly in AppDomain.CurrentDomain.GetAssemblies())
        {
            if (assembly.IsDynamic || string.IsNullOrEmpty(assembly.Location)) continue;
            Console.WriteLine("ASSEMBLY " + Digest(assembly.Location) + " " + assembly.Location);
        }
        Console.WriteLine("SUMMARY checks=" + checks + " failures=" + failures + " nativeUnityExecution=false");
        return failures == 0 ? 0 : 1;
    }
}
