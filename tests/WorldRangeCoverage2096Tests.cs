using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Threading;

public static class WorldRangeCoverage2096Tests
{
    private const BindingFlags Members = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static;
    private const int Offset = 17;
    private const int Header = 8;
    private const int KindCount = 256;
    private static readonly Guid Session = new Guid("00000000-0000-0000-0000-000000000001");
    private delegate bool ValidateRange(byte[] data, int offset, int length, out bool valid);

    private sealed class OfflineNameGate : IDisposable
    {
        private readonly FieldInfo field;
        private readonly object previous;

        internal OfflineNameGate(Type plugin)
        {
            object instance = RuntimeHelpers.GetUninitializedObject(plugin);
            Type unityObject = plugin.BaseType;
            while (unityObject.FullName != "UnityEngine.Object") unityObject = unityObject.BaseType;
            unityObject.GetField("m_CachedPtr", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(instance, new IntPtr(1));
            field = plugin.GetField("Instance", Members);
            previous = field.GetValue(null);
            field.SetValue(null, instance);
        }

        public void Dispose() { field.SetValue(null, previous); }
    }

    public sealed class Row
    {
        public string Opcode { get; set; }
        public string Wire { get; set; }
        public string LegacyCase { get; set; }
        public string Group { get; set; }
        public bool Listed { get; set; }
        public string RegisteredScope { get; set; }
        public string EnvelopeScope { get; set; }
        public bool BatchChild { get; set; }
        public string Claim { get; set; }
        public int ClaimedKinds { get; set; }
        public int? EnvironmentKindsClaimed { get; set; }
        public int AcceptedHeaders { get; set; }
        public string MissingKinds { get; set; }
        public string Error { get; set; }
    }

    private static T Bind<T>(Type type, string method, params Type[] parameters) where T : Delegate
    {
        return (T)type.GetMethod(method, Members, null, parameters, null).CreateDelegate(typeof(T));
    }

    private static object Constant(Type type, string field)
    {
        return type.GetField(field, Members).GetRawConstantValue();
    }

    private static byte[] Pad(byte[] packet)
    {
        var backing = new byte[Offset + packet.Length + Header];
        Buffer.BlockCopy(packet, 0, backing, Offset, packet.Length);
        for (int tail = Offset + packet.Length; tail < backing.Length; tail++) backing[tail] = 0xFF;
        return backing;
    }

    private static Func<byte[], byte, byte[]> Wrap(Assembly assembly)
    {
        var write = Bind<Func<byte[], byte, ushort, uint, Guid, uint, byte[]>>(
            assembly.GetType("EtgMultiplayer.EnvelopeCodec", true), "Write", typeof(byte[]), typeof(byte), typeof(ushort),
            typeof(uint), typeof(Guid), typeof(uint));
        return (inner, scope) => write(inner, scope, scope == 1 ? (ushort)0 : (ushort)1, 1, Session, 1);
    }

    private static string[] ResolveNames(Assembly assembly, Type plugin, string[] labels)
    {
        var names = new string[256];
        foreach (string label in labels)
        {
            int dot = label.LastIndexOf('.');
            Type owner = dot < 0 ? plugin : assembly.GetType("EtgMultiplayer." + label.Substring(0, dot));
            FieldInfo constant = owner == null ? null : owner.GetField(label.Substring(dot + 1), Members);
            if (constant == null || !constant.IsLiteral) continue;
            byte opcode = Convert.ToByte(constant.GetRawConstantValue());
            names[opcode] = names[opcode] == null ? label : names[opcode] + "; " + label;
        }
        return names;
    }

    public static Row[] Census(Assembly product, string[] labels, string[] legacyLabels, bool requireStrict)
    {
        Type plugin = product.GetType("EtgMultiplayer.EtgMultiplayerPlugin", true);
        using var nameGate = new OfflineNameGate(plugin);
        Type wire = product.GetType("EtgMultiplayer.WireProtocol", true);
        var isListed = Bind<Func<byte, bool>>(plugin, "IsWorldPayload", typeof(byte));
        var scopeOf = Bind<Func<byte, byte>>(wire, "ScopeOf", typeof(byte));
        var isBatchChild = Bind<Func<byte, bool>>(product.GetType("EtgMultiplayer.StateFrameCoalesceWire", true),
            "IsAllowedSubOpcode", typeof(byte));
        var validate = Bind<ValidateRange>(plugin, "TryValidatePacketRange", typeof(byte[]), typeof(int), typeof(int),
            typeof(bool).MakeByRefType());
        var readWorld = plugin.GetMethod("TryReadWorldPayload", Members);
        var pure = Bind<Func<byte[], int, int, bool>>(plugin, "IsCompleteWorldEnvelopeRange", typeof(byte[]), typeof(int), typeof(int));
        var wrap = Wrap(product);
        byte pose = (byte)Constant(plugin, "MsgPlayerState"), revision = (byte)Constant(wire, "Revision");
        byte[] magic = BitConverter.GetBytes((uint)Constant(wire, "Magic"));
        string[] names = ResolveNames(product, plugin, labels);
        string[] legacyCases = ResolveNames(product, plugin, legacyLabels);
        string[] scopes = { "Control", "Run", "Floor" };
        var rows = new Row[256];
        var envelopes = new List<byte[]>();
        for (int code = 0; code < rows.Length; code++)
        {
            byte opcode = (byte)code;
            var row = rows[code] = new Row {
                Opcode = "0x" + code.ToString("X2"), Wire = names[code], LegacyCase = legacyCases[code],
                Group = code < 0x70 ? "Huygens" : code < 0xA0 ? "Sagan" : "Curie",
                Listed = opcode == pose || isListed(opcode), BatchChild = isBatchChild(opcode), Claim = "n/a"
            };
            var inner = new byte[Header];
            Buffer.BlockCopy(magic, 0, inner, 0, magic.Length);
            inner[4] = opcode;
            inner[7] = revision;
            byte assignedScope = scopeOf(opcode);
            row.RegisteredScope = assignedScope < scopes.Length ? scopes[assignedScope] : "Unknown";
            var admitted = new List<string>();
            for (byte scope = 0; scope < scopes.Length; scope++)
            {
                byte[] envelope = wrap(inner, scope);
                var arguments = new object[] { Pad(envelope), Offset, envelope.Length, null, (byte)0 };
                bool accepted = (bool)readWorld.Invoke(null, arguments);
                if (accepted)
                {
                    admitted.Add(scopes[scope]);
                    envelopes.Add(envelope);
                }
                if (accepted != (row.Listed && assignedScope == scope && scope != 0))
                    row.Error = "World allowlist/scope disagreement";
            }
            row.EnvelopeScope = string.Join("+", admitted);
            if (!row.Listed && !row.BatchChild) continue;
            var missing = new List<string>();
            row.ClaimedKinds = ProbeKinds(row, validate, inner, 5, "header", missing);
            if (opcode == 0x7D)
            {
                int environmentSize = (int)Constant(plugin, "EnvironmentPacketSize");
                row.EnvironmentKindsClaimed = ProbeKinds(row, validate, MakePacket(opcode, revision, environmentSize),
                    25, "environment", missing);
            }
            bool allClaimed = row.ClaimedKinds == KindCount && (!row.EnvironmentKindsClaimed.HasValue || row.EnvironmentKindsClaimed == KindCount);
            bool noneClaimed = row.ClaimedKinds == 0 && (!row.EnvironmentKindsClaimed.HasValue || row.EnvironmentKindsClaimed == 0);
            row.Claim = row.Error != null ? "error" : allClaimed ? "range" : noneClaimed ? "legacy" : "partial";
            row.MissingKinds = string.Join(" ", missing);
        }
        if (requireStrict) AssertStrict(plugin, pure, envelopes, wrap, magic, rows);
        return rows;
    }

    private static int ProbeKinds(Row row, ValidateRange validate, byte[] packet, int field, string label, List<string> missing)
    {
        byte[] backing = Pad(packet);
        int claimed = 0;
        var unhandled = new List<string>();
        for (int kind = 0; kind < KindCount; kind++)
        {
            backing[Offset + field] = (byte)kind;
            bool valid;
            try
            {
                if (validate(backing, Offset, packet.Length, out valid))
                {
                    claimed++;
                    if (valid && packet.Length == Header) row.AcceptedHeaders++;
                }
                else unhandled.Add(kind.ToString("X2"));
            }
            catch (Exception exception)
            {
                if (row.Error == null) row.Error = label + " kind=" + kind.ToString("X2") + " " + exception.GetType().Name;
            }
        }
        if (unhandled.Count != 0)
            missing.Add(label + ":" + (unhandled.Count == KindCount ? "00-FF" : string.Join("/", unhandled)));
        return claimed;
    }

    private static void AssertStrict(Type plugin, Func<byte[], int, int, bool> pure, List<byte[]> envelopes,
        Func<byte[], byte, byte[]> wrap, byte[] magic, Row[] rows)
    {
        Type scratch = plugin.GetNestedType("CompletePacketScratch", BindingFlags.NonPublic);
        FieldInfo buffers = scratch == null ? null : scratch.GetField("buffers", Members);
        Exception failure = null;
        var thread = new Thread(() => {
            try
            {
                foreach (byte[] envelope in envelopes)
                {
                    pure(Pad(envelope), Offset, envelope.Length);
                    if (buffers != null && buffers.GetValue(null) != null)
                        throw new InvalidOperationException("Pure world validation reached the legacy scratch");
                }
                var forbidden = new List<byte> { 0x09, 0x0B, 0x0C, 0x0F };
                for (int code = rows.Length - 1; code >= 0; code--)
                    if (!rows[code].Listed && rows[code].RegisteredScope == "Floor") { forbidden.Add((byte)code); break; }
                foreach (byte opcode in forbidden)
                {
                    var inner = new byte[Header];
                    Buffer.BlockCopy(magic, 0, inner, 0, magic.Length);
                    inner[4] = opcode;
                    for (byte scope = 0; scope < 3; scope++)
                    {
                        byte[] envelope = wrap(inner, scope);
                        if (pure(Pad(envelope), Offset, envelope.Length))
                            throw new InvalidOperationException("Control, nested or unknown inner opcode accepted: " + opcode);
                    }
                }
            }
            catch (Exception exception) { failure = exception; }
        });
        thread.Start();
        thread.Join();
        if (failure != null) throw new InvalidOperationException("Strict world entry probe failed: " + failure.Message, failure);
    }

    private static byte[] MakePacket(byte opcode, byte revision, int size)
    {
        var packet = new byte[size];
        packet[0] = 0x45; packet[1] = 0x54; packet[2] = 0x47; packet[3] = 0x4D;
        packet[4] = opcode; packet[7] = revision;
        return packet;
    }

    public static void Compare(Assembly product, Assembly baseline, Row[] rows, bool strict)
    {
        Type plugin = product.GetType("EtgMultiplayer.EtgMultiplayerPlugin", true);
        Type oldPlugin = baseline.GetType(plugin.FullName, true);
        using var oldNameGate = new OfflineNameGate(oldPlugin);
        using var nameGate = new OfflineNameGate(plugin);
        Type wire = product.GetType("EtgMultiplayer.WireProtocol", true);
        byte revision = (byte)Constant(wire, "Revision");
        var oldComplete = Bind<Func<byte[], bool>>(oldPlugin, "IsCompletePacket", typeof(byte[]));
        var newComplete = Bind<Func<byte[], bool>>(plugin, "IsCompletePacket", typeof(byte[]));
        var newRange = Bind<Func<byte[], int, int, bool>>(plugin, "IsCompletePacket", typeof(byte[]), typeof(int), typeof(int));
        var newEnvelope = Bind<Func<byte[], int, int, bool>>(plugin, "IsCompleteWorldEnvelopeRange", typeof(byte[]), typeof(int), typeof(int));
        var scopeOf = Bind<Func<byte, byte>>(wire, "ScopeOf", typeof(byte));
        var wrap = Wrap(product);
        int packetSize = (int)Constant(plugin, "PacketSize");
        byte[] request = MakePacket(0x14, revision, 13);
        request[6] = 2;
        byte[] weaponRequest = MakePacket((byte)Constant(plugin, "MsgWeaponDescriptorRequest"), 1, 12);
        weaponRequest[6] = revision;
        byte[] settlement = MakePacket(0x54, 0, (int)Constant(plugin, "SettlementHeaderSize") + 4 * (int)Constant(plugin, "SettlementRecordSize"));
        settlement[6] = 4;
        settlement[(int)Constant(plugin, "SettlementProtocolOffset")] = revision;
        byte[] life = MakePacket(0x60, 0, 16 + 4 * (int)Constant(plugin, "CoopLifeRecordSize"));
        life[6] = 4;
        byte[] authority = MakePacket(0xAE, revision, (int)Constant(plugin, "GenAuthorityHeaderSize") + 2);
        int chunk = (int)Constant(plugin, "GenAuthorityChunkBytes");
        authority[8] = authority[12] = 1;
        Buffer.BlockCopy(BitConverter.GetBytes(chunk + 2), 0, authority, 16, 4);
        Buffer.BlockCopy(BitConverter.GetBytes(chunk), 0, authority, 20, 4);
        byte[] coin = MakePacket(0x4B, 0, 118);
        coin[5] = revision; coin[8] = 1; coin[16] = 54; coin[24] = 1;
        byte[] spectre = MakePacket(0x81, revision, packetSize);
        byte[] batch = MakePacket(0x2C, 0, Header + 2 * (2 + spectre.Length));
        batch[5] = 1; batch[6] = 2;
        for (int record = 0; record < 2; record++)
        {
            int start = Header + record * (2 + spectre.Length);
            batch[start] = (byte)spectre.Length;
            Buffer.BlockCopy(spectre, 0, batch, start + 2, spectre.Length);
        }
        byte[] name = MakePacket(0x82, revision, Header + 1);
        name[5] = 1; name[6] = 1; name[8] = (byte)'A';
        var valid = new[] { request, weaponRequest, settlement, life, authority, coin, batch, name,
            MakePacket(0x7D, revision, (int)Constant(plugin, "EnvironmentPacketSize")),
            MakePacket(0x12, 0, packetSize + 1), MakePacket(0x61, 0, packetSize),
            MakePacket(0x62, revision, (int)Constant(plugin, "SettlementAckSize")), MakePacket(0x63, 0, packetSize),
            MakePacket(0x09, 0, 40), MakePacket(0x0C, 0, packetSize) };
        int rawChecks = 0, worldChecks = 0;
        var deferred = new List<string>();
        foreach (byte[] sample in valid)
        {
            byte opcode = sample[4];
            if (!oldComplete(sample)) throw new InvalidOperationException("Invalid baseline vector " + rows[opcode].Opcode);
            bool ready = !strict || !rows[opcode].Listed || rows[opcode].Claim == "range";
            if (!ready) deferred.Add(rows[opcode].Opcode);
            byte scope = scopeOf(opcode);
            bool worldPositive = opcode != 0x09 && opcode != 0x0C;
            if (oldComplete(wrap(sample, scope)) != worldPositive)
                throw new InvalidOperationException("Invalid baseline envelope vector " + rows[opcode].Opcode);
            var under = new byte[sample.Length - 1];
            var over = new byte[sample.Length + 1];
            Buffer.BlockCopy(sample, 0, under, 0, under.Length);
            Buffer.BlockCopy(sample, 0, over, 0, sample.Length);
            var vectors = new List<byte[]> { sample, under, over };
            for (int field = 5; field < sample.Length; field++)
            {
                foreach (byte change in new byte[] { 0, 1, 0x7F, 0xFF })
                {
                    if (sample[field] == change) continue;
                    var mutated = (byte[])sample.Clone();
                    mutated[field] = change;
                    vectors.Add(mutated);
                }
            }
            foreach (byte[] inner in vectors)
            {
                bool expected = oldComplete(inner);
                if (newComplete(inner) != expected || newRange(Pad(inner), Offset, inner.Length) != expected)
                    throw new InvalidOperationException("Raw differential mismatch " + rows[opcode].Opcode + " width=" + inner.Length);
                rawChecks++;
                if (!ready) continue;
                byte[] wrapped = wrap(inner, scope);
                bool expectedWorld = oldComplete(wrapped);
                if (newComplete(wrapped) != expectedWorld || newEnvelope(Pad(wrapped), Offset, wrapped.Length) != expectedWorld)
                    throw new InvalidOperationException("World differential mismatch " + rows[opcode].Opcode + " width=" + inner.Length);
                worldChecks++;
            }
            for (byte wrongScope = 0; wrongScope < 3; wrongScope++)
            {
                if (wrongScope == scope && rows[opcode].Listed) continue;
                byte[] wrapped = wrap(sample, wrongScope);
                if (oldComplete(wrapped) || newEnvelope(Pad(wrapped), Offset, wrapped.Length))
                    throw new InvalidOperationException("Wrong scope or raw-only opcode admitted: " + rows[opcode].Opcode);
                worldChecks++;
            }
        }
        Console.WriteLine("WORLD-RANGE-DIFF raw={0} world={1} deferred={2}", rawChecks, worldChecks, string.Join(" ", deferred));
    }
}
