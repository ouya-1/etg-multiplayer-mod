using System;
using System.IO;
using System.Reflection;
using EtgMultiplayer;

public static class PersonalSpilledCoinTests
{
    private static int checks;

    private static void Check(bool condition, string label)
    {
        if (!condition) throw new InvalidOperationException("FAILED: " + label);
        checks++;
    }

    public static int Run(Assembly productAssembly, string projectRoot)
    {
        checks = 0;

        Type rules = productAssembly.GetType("EtgMultiplayer.PersonalCoinRules", true);
        Type dedupType = productAssembly.GetType("EtgMultiplayer.PersonalCoinCreditDedup", true);
        Type protocolType = productAssembly.GetType("EtgMultiplayer.WireProtocol", true);

        const BindingFlags flags = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        Func<int, uint, uint> encodeOrdinal = (slot, seq) =>
            (uint)rules.GetMethod("EncodePersonalOrdinal", flags).Invoke(null, new object[] { slot, seq });
        Func<uint, bool> isPersonal = ord =>
            (bool)rules.GetMethod("IsPersonalOrdinal", flags).Invoke(null, new object[] { ord });
        Func<uint, int> ownerSlotOf = ord =>
            (int)rules.GetMethod("PersonalOwnerSlot", flags).Invoke(null, new object[] { ord });
        Func<bool, int, bool> shouldAttract = (isMeta, owner) =>
            (bool)rules.GetMethod("ShouldAttractToRemote", flags).Invoke(null, new object[] { isMeta, owner });
        Func<float, float> resolveLifespan = v =>
            (float)rules.GetMethod("ResolveLifespanSeconds", flags).Invoke(null, new object[] { v });
        Func<float, float, bool> shouldFlicker = (e, l) =>
            (bool)rules.GetMethod("ShouldFlickerHide", flags).Invoke(null, new object[] { e, l });

        // 1. Ordinal bit-tagging across slots 0..3 & shared coin compatibility
        Check(!isPersonal(0u) && ownerSlotOf(0u) == -1, "ordinal 0 is shared");
        Check(!isPersonal(42u) && ownerSlotOf(42u) == -1, "normal announced token ordinal stays shared");
        for (int slot = 0; slot <= 3; slot++)
        {
            uint ord = encodeOrdinal(slot, (uint)(100 + slot));
            Check(isPersonal(ord), "encoded ordinal is personal for slot " + slot);
            Check(ownerSlotOf(ord) == slot, "decoded ownerSlot matches slot " + slot);
            Check(!shouldAttract(false, slot), "personal coin must never attract to remote players for slot " + slot);
        }
        Check(shouldAttract(false, -1), "shared coin still allows remote attract");
        Check(!shouldAttract(true, -1), "meta coin never attracts remotely");

        // 2. Lifespan & flicker window (matches LootEngine.HandleManualCoinSpawnLifespan)
        Check(Math.Abs(resolveLifespan(6f) - 6f) < 0.001f, "valid lifespan kept");
        Check(Math.Abs(resolveLifespan(0f) - 6f) < 0.001f, "zero lifespan falls back to 6s");
        Check(Math.Abs(resolveLifespan(float.NaN) - 6f) < 0.001f, "NaN lifespan falls back to 6s");
        Check(!shouldFlicker(4.4f, 6f), "no flicker before 75% of 6s");
        Check(!shouldFlicker(4.55f, 6f), "visible during first 0.15s of flicker cycle");
        Check(shouldFlicker(4.67f, 6f), "hidden during 0.15..0.20s of flicker cycle");
        Check(!shouldFlicker(6.1f, 6f), "not flickering past lifespan");

        // 3. Wire codec 0x1C roundtrip & validation
        uint magic = 0x4D475445u;
        byte rev = (byte)protocolType.GetField("Revision", flags).GetValue(null);
        byte msgId = (byte)rules.GetField("MsgCoinPersonalCredit", flags).GetValue(null);
        int pktSize = (int)rules.GetField("PacketSize", flags).GetValue(null);
        byte subCredit = (byte)rules.GetField("SubTypeCredit", flags).GetValue(null);
        byte subAck = (byte)rules.GetField("SubTypeAck", flags).GetValue(null);
        Check(msgId == 0x1C && pktSize == 35, "0x1C opcode and 35B packet size");

        Guid branch = Guid.NewGuid();
        MethodInfo buildPkt = rules.GetMethod("BuildPacket", flags);
        MethodInfo isValidSlice = rules.GetMethod("IsValidSlice", flags);
        MethodInfo tryRead = rules.GetMethod("TryRead", flags);

        byte[] pkt = (byte[])buildPkt.Invoke(null, new object[] { magic, rev, subCredit, (byte)1, (byte)0, branch, 777u, 9u, 25 });
        Check(pkt.Length == pktSize, "built packet length");
        Check((bool)isValidSlice.Invoke(null, new object[] { pkt, 0, pkt.Length, rev }), "valid slice passes");

        byte[] embedded = new byte[12 + pkt.Length];
        Buffer.BlockCopy(pkt, 0, embedded, 12, pkt.Length);
        Check((bool)isValidSlice.Invoke(null, new object[] { embedded, 12, pkt.Length, rev }), "valid embedded slice passes");
        Check(!(bool)isValidSlice.Invoke(null, new object[] { pkt, 0, pkt.Length - 1, rev }), "short slice rejected");

        byte[] badSub = (byte[])pkt.Clone();
        badSub[6] = 99;
        Check(!(bool)isValidSlice.Invoke(null, new object[] { badSub, 0, badSub.Length, rev }), "invalid subtype rejected");

        byte[] zeroCoin = (byte[])buildPkt.Invoke(null, new object[] { magic, rev, subCredit, (byte)1, (byte)0, branch, 0u, 9u, 25 });
        Check(!(bool)isValidSlice.Invoke(null, new object[] { zeroCoin, 0, zeroCoin.Length, rev }), "coinId=0 rejected");

        object[] readArgs = new object[] { pkt, rev, (byte)0, (byte)0, (byte)0, Guid.Empty, 0u, 0u, 0 };
        Check((bool)tryRead.Invoke(null, readArgs), "TryRead succeeds");
        Check((byte)readArgs[2] == subCredit && (byte)readArgs[3] == 1 && (byte)readArgs[4] == 0
            && (Guid)readArgs[5] == branch && (uint)readArgs[6] == 777u && (uint)readArgs[7] == 9u && (int)readArgs[8] == 25,
            "TryRead roundtrip fields match");

        // 4. PersonalCoinCreditDedup: conservation across all 4 spill/rescue scenarios + retry idempotency
        object dedupA = Activator.CreateInstance(dedupType, true);
        object dedupB = Activator.CreateInstance(dedupType, true);
        MethodInfo claimMethod = dedupType.GetMethod("TryClaimCredit", BindingFlags.Instance | BindingFlags.Public);
        MethodInfo resetMethod = dedupType.GetMethod("Reset", BindingFlags.Instance | BindingFlags.Public);
        resetMethod.Invoke(dedupA, new object[] { branch });
        resetMethod.Invoke(dedupB, new object[] { branch });

        // Scenario: Client slot 1 spills 20 coins (A wallet 100->80, B wallet 0).
        // Slot 0 or Slot 2 picks them up -> Host sends credit ONLY to slot 1 -> B stays 0, A returns to 100.
        int walletHost = 50;
        int walletClient1 = 100 - 20;
        int walletClient2 = 0;
        // Client 1 receives credit + retry + wrong-slot check:
        if ((bool)claimMethod.Invoke(dedupA, new object[] { branch, branch, 1, 1, 501u, 20 }))
            walletClient1 += 20;
        if ((bool)claimMethod.Invoke(dedupA, new object[] { branch, branch, 1, 1, 501u, 20 })) // retry duplicate
            walletClient1 += 20;
        if ((bool)claimMethod.Invoke(dedupB, new object[] { branch, branch, 2, 1, 501u, 20 })) // wrong slot ignores
            walletClient2 += 20;
        Check(walletHost == 50 && walletClient1 == 100 && walletClient2 == 0,
            "team conservation holds (spiller restored 100, teammate stays 0, duplicate retry ignored)");

        // Wrong branch rejected, new branch accepted
        Guid otherBranch = Guid.NewGuid();
        Check(!(bool)claimMethod.Invoke(dedupA, new object[] { otherBranch, branch, 1, 1, 502u, 10 }),
            "stale branch credit rejected");
        Check((bool)claimMethod.Invoke(dedupA, new object[] { otherBranch, otherBranch, 1, 1, 501u, 15 }),
            "new branch resets dedup allowing coinId 501");

        // 5. Wire & source contract checks
        string protocolSrc = File.ReadAllText(Path.Combine(projectRoot, "src/EtgMultiplayerProtocol.cs"));
        string policySrc = File.ReadAllText(Path.Combine(projectRoot, "src/EtgMultiplayerTransportPolicy.cs"));
        string worldSrc = File.ReadAllText(Path.Combine(projectRoot, "src/EtgMultiplayerWorld.cs"));
        string validSrc = File.ReadAllText(Path.Combine(projectRoot, "src/EtgMultiplayerPacketValidation.cs"));
        string modSrc = File.ReadAllText(Path.Combine(projectRoot, "src/EtgMultiplayerMod.cs"));
        string lootSrc = File.ReadAllText(Path.Combine(projectRoot, "src/EtgMultiplayerWorldLoot.cs"));
        string currSrc = File.ReadAllText(Path.Combine(projectRoot, "src/EtgMultiplayerCurrency.cs"));

        Check(protocolSrc.Contains("0x1C"), "Protocol RunScopedTypes registers 0x1C");
        Check(policySrc.Contains("Row(0x1C, ChannelId.Event"), "TransportPolicy registers 0x1C");
        Check(worldSrc.Contains("MsgCoinPersonalCredit") && worldSrc.Contains("HandleCoinPersonalCredit(packet, connection)"),
            "World registers & dispatches 0x1C");
        Check(validSrc.Contains("case PersonalCoinRules.MsgCoinPersonalCredit:") && modSrc.Contains("case PersonalCoinRules.MsgCoinPersonalCredit:"),
            "Packet validation covers 0x1C");
        Check(modSrc.Contains("HandleCoinPersonalCredit(data, null)"), "Client dispatch handles 0x1C");
        Check(lootSrc.Contains("PersonalCurrencySpawnPrefix") && lootSrc.Contains("PersonalCurrencySpawnFinalizer") && lootSrc.Contains("personalWalletCoinDepth"),
            "SpawnCurrencyManual patched with finalizer-safe personalWalletCoinDepth");
        Check(currSrc.Contains("GrantPersonalCoinReturn") && currSrc.Contains("if (coin.personalOwnerSlot >= 0)"),
            "Currency routes personal coins to GrantPersonalCoinReturn instead of GrantTeamIncome");

        return checks;
    }
}
