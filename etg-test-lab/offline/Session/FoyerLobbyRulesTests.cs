using System;
using EtgMultiplayer;

internal static class FoyerLobbyRulesTests
{
    private static int checks;
    private const byte Revision = WireProtocol.Revision;
    private static void Check(bool condition, string label)
    {
        checks++;
        if (!condition) throw new Exception(label);
    }

    private static byte[] Packet(byte type, int size)
    {
        byte[] packet = new byte[size];
        packet[4] = type;
        packet[5] = 1;
        packet[7] = Revision;
        Array.Copy(BitConverter.GetBytes(123u), 0, packet, 8, 4);
        return packet;
    }

    public static void Main()
    {
        Check(!FoyerLobbyRules.CanStart(true, false, true, 0, 1, 1), "solo cannot start");
        Check(!FoyerLobbyRules.CanStart(false, false, true, 0, 3, 3), "client cannot start");
        Check(!FoyerLobbyRules.CanStart(true, false, false, 0, 3, 3), "foyer not loaded");
        Check(!FoyerLobbyRules.CanStart(true, false, true, 0, 3, 1), "guest not ready");
        Check(!FoyerLobbyRules.CanStart(true, false, true, 0, 3, 2), "host not ready");
        Check(!FoyerLobbyRules.CanStart(true, true, true, 0, 3, 3), "already in run");
        Check(!FoyerLobbyRules.CanStart(true, false, true, 1, 3, 3), "duplicate start");
        Check(FoyerLobbyRules.CanStart(true, false, true, 0, 3, 3), "two ready");
        Check(FoyerLobbyRules.CanStart(true, false, true, 0, 7, 7), "three ready");
        Check(!FoyerLobbyRules.CanCommit(3, 7, 7, 7, true), "member changed");
        Check(!FoyerLobbyRules.CanCommit(3, 3, 3, 1, true), "missing prepare ACK");
        Check(FoyerLobbyRules.CanCommit(3, 3, 3, 3, true), "all acknowledged");
        Check(!FoyerLobbyRules.CanBeginGameplay(3, 3, 1, true), "client floor pending");
        Check(!FoyerLobbyRules.CanBeginGameplay(3, 3, 3, false), "host floor pending");
        Check(!FoyerLobbyRules.CanBeginGameplay(3, 7, 3, true), "member changed while loading");
        Check(FoyerLobbyRules.CanBeginGameplay(3, 3, 3, true), "all floors ready");

        byte[] ready = Packet(0xA5, 24);
        Array.Copy(BitConverter.GetBytes(1u), 0, ready, 12, 4);
        ready[6] = 1;
        const uint config = 0x01020304u;
        Array.Copy(BitConverter.GetBytes(config), 0, ready, 16, 4);
        Check(FoyerLobbyRules.ValidateShape(ready, Revision), "ready shape");
        ready[5] = 0;
        Check(!FoyerLobbyRules.ValidateShape(ready, Revision), "no host ready request");
        ready[5] = 1;
        ready[7] = 68;
        Check(!FoyerLobbyRules.ValidateShape(ready, Revision), "old protocol");
        ready[7] = Revision;
        ready[12] = 0;
        Check(!FoyerLobbyRules.ValidateShape(ready, Revision), "zero request ID");
        ready[12] = 1;
        byte[] legacyReady = new byte[20];
        Array.Copy(ready, legacyReady, legacyReady.Length);
        Check(!FoyerLobbyRules.ValidateShape(legacyReady, Revision), "20-byte ready refused");
        Array.Resize(ref legacyReady, 23);
        Check(!FoyerLobbyRules.ValidateShape(legacyReady, Revision), "truncated ready");

        byte[] snapshot = Packet(0xA6, 184);
        snapshot[5] = 0;
        snapshot[6] = 3;
        snapshot[16] = 3;
        snapshot[17] = 2;
        snapshot[18] = 3;
        snapshot[24] = 24;
        DifficultyRulesWire.Write(snapshot, 148, RunDifficultyRules.CreateNormal());
        Array.Copy(BitConverter.GetBytes(config), 0, snapshot, 180, 4);
        Check(FoyerLobbyRules.ValidateShape(snapshot, Revision), "184-byte snapshot");
        byte[] previous = new byte[148];
        Array.Copy(snapshot, previous, previous.Length);
        Check(!FoyerLobbyRules.ValidateShape(previous, Revision), "148-byte snapshot refused");
        snapshot[148] = 2;
        Check(!FoyerLobbyRules.ValidateShape(snapshot, Revision), "bad embedded schema");
        snapshot[148] = 1;
        snapshot[153] = 1;
        Check(!FoyerLobbyRules.ValidateShape(snapshot, Revision), "lobby cannot have active floor players");
        snapshot[153] = 0;

        // A new lobby sequence is not a rule change. An in-flight ready must expire on edit.
        snapshot[12] = 23;
        Check(FoyerLobbyRules.ReadyMatchesConfig(ready, BitConverter.ToUInt32(snapshot, 180)),
            "ordinary lobby revision retains ready");
        DifficultyRulesWire.Write(snapshot, 148, RunDifficultyRules.CreateHard());
        Array.Copy(BitConverter.GetBytes(config + 1u), 0, snapshot, 180, 4);
        Check(FoyerLobbyRules.ValidateShape(snapshot, Revision), "updated difficulty");
        uint current = BitConverter.ToUInt32(snapshot, 180);
        Check(!FoyerLobbyRules.ReadyMatchesConfig(ready, current), "stale ready rejected after edit");
        Array.Copy(BitConverter.GetBytes(current), 0, ready, 16, 4);
        Check(FoyerLobbyRules.ReadyMatchesConfig(ready, current), "new ready accepted");
        Check(!FoyerLobbyRules.ReadyMatchesConfig(ready, current - 1u), "future config rejected");
        snapshot[16] = 7;
        Check(!FoyerLobbyRules.ValidateShape(snapshot, Revision), "ready outside members");
        snapshot[16] = 3;
        snapshot[24] = 25;
        Check(!FoyerLobbyRules.ValidateShape(snapshot, Revision), "oversized name");
        snapshot[24] = 24;
        snapshot[17] = 3;
        Check(!FoyerLobbyRules.ValidateShape(snapshot, Revision), "unknown stage");
        snapshot[17] = 0;
        snapshot[19] = 4;
        Check(!FoyerLobbyRules.ValidateShape(snapshot, Revision), "foyer ready outside members");
        snapshot[19] = 0;
        snapshot[140] = 2;
        Check(FoyerLobbyRules.ValidateShape(snapshot, Revision), "reconnect hold mask");
        snapshot[141] = 30;
        Check(FoyerLobbyRules.ValidateShape(snapshot, Revision), "hold seconds at cap");
        snapshot[141] = 31;
        Check(!FoyerLobbyRules.ValidateShape(snapshot, Revision), "hold seconds above cap");
        snapshot[141] = 0;
        snapshot[140] = 4;
        Check(!FoyerLobbyRules.ValidateShape(snapshot, Revision), "hold outside members");
        snapshot[140] = 0;
        Check(!FoyerLobbyRules.ValidateShape(Packet(0xA6, 140), Revision), "old snapshot length refused");
        Check(!FoyerLobbyRules.ValidateShape(Packet(0xA6, 144), Revision),
            "protocol 72 snapshot without the rules byte refused");

        // [144] 房间规则，[145] Steam 来源，[146..147] 保留零。
        snapshot[144] = FoyerLobbyRules.DefaultRules;
        Check(FoyerLobbyRules.ValidateShape(snapshot, Revision), "default rules accepted");
        Check(FoyerLobbyRules.SameCharacterAllowed(FoyerLobbyRules.DefaultRules),
            "duplicate characters allowed by default");
        snapshot[144] = FoyerLobbyRules.ToggleSameCharacter(FoyerLobbyRules.DefaultRules);
        Check(FoyerLobbyRules.ValidateShape(snapshot, Revision), "forbidden duplicates accepted");
        Check(!FoyerLobbyRules.SameCharacterAllowed(snapshot[144]), "toggle forbids duplicates");
        Check(FoyerLobbyRules.SameCharacterAllowed(
            FoyerLobbyRules.ToggleSameCharacter(snapshot[144])), "toggle is an involution");
        Check(FoyerLobbyRules.FriendlyGoopDamageAllowed(FoyerLobbyRules.DefaultRules),
            "friendly goop damage enabled by default");
        snapshot[144] = FoyerLobbyRules.ToggleFriendlyGoopDamage(FoyerLobbyRules.DefaultRules);
        Check(FoyerLobbyRules.ValidateShape(snapshot, Revision), "friendly goop damage off accepted");
        Check(!FoyerLobbyRules.FriendlyGoopDamageAllowed(snapshot[144]), "toggle disables friendly goop damage");
        Check(FoyerLobbyRules.FriendlyGoopDamageAllowed(
            FoyerLobbyRules.ToggleFriendlyGoopDamage(snapshot[144])), "friendly goop toggle is an involution");
        snapshot[144] = 0x04;
        Check(!FoyerLobbyRules.ValidateShape(snapshot, Revision), "unknown rule bit refused");
        snapshot[144] = FoyerLobbyRules.ToggleSameCharacter(FoyerLobbyRules.DefaultRules);
        // Hybrid v0.388.1: [145] 为 Steam 起源掩码（须为成员掩码 data[6] 的 4-bit 子集），[146..147] 保留为 0。
        snapshot[145] = 1;
        Check(FoyerLobbyRules.ValidateShape(snapshot, Revision), "hybrid steam origin host subset accepted");
        snapshot[145] = 3;
        Check(FoyerLobbyRules.ValidateShape(snapshot, Revision), "hybrid steam origin all members accepted");
        snapshot[145] = 4;
        Check(!FoyerLobbyRules.ValidateShape(snapshot, Revision), "hybrid steam origin outside members refused");
        snapshot[145] = 0x10;
        Check(!FoyerLobbyRules.ValidateShape(snapshot, Revision), "hybrid steam origin upper nibble refused");
        snapshot[145] = 0;
        snapshot[146] = 1;
        Check(!FoyerLobbyRules.ValidateShape(snapshot, Revision), "reserved snapshot byte 146 refused");
        snapshot[146] = 0;
        snapshot[147] = 1;
        Check(!FoyerLobbyRules.ValidateShape(snapshot, Revision), "reserved snapshot byte 147 refused");
        snapshot[147] = 0;

        // 同角色策略的权威判据：低席位保留自己的选择，高席位被标为冲突；未知角色不参与。
        byte[] characters = new byte[4];
        characters[0] = 1; characters[1] = 2; characters[2] = 3;
        Check(FoyerLobbyRules.CharacterConflictMask(0x7, characters) == 0, "distinct characters");
        characters[2] = 1;
        Check(FoyerLobbyRules.CharacterConflictMask(0x7, characters) == 0x4,
            "later slot conflicts with the host");
        characters[1] = 1;
        Check(FoyerLobbyRules.CharacterConflictMask(0x7, characters) == 0x6,
            "both later slots conflict");
        Check(FoyerLobbyRules.CharacterConflictMask(0x1, characters) == 0,
            "non-members are ignored");
        characters[0] = 0;
        Check(FoyerLobbyRules.CharacterConflictMask(0x7, characters) == 0x4,
            "an unknown lower slot hands ownership to the next slot");
        characters[1] = 0;
        Check(FoyerLobbyRules.CharacterConflictMask(0x7, characters) == 0,
            "unknown characters never conflict");

        byte[] ack = Packet(0xA7, 24);
        Array.Copy(BitConverter.GetBytes(42u), 0, ack, 12, 4);
        Check(FoyerLobbyRules.ValidateShape(ack, Revision), "prepare ACK");
        byte[] name = Packet(0xA8, 12);
        name[6] = 4;
        Check(FoyerLobbyRules.ValidateShape(name, Revision), "display name");
        name[6] = 5;
        Check(!FoyerLobbyRules.ValidateShape(name, Revision), "name length mismatch");
        byte[] foyer = Packet(0xA9, 24);
        Check(FoyerLobbyRules.ValidateShape(foyer, Revision), "foyer loaded");
        foyer[8] = 0;
        Check(!FoyerLobbyRules.ValidateShape(foyer, Revision), "stale foyer epoch");
        byte[] begin = Packet(0xAA, 24);
        begin[5] = 0;
        Array.Copy(BitConverter.GetBytes(1), 0, begin, 12, 4);
        Check(FoyerLobbyRules.ValidateShape(begin, Revision), "gameplay begin");
        begin[12] = 2;
        Check(!FoyerLobbyRules.ValidateShape(begin, Revision), "wrong first floor");
        byte[] kick = Packet(0xAB, 40);
        kick[5] = 0;
        kick[12] = 2;
        Guid attempt = Guid.NewGuid();
        Array.Copy(attempt.ToByteArray(), 0, kick, 24, 16);
        Check(FoyerLobbyRules.ValidateShape(kick, Revision), "kick member");
        kick[6] = 1;
        Check(FoyerLobbyRules.ValidateShape(kick, Revision), "removal acknowledgement");
        kick[6] = 2;
        Check(!FoyerLobbyRules.ValidateShape(kick, Revision), "unknown removal flags refused");
        kick[6] = 0;
        kick[12] = 0;
        Check(FoyerLobbyRules.ValidateShape(kick, Revision), "unassigned attempt can be removed");
        kick[12] = 4;
        Check(!FoyerLobbyRules.ValidateShape(kick, Revision), "invalid removal slot");
        kick[12] = 2;
        kick[8] = 0;
        Check(FoyerLobbyRules.ValidateShape(kick, Revision), "attempt binding works before a lobby epoch");
        Array.Clear(kick, 24, 16);
        Check(!FoyerLobbyRules.ValidateShape(kick, Revision), "empty admission attempt refused");
        Check(!FoyerLobbyRules.ValidateShape(Packet(0xAB, 24), Revision), "legacy unbound removal refused");
        Console.WriteLine("FOYER_LOBBY_RULES " + checks + " PASS");
    }
}
