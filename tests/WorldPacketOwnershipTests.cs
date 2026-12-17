using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;
using Mono.Cecil;
using Mono.Cecil.Cil;

public static class WorldPacketOwnershipTests
{
    private const BindingFlags Members = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
    private const int EnvelopeSize = 36, Prefix = 11;
    private static readonly Guid Session = new Guid("12345678-1111-4444-aaaa-0123456789ab");
    private static readonly List<byte[]> References = new List<byte[]>();
    private static readonly List<byte[]> Snapshots = new List<byte[]>();
    private static Type plugin;
    private static Assembly product;
    private static object peerHandle;
    private static byte revision;
    private static bool throwOnSend;
    private static Action<byte[]> duringReceive;
    private static int checks;

    private static void Check(bool passed, string label)
    {
        if (!passed) throw new InvalidOperationException(label);
        checks++;
    }

    public static bool ObserveReceive(byte[] packet)
    {
        References.Add(packet);
        Snapshots.Add((byte[])packet.Clone());
        if (duringReceive != null) duringReceive(packet);
        return packet[4] != 0x7D;
    }

    public static void ObserveSend(byte[] envelope)
    {
        References.Add(envelope);
        Snapshots.Add(envelope.Skip(EnvelopeSize).ToArray());
    }

    public static int ObserveDirectedSend(byte[] envelope)
    {
        ObserveSend(envelope);
        if (throwOnSend) throw new IOException("fixture send failure");
        return 4;
    }

    private static MethodDefinition Method(TypeDefinition type, string name)
    {
        return type.Methods.Single(method => method.Name == name);
    }

    private static void ReplaceBody(MethodDefinition method, params Instruction[] instructions)
    {
        method.Body = new Mono.Cecil.Cil.MethodBody(method);
        foreach (Instruction instruction in instructions) method.Body.Instructions.Add(instruction);
        method.Body.Instructions.Add(Instruction.Create(OpCodes.Ret));
    }

    private static Assembly Instrument(string dll, string gameRoot)
    {
        using (DefaultAssemblyResolver resolver = new DefaultAssemblyResolver())
        {
            resolver.AddSearchDirectory(Path.Combine(gameRoot, "EtG_Data", "Managed"));
            resolver.AddSearchDirectory(Path.Combine(gameRoot, "BepInEx", "core"));
            using (ModuleDefinition module = ModuleDefinition.ReadModule(dll, new ReaderParameters { AssemblyResolver = resolver }))
            using (MemoryStream stream = new MemoryStream())
            {
                StubNativeEffects(module);
                module.Write(stream);
                stream.Position = 0;
                return AssemblyLoadContext.Default.LoadFromStream(stream);
            }
        }
    }

    private static void StubNativeEffects(ModuleDefinition module)
    {
        TypeDefinition type = module.GetType("EtgMultiplayer.EtgMultiplayerPlugin");
        MethodReference receive = module.ImportReference(typeof(WorldPacketOwnershipTests).GetMethod("ObserveReceive"));
        foreach (string method in new[] { "HandleWorldPacket", "HandleClientWorldPacket" })
        {
            ILProcessor body = Method(type, method).Body.GetILProcessor();
            Instruction entry = body.Body.Instructions[0];
            body.InsertBefore(entry, Instruction.Create(OpCodes.Ldarg_1));
            body.InsertBefore(entry, Instruction.Create(OpCodes.Call, receive));
            body.InsertBefore(entry, Instruction.Create(OpCodes.Brfalse, entry));
            body.InsertBefore(entry, Instruction.Create(OpCodes.Ret));
        }
        foreach (string method in new[] { ".cctor", "NotePeerDatagramDecoded", "TraceFloorTransitionPacket",
            "CaptureGunSoulWorldRetirements", "TickGunSoulOnlineRecovery", "RememberGunSoulWorldPlan" })
            ReplaceBody(Method(type, method));
        foreach (string method in new[] { "EnvironmentRequestAnswersWithoutWork", "TryCoalesceWorldBroadcast" })
            ReplaceBody(Method(type, method), Instruction.Create(OpCodes.Ldc_I4_0));
        foreach (string method in new[] { "FinishGunSoulReset", "CommitCoopRevival" })
            ReplaceBody(Method(type, method), Instruction.Create(OpCodes.Ldc_I4_1));
        ReplaceBody(Method(type, "LocalOriginBinding"), Instruction.Create(OpCodes.Ldc_I4, 19));
        ReplaceBody(Method(type, "BroadcastPacket"), Instruction.Create(OpCodes.Ldarg_1), Instruction.Create(OpCodes.Call,
            module.ImportReference(typeof(WorldPacketOwnershipTests).GetMethod("ObserveSend"))));
        ReplaceBody(Method(type, "TrySendTo"), Instruction.Create(OpCodes.Ldarg_1), Instruction.Create(OpCodes.Call,
            module.ImportReference(typeof(WorldPacketOwnershipTests).GetMethod("ObserveDirectedSend"))));
        foreach (string method in new[] { "TickGunSoulReset", "HandleEnvironmentRequest", "DeferEnvironmentReplay",
            "HandleNpcPersonalVariantRequest" })
            foreach (Instruction instruction in Method(type, method).Body.Instructions)
            {
                MethodReference call = instruction.Operand as MethodReference;
                if (call == null || call.FullName != "System.Single UnityEngine.Time::get_unscaledTime()") continue;
                instruction.OpCode = OpCodes.Ldc_R4;
                instruction.Operand = 1f;
            }
    }

    private static object Read(object value, string name)
    {
        Type type = value.GetType();
        FieldInfo field = type.GetField(name, Members);
        if (field != null) return field.GetValue(value);
        PropertyInfo property = type.GetProperty(name, Members);
        if (property == null || !property.CanRead) throw new MissingMemberException(type.FullName, name);
        return property.GetValue(value, null);
    }

    // Test-only seam: locate the single instance by type, independent of the plugin's field name.
    private static FieldInfo SessionCoreField(Type type)
    {
        Type core = type.Assembly.GetType("EtgMultiplayer.SessionAuthorityCore", true);
        FieldInfo[] owners = Array.FindAll(type.GetFields(BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public),
            delegate(FieldInfo candidate) { return candidate.FieldType == core; });
        if (owners.Length != 1) throw new InvalidOperationException("Expected one SessionAuthorityCore, found " + owners.Length);
        return owners[0];
    }

    private static void InitializeSessionCore(object instance)
    {
        // NewReceiver bypasses both the constructor and the readonly field initializer.
        if (plugin.GetProperty("sessionStarted", Members) == null) return;
        FieldInfo owner = SessionCoreField(plugin);
        owner.SetValue(instance, Activator.CreateInstance(owner.FieldType, true));
    }

    private static void Set(object target, string name, object value)
    {
        Type type = target.GetType();
        FieldInfo field = type.GetField(name, Members);
        if (field == null)
        {
            if (type != plugin) throw new MissingFieldException(type.FullName, name);
            PropertyInfo alias = type.GetProperty(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            if (alias == null || !alias.CanRead) throw new MissingMemberException(type.FullName, name);
            FieldInfo owner = SessionCoreField(type);
            target = owner.GetValue(target);
            if (target == null) throw new InvalidOperationException("SessionAuthorityCore is not initialized");
            field = owner.FieldType.GetField(name, BindingFlags.Instance | BindingFlags.NonPublic);
            if (field == null || field.FieldType != alias.PropertyType) throw new MissingFieldException(owner.FieldType.FullName, name);
        }
        field.SetValue(target, value);
    }
    private static object Call(object value, string name, params object[] args)
    {
        return value.GetType().GetMethod(name, Members).Invoke(value, args);
    }

    private static object NewReceiver(bool client)
    {
        object instance = RuntimeHelpers.GetUninitializedObject(plugin);
        InitializeSessionCore(instance);
        var gate = plugin.GetField("clientRecoveryGate", Members);
        gate.SetValue(instance, Activator.CreateInstance(gate.FieldType, true));
        Set(instance, "HasManualPeer", client);
        Set(instance, "hosting", !client);
        Set(instance, "manualPeer", peerHandle);
        Set(instance, "sessionStarted", true);
        Set(instance, "sessionEpoch", 7u);
        Set(instance, "wireSessionId", Session);
        Set(instance, "myFloor", 2);
        Set(instance, "hostFloorCounter", 2);
        foreach (string name in new[] { "envelopeBorrowBuffers", "coalescedRealtimeBuffers", "coalescedUnpackScratch" })
        {
            FieldInfo field = plugin.GetField(name, Members);
            field.SetValue(instance, Array.CreateInstance(field.FieldType.GetElementType(), name == "coalescedUnpackScratch" ? 64 : 1201));
        }
        foreach (string name in new[] { "peers", "participants", "playerVitals", "pendingLobbyRemovals", "coopLives", "recoveryReadiness", "pendingHostEnvironmentRequests", "environmentStates",
            "pendingEnvironmentReplays", "pendingEnvironmentReplayAttempts", "pendingEnvironmentReplayFirstAt", "pendingEnvironmentReplayAt",
            "pendingEnvironmentReplayEpoch", "pendingEnvironmentReplayFloor", "pendingEnvironmentReplayDeferredAt",
            "pendingEnemyHits", "nestedHitReceive", "hitDiscard", "initialHitOrder", "queuedHitTickets",
            "hitAckOwners", "nestedHitAckScratch" })
        {
            FieldInfo field = plugin.GetField(name, Members);
            field.SetValue(instance, Activator.CreateInstance(field.FieldType));
        }
        Set(instance, "hitPool", Activator.CreateInstance(plugin.GetNestedType("HitSlotPool", Members), true));
        Set(instance, "hitSend68", new byte[68]);
        Set(instance, "hitSend72", new byte[72]);
        Set(instance, "hitAckScratch", new byte[24]);
        Set(instance, "hitBatchBuffers", new byte[1165][]);
        object readiness = Read(instance, "recoveryReadiness");
        Set(readiness, "stage", product.GetType("EtgMultiplayer.RecoveryStage").GetField("Ready").GetRawConstantValue());
        object peer = Activator.CreateInstance(plugin.GetNestedType("Peer", Members), true);
        Set(peer, "handle", peerHandle);
        Set(peer, "assignedSlot", 1);
        Set(peer, "participantId", Guid.NewGuid());
        ((IDictionary)Read(instance, "peers")).Add(peerHandle, peer);
        ((IDictionary)Read(instance, "participants")).Add(Read(peer, "participantId"), peer);
        return instance;
    }

    private static byte[] Packet(byte opcode, int length)
    {
        byte[] packet = new byte[length];
        Buffer.BlockCopy(new byte[] { 0x45, 0x54, 0x47, 0x4D, opcode }, 0, packet, 0, 5);
        packet[7] = revision;
        return packet;
    }

    private static void Put(byte[] packet, int at, uint value) { Buffer.BlockCopy(BitConverter.GetBytes(value), 0, packet, at, 4); }

    private static byte[] Frame(byte opcode, byte value)
    {
        byte[] packet;
        switch (opcode)
        {
            case 0x13: packet = Packet(opcode, 10); packet[8] = 1; packet[9] = value; break;
            case 0x21: packet = Packet(opcode, 24); Put(packet, 8, value); break;
            case 0x78:
                packet = Packet(opcode, 28); packet[6] = 1; Put(packet, 8, value); Put(packet, 12, 2); Put(packet, 16, 19);
                Put(packet, 24, 30); break;
            case 0x7B:
                packet = Packet(opcode, 44); packet[5] = 1; Put(packet, 8, 19); Put(packet, 24, value);
                Buffer.BlockCopy(BitConverter.GetBytes(8f), 0, packet, 36, 4);
                Buffer.BlockCopy(BitConverter.GetBytes(8f), 0, packet, 40, 4); break;
            case 0x8B: packet = Packet(opcode, 24); packet[6] = 1; packet[8] = 7; Put(packet, 16, value); break;
            case 0x1D: packet = Packet(opcode, 63); packet[6] = 1; packet[8] = 7; Put(packet, 59, value); break;
            case 0xC3: packet = Packet(opcode, 38); packet[6] = 1; packet[8] = 7; Put(packet, 30, value); break;
            case 0xC4:
                packet = Packet(opcode, 40); packet[5] = 1; packet[6] = revision; packet[7] = 0;
                packet[8] = 7; Put(packet, 10, 1); Put(packet, 32, value); break;
            case 0xC6:
                packet = Packet(opcode, 32); packet[6] = 1; packet[8] = 7;
                uint hash = (uint)product.GetType("EtgMultiplayer.EnemyChildPoseWire").GetMethod("HashText").Invoke(null, new object[] { "vfx" });
                Put(packet, 10, hash); Put(packet, 24, value); break;
            case 0xD1:
                packet = Packet(opcode, 48); packet[5] = 1; Put(packet, 8, value); packet[12] = 7; packet[14] = 1;
                Put(packet, 16, 1); break;
            case 0xD2:
                packet = Packet(opcode, 52); packet[5] = 1; packet[6] = revision; packet[7] = 0;
                packet[8] = 7; Put(packet, 12, 1); Put(packet, 36, value); break;
            case 0xD4:
                packet = Packet(opcode, 16); packet[5] = 1; packet[6] = revision; packet[7] = 0;
                packet[8] = 7; packet[10] = 1; packet[13] = value; break;
            default: throw new ArgumentOutOfRangeException("opcode");
        }
        return packet;
    }

    private static byte[] EnvironmentPacket(int id, uint serial, bool host, bool npc)
    {
        byte[] packet = Packet(0x7D, npc ? 54 : 40);
        packet[5] = 1;
        Put(packet, 8, (uint)id);
        Put(packet, 12, serial);
        packet[24] = host ? (byte)4 : (byte)1;
        packet[25] = npc ? (byte)16 : (byte)1;
        if (npc) packet[26] = 1;
        else Buffer.BlockCopy(BitConverter.GetBytes(2f), 0, packet, 28, 4);
        return packet;
    }

    private static byte[] Batch(params byte[][] children)
    {
        byte[] batch = Packet(0x2C, 8 + children.Sum(child => child.Length + 2));
        batch[5] = 1;
        batch[6] = (byte)children.Length;
        batch[7] = 0;
        int offset = 8;
        foreach (byte[] child in children)
        {
            batch[offset] = (byte)child.Length;
            batch[offset + 1] = (byte)(child.Length >> 8);
            Buffer.BlockCopy(child, 0, batch, offset + 2, child.Length);
            offset += child.Length + 2;
        }
        return batch;
    }

    private static void Receive(object instance, byte[] inner)
    {
        byte scope = (byte)product.GetType("EtgMultiplayer.WireProtocol").GetMethod("ScopeOf", Members).Invoke(null, new object[] { inner[4] });
        byte[] packet = (byte[])product.GetType("EtgMultiplayer.EnvelopeCodec").GetMethod("Write").Invoke(null,
            new object[] { inner, scope, (ushort)2, 7u, Session, 19u });
        byte[] backing = new byte[Prefix + packet.Length + 17];
        Buffer.BlockCopy(packet, 0, backing, Prefix, packet.Length);
        Call(instance, "HandlePacketRange", backing, Prefix, packet.Length, peerHandle, false);
        Array.Clear(backing, 0, backing.Length);
    }

    private static void ClearObservations() { References.Clear(); Snapshots.Clear(); }

    private static void CheckPair(byte[] first, byte[] second, bool reuse, string label)
    {
        Check(Snapshots.Count == 2 && Snapshots[0].SequenceEqual(first) && Snapshots[1].SequenceEqual(second), label + " delivery/order");
        Check(ReferenceEquals(References[0], References[1]) == reuse, label + " buffer identity");
        Check(References[0].SequenceEqual(reuse ? second : first), label + " destructive overwrite");
    }

    private static void AckOwnership()
    {
        object client = NewReceiver(true);
        byte[] first = Frame(0x21, 51), second = Frame(0x21, 52);
        ClearObservations();
        duringReceive = delegate(byte[] active) {
            duringReceive = null;
            Receive(client, second);
            Receive(client, Frame(0x8B, 53)); // Unrelated 24-byte borrowed payload.
            Check(active.SequenceEqual(first), "nested input overwrote active ACK");
        };
        try { Receive(client, first); }
        finally { duringReceive = null; }
        Check(References.Count == 3 && References[0] != References[1] && References[0] != References[2],
            "nested receive borrowed outer ACK");
        duringReceive = delegate(byte[] active) { throw new IOException("receive failure"); };
        try { Receive(client, first); throw new InvalidOperationException("missing ACK callback fault"); }
        catch (TargetInvocationException ex) { Check(ex.InnerException is IOException, "wrong receive fault"); }
        finally { duringReceive = null; }
        Receive(client, second);
        Check(References.Count == 5 && References[3] == References[0] && References[4] == References[0]
            && (int)Read(client, "hitReceiveDepth") == 0, "sequential receive lease not restored");

        foreach (int size in new[] { 32, 36 })
        {
            byte[] payload = Packet(0x20, size);
            byte[] destination = Enumerable.Repeat((byte)0xD9, size + EnvelopeSize).ToArray();
            Check((bool)Call(client, "TryWrapWorldPacketInto", payload, destination), "exact wrap");
            byte[] expected = (byte[])Call(client, "WrapWorldPacket", payload, false);
            Check(expected.SequenceEqual(destination), "retained and owning wrap differ");
            Set(client, "sessionStarted", false);
            Check(!(bool)Call(client, "TryWrapWorldPacketInto", payload, destination)
                && expected.SequenceEqual(destination), "closed session wrote to retained destination");
            Set(client, "sessionStarted", true);
        }
    }

    private static void ReceivePaths()
    {
        foreach (byte opcode in new byte[] { 0x13, 0x1D, 0x21, 0x78, 0x7B, 0x8B, 0xC3, 0xC4, 0xC6, 0xD1, 0xD2, 0xD4 })
        {
            object instance = NewReceiver(opcode != 0x7B);
            byte[] first = Frame(opcode, 41), second = Frame(opcode, 42);
            string label = "0x" + opcode.ToString("X2");
            ClearObservations();
            Receive(instance, first);
            Receive(instance, second);
            CheckPair(first, second, opcode != 0x13, label + " envelope");
            ClearObservations();
            Receive(instance, Batch(first, second));
            bool coalesces = opcode != 0x13 && opcode != 0x21 && opcode != 0x78 && opcode != 0xD1;
            if (!coalesces) Check(Snapshots.Count == 0, label + " excluded by transport policy");
            else
            {
                CheckPair(first, second, true, label + " adjacent coalesced");
                ClearObservations();
                Receive(instance, Batch(first.Take(first.Length - 1).ToArray(), second));
                Check(Snapshots.Count == 1 && Snapshots[0].SequenceEqual(second), label + " rejects malformed child without losing its sibling");
            }
        }
    }

    private static void EnvironmentRetention(bool host, bool npc, bool coalesced)
    {
        object instance = NewReceiver(!host);
        if (!host) Call(Read(instance, "clientRecoveryGate"), "RequireJournalRecovery");
        byte[] first = EnvironmentPacket(110, 51, host, npc), second = EnvironmentPacket(111, 52, host, npc);
        string label = (npc ? "NPC variant" : host ? "host environment" : "client environment") + (coalesced ? " coalesced" : " envelope");
        ClearObservations();
        if (coalesced) Receive(instance, Batch(first, second));
        else { Receive(instance, first); Receive(instance, second); }
        CheckPair(first, second, true, label);
        Array.Clear(References[0], 0, References[0].Length);
        byte[][] retained;
        if (host)
        {
            IList queues = (IList)Read(instance, "pendingHostEnvironmentRequests");
            retained = ((IEnumerable)Read(queues[0], "requests")).Cast<object>().Select(request => (byte[])Read(request, "packet")).ToArray();
        }
        else
        {
            IDictionary pending = (IDictionary)Read(instance, "pendingEnvironmentReplays");
            retained = new[] { (byte[])pending[110], (byte[])pending[111] };
        }
        Check(retained.Length == 2 && retained[0].SequenceEqual(first) && retained[1].SequenceEqual(second), label + " queue owns bytes after scratch is cleared");
    }

    private static void QuarantinedPeer()
    {
        object host = NewReceiver(false);
        byte[] first = Frame(0x7B, 71), second = Frame(0x7B, 72);
        ClearObservations();
        Receive(host, first);
        Receive(host, Batch(first, first));
        Check(Snapshots.Count == 3, "viewport reaches both receive paths before quarantine");

        object peer = ((IDictionary)Read(host, "peers"))[peerHandle];
        Set(peer, "transportRecoveryPending", true);
        Receive(host, second);
        Receive(host, Batch(second, second));
        Check(Snapshots.Count == 3 && References.All(packet => packet.SequenceEqual(first)), "recovering transport leaves both scratch buffers intact");

        Set(peer, "transportRecoveryPending", false);
        object removal = Activator.CreateInstance(plugin.GetNestedType("PendingLobbyRemoval", Members), true);
        Set(removal, "handle", peerHandle);
        ((IDictionary)Read(host, "pendingLobbyRemovals")).Add(Guid.NewGuid(), removal);
        Receive(host, second);
        Receive(host, Batch(second, second));
        Check(Snapshots.Count == 3 && References.All(packet => packet.SequenceEqual(first)), "removed peer is quarantined before world dispatch");
    }

    private static void SendOwnership()
    {
        object instance = NewReceiver(false);
        object plan = Activator.CreateInstance(plugin.GetNestedType("GunSoulResetPlan", Members), true);
        object frame = Activator.CreateInstance(plan.GetType().GetField("frame").FieldType, true);
        Set(frame, "phase", (byte)2);
        Set(frame, "sequence", 1u);
        Set(frame, "selected", (byte)1);
        Set(frame, "members", (byte)(1 << 1));
        Set(frame, "participant", Read(((IDictionary)Read(instance, "peers"))[peerHandle], "participantId"));
        Set(plan, "frame", frame);
        Set(plan, "worldStarted", true);
        Set(instance, "gunSoulReset", plan);
        byte[] first = Frame(0x8B, 61), second = Frame(0x8B, 62), scratch = (byte[])first.Clone();
        ClearObservations();
        Check((bool)Call(instance, "BroadcastWorldPacket", scratch), "GunSoul admits first sample");
        Buffer.BlockCopy(second, 0, scratch, 0, scratch.Length);
        Check((bool)Call(instance, "BroadcastWorldPacket", scratch), "GunSoul admits second sample");
        Array.Clear(scratch, 0, scratch.Length);
        Check(Snapshots.Count == 0, "GunSoul defers send");
        Call(instance, "TickGunSoulReset");
        Check(Snapshots.Count == 1 && Snapshots[0][4] == 0xF0 && Snapshots[0][5] == 2
            && ((IList)Read(plan, "worldPackets")).Count == 2, "GunSoul waits for the remote phase 2 receipt");
        ClearObservations();
        byte[] ack = Packet(0xF1, 12);
        ack[5] = 2;
        Put(ack, 8, 1);
        Call(instance, "HandleGunSoulAck", ack, 1);
        Call(instance, "TickGunSoulReset");
        Check(Snapshots.Count >= 2 && Snapshots[0].SequenceEqual(first) && Snapshots[1].SequenceEqual(second),
            "GunSoul phase 3 sends both original sequences in order");
        Check(((IList)Read(plan, "worldPackets")).Count == 0 && (byte)Read(frame, "phase") == 3, "GunSoul drains once");

        ClearObservations();
        Check((int)Call(instance, "TrySendWorldPacketToPeer", first, peerHandle) == 4, "direct send preserves WouldBlock");
        throwOnSend = true;
        try { Call(instance, "TrySendWorldPacketToPeer", second, peerHandle); throw new InvalidOperationException("throw path did not execute"); }
        catch (TargetInvocationException error) { Check(error.InnerException is IOException, "send exception propagated"); }
        finally { throwOnSend = false; }
        Call(instance, "TrySendWorldPacketToPeer", first, peerHandle);
        Check(Snapshots.Count == 3 && Snapshots[0].SequenceEqual(first) && Snapshots[1].SequenceEqual(second)
            && Snapshots[2].SequenceEqual(first), "direct send bytes and sequence");
        Check(ReferenceEquals(References[0], References[1]) && ReferenceEquals(References[1], References[2]), "direct send returns lease after success and exception");
        Set(instance, "sessionStarted", false);
        Check((int)Call(instance, "TrySendWorldPacketToPeer", second, peerHandle) == 5 && Snapshots.Count == 3, "direct send preserves no-session rejection");
    }

    public static void Run(string dll, string gameRoot)
    {
        product = Instrument(dll, gameRoot);
        plugin = product.GetType("EtgMultiplayer.EtgMultiplayerPlugin", true);
        revision = (byte)plugin.GetField("ProtocolRevision", Members).GetRawConstantValue();
        peerHandle = Activator.CreateInstance(product.GetType("EtgMultiplayer.PeerHandle", true));
        Set(peerHandle, "id", 1);
        ReceivePaths();
        AckOwnership();
        foreach (bool coalesced in new[] { false, true })
        {
            EnvironmentRetention(false, false, coalesced);
            EnvironmentRetention(true, false, coalesced);
            EnvironmentRetention(true, true, coalesced);
        }
        QuarantinedPeer();
        SendOwnership();
        Console.WriteLine("WORLD_PACKET_OWNERSHIP checks={0} failures=0", checks);
    }
}
