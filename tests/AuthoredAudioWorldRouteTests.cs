using System;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;

internal static class AuthoredAudioWorldRouteTests
{
    private static Assembly product;
    private static int checks, failures;
    // Read from the loaded product. A captured literal silently rots whenever the
    // protocol generation advances and then hides the whole outer routing control.
    private static byte Revision;
    private const BindingFlags Static = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
    private const BindingFlags Fields = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

    // The route SUT is the freshly compiled adapter (this test assembly). There is deliberately no
    // assembly resolver and no Assembly.LoadFrom here: the game plugin and its candidate DLL are
    // never loaded by this fixture, so the unproven Plugin.cctor is never entered.
    private static object Call(string type, string method, params object[] args)
    {
        return product.GetType("EtgMultiplayer." + type, true).GetMethod(method, Static).Invoke(null, args);
    }
    private static byte[] FramePacket(byte kind, ulong sequence, string guid, string name)
    {
        Type type = product.GetType("EtgMultiplayer.AuthoredAudioDeliveryWire+Frame", true);
        object frame = Activator.CreateInstance(type);
        string[] names = { "Kind", "Stream", "Sequence", "CaptureSequence", "OwnerLease", "EmitterLease",
            "OwnerId", "Site", "CreatedMs", "X", "Y", "Z", "Guid", "Name" };
        object[] values = { kind, 7UL, sequence, 11UL, 13UL, 17UL, (ushort)23, (byte)1,
            29U, 1f, 2f, 3f, guid, name };
        for (int i = 0; i < names.Length; i++) type.GetField(names[i], Fields).SetValue(frame, values[i]);
        return (byte[])Call("AuthoredAudioDeliveryWire", "Encode", frame, Revision);
    }
    private static byte[] EventPacket(byte kind, ulong sequence)
    {
        return FramePacket(kind, sequence, "native-owner-guid", "Play_ENM_test_01");
    }
    private static object Policy(byte opcode)
    {
        MethodInfo method = product.GetType("EtgMultiplayer.EtgMultiplayerTransportPolicy", true)
            .GetMethod("TryGet", Static);
        object[] args = { opcode, null };
        if (!(bool)method.Invoke(null, args)) return null;
        return args[1];
    }
    private static string PolicyField(object policy, string field)
    {
        object value = policy.GetType().GetField(field, Fields).GetValue(policy);
        return value == null ? "" : value.ToString();
    }
    private static byte[] Patched(byte[] packet, int offset, byte value)
    {
        byte[] copy = (byte[])packet.Clone();
        copy[offset] = value;
        return copy;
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
        // The SUT is the freshly compiled adapter, i.e. this test assembly. Nothing is loaded from the
        // game install or from a candidate plugin DLL; args are ignored on purpose (no Candidate, no
        // Managed directory, no BepInEx/core), and the revision comes from the adapter's own
        // WireProtocol.Revision that the runner extracted from the real product source.
        product = typeof(AuthoredAudioWorldRouteTests).Assembly;
        Revision = (byte)product.GetType("EtgMultiplayer.WireProtocol", true).GetField("Revision").GetRawConstantValue();
        Check("route-real-product-revision-bound", delegate {
            // The audio wire, its inner validator and the outer completeness entry
            // must all agree with the generation this product actually declares.
            byte[] packet = EventPacket(1, 1);
            return Revision > 0 && packet[7] == Revision && Complete(packet) && Complete(Wrap(packet));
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
                byte[] old = (byte[])packet.Clone(); old[7] = (byte)(Revision - 1);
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
        Check("route-audio-event-row-is-event-reliable-no-nagle", delegate {
            object policy = Policy(0xBF);
            return policy != null && PolicyField(policy, "Lane") == "Event"
                && PolicyField(policy, "Delivery") == "ReliableNoNagle"
                && PolicyField(policy, "Name") == "AuthoredAudioDeliveryWire.Message";
        });
        Check("route-audio-ack-row-is-control-reliable-no-nagle", delegate {
            object policy = Policy(0xC0);
            return policy != null && PolicyField(policy, "Lane") == "Control"
                && PolicyField(policy, "Delivery") == "ReliableNoNagle"
                && PolicyField(policy, "Name") == "AuthoredAudioDeliveryWire.AckMessage";
        });
        Check("route-audio-frames-are-not-loss-tolerant", delegate {
            return !(bool)Call("EtgMultiplayerTransportPolicy", "IsLossTolerant", (byte)0xBF)
                && !(bool)Call("EtgMultiplayerTransportPolicy", "IsLossTolerant", (byte)0xC0);
        });
        Check("route-audio-legacy-live-channel-is-event", delegate {
            return Call("EtgMultiplayerTransportPolicy", "LiveChannelFor", (byte)0xBF).ToString() == "Event"
                && Call("EtgMultiplayerTransportPolicy", "LiveChannelFor", (byte)0xC0).ToString() == "Event";
        });
        Check("route-audio-is-floor-scoped", delegate {
            return (byte)Call("WireProtocol", "ScopeOf", (byte)0xBF) == 2
                && (byte)Call("WireProtocol", "ScopeOf", (byte)0xC0) == 2
                && !(bool)Call("WireProtocol", "IsRunScopedType", (byte)0xBF)
                && !(bool)Call("WireProtocol", "IsRunScopedType", (byte)0xC0);
        });
        Check("route-audio-legal-in-floor-refused-in-run", delegate {
            return (bool)Call("WireProtocol", "IsPayloadLegalInScope", (byte)0xBF, (byte)2)
                && (bool)Call("WireProtocol", "IsPayloadLegalInScope", (byte)0xC0, (byte)2)
                && !(bool)Call("WireProtocol", "IsPayloadLegalInScope", (byte)0xBF, (byte)1)
                && !(bool)Call("WireProtocol", "IsPayloadLegalInScope", (byte)0xC0, (byte)1);
        });
        Check("route-world-envelope-has-unknown-scope", delegate {
            return (byte)Call("WireProtocol", "ScopeOf", (byte)0x0F) == 255
                && !(bool)Call("WireProtocol", "IsKnownScope", (byte)255)
                && (bool)Call("WireProtocol", "IsKnownScope", (byte)2);
        });
        Check("route-foreign-world-opcode-is-not-audio", delegate {
            return (bool)Call("EtgMultiplayerPlugin", "IsWorldPayload", (byte)0x13)
                && (bool)Call("EtgMultiplayerPlugin", "IsWorldPayload", (byte)0xBF)
                && (bool)Call("EtgMultiplayerPlugin", "IsWorldPayload", (byte)0xC0);
        });
        // 0x13 is MsgEnemySpawn: len >= 9 && data[8] > 0 && len >= 9 + data[8], on top of the packet
        // magic and revision. An audio-shaped body under that opcode therefore says nothing about the
        // audio layer, so the two families are checked separately here.
        Check("route-msg-enemy-spawn-complete-family", delegate {
            // The real magic is taken from an already valid packet: a zeroed header fails on magic
            // alone and proves nothing about this family's length rule.
            byte[] spawn = new byte[9 + 4];
            Array.Copy(EventPacket(1, 1), 0, spawn, 0, 4);
            spawn[4] = 0x13; spawn[7] = Revision; spawn[8] = 4;
            // Declared 5 bytes of payload while only 4 are actually carried: must be refused.
            byte[] shortBody = new byte[9 + 4];
            Array.Copy(EventPacket(1, 1), 0, shortBody, 0, 4);
            shortBody[4] = 0x13; shortBody[7] = Revision; shortBody[8] = 5;
            // A zero guid length is not a decodable audio frame either.
            byte[] zeroGuid = EventPacket(1, 1); zeroGuid[64] = 0; zeroGuid[65] = 0;
            return Complete(spawn) && !Complete(shortBody) && !Complete(zeroGuid);
        });
        Check("route-audio-body-valid-but-routed-by-opcode", delegate {
            byte[] body = EventPacket(1, 1);
            if (!(bool)Call("AuthoredAudioDeliveryWire", "Validate", body, Revision)) return false;
            object policy = Policy(0x13);
            if (policy == null) return false;
            string name = PolicyField(policy, "Name");
            return name != "AuthoredAudioDeliveryWire.Message" && name != "AuthoredAudioDeliveryWire.AckMessage";
        });
        Check("route-audio-zero-capture-sequence-refused", delegate {
            byte[] bad = EventPacket(1, 1); Array.Clear(bad, 32, 8);
            return !Complete(bad) && !Complete(Wrap(bad));
        });
        Check("route-audio-zero-owner-lease-refused", delegate {
            byte[] bad = EventPacket(1, 1); Array.Clear(bad, 40, 8);
            return !Complete(bad) && !Complete(Wrap(bad));
        });
        Check("route-audio-zero-emitter-lease-refused", delegate {
            byte[] bad = EventPacket(1, 1); Array.Clear(bad, 48, 8);
            return !Complete(bad) && !Complete(Wrap(bad));
        });
        Check("route-audio-zero-owner-id-decoded-and-complete", delegate {
            // ValidEvent checks the capture sequence, both leases, the site and the text - not the
            // owner id - so a zero owner id is still a decodable, complete audio frame. The leases
            // keep their own negative controls above; this is the positive side of the same field map.
            byte[] zeroOwner = EventPacket(1, 1); Array.Clear(zeroOwner, 56, 2);
            return (bool)Call("AuthoredAudioDeliveryWire", "Validate", zeroOwner, Revision)
                && Complete(zeroOwner) && Complete(Wrap(zeroOwner));
        });
        Check("route-audio-site-out-of-range-refused", delegate {
            return !Complete(Patched(EventPacket(1, 1), 58, 0)) && !Complete(Patched(EventPacket(1, 1), 58, 5));
        });
        Check("route-audio-name-limit-boundary-accepted", delegate {
            byte[] packet = FramePacket(1, 1, "native-owner-guid", new string('n', 256));
            // The wire layout is 80 + (guidLength + nameLength) * 2 with the real guid length, never a
            // guessed constant: this guid is 17 characters, so 16 was simply the wrong expectation.
            return packet != null && packet.Length == 80 + ("native-owner-guid".Length + 256) * 2
                && (bool)Call("AuthoredAudioDeliveryWire", "Validate", packet, Revision)
                && Complete(packet);
        });
        Check("route-audio-name-over-limit-refused", delegate {
            return FramePacket(1, 1, "native-owner-guid", new string('n', 257)) == null;
        });
        Check("route-audio-declared-length-matches-payload", delegate {
            byte[] packet = EventPacket(1, 1);
            return packet.Length == 80 + (packet[64] + packet[66]) * 2;
        });
        Check("route-audio-open-is-header-only", delegate {
            byte[] open = EventPacket(0, 0);
            byte[] bad = new byte[open.Length + 1]; open.CopyTo(bad, 0);
            return open.Length == 32
                && (bool)Call("AuthoredAudioDeliveryWire", "Validate", open, Revision)
                && !(bool)Call("AuthoredAudioDeliveryWire", "Validate", bad, Revision)
                && !Complete(bad);
        });
        Check("route-audio-ack-is-header-only", delegate {
            byte[] ack = EventPacket(2, 0);
            byte[] bad = new byte[ack.Length + 1]; ack.CopyTo(bad, 0);
            return ack.Length == 32
                && (bool)Call("AuthoredAudioDeliveryWire", "Validate", ack, Revision)
                && !(bool)Call("AuthoredAudioDeliveryWire", "Validate", bad, Revision);
        });
        Check("route-fixture-loads-no-game-plugin", delegate {
            foreach (Assembly assembly in AppDomain.CurrentDomain.GetAssemblies())
            {
                if (assembly.IsDynamic || string.IsNullOrEmpty(assembly.Location)) continue;
                string location = assembly.Location;
                if (location.IndexOf("EtgMultiplayerMod", StringComparison.OrdinalIgnoreCase) >= 0) return false;
                if (location.IndexOf("BepInEx", StringComparison.OrdinalIgnoreCase) >= 0) return false;
                if (location.IndexOf("EtG_Data", StringComparison.OrdinalIgnoreCase) >= 0) return false;
            }
            return true;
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
