using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using UnityEngine;

// R1 observation adapter (plan 4.2/4.6): reads the *current* protocol 17 /
// recovery 2 product diagnostics through reflection.  Later protocol batches
// only replace this adapter - room IDs, case IDs and behaviour expectations do
// not change with it.  A missing required field means the fixture and the
// product DLL do not belong together: that is an INVALID result (R1-O04), not
// a silent zero.
public sealed class TestObservationAdapter
{
    private const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;
    private readonly EtgMultiplayer.EtgMultiplayerPlugin mod;
    private readonly Dictionary<string, FieldInfo> fields = new Dictionary<string, FieldInfo>(StringComparer.Ordinal);

    // Fields the R1 cases actually consume.  Everything else is optional
    // diagnostics and is reported, never gated.  The list is versioned by the
    // revision the *loaded product* declares: the frozen protocol-17 baseline is
    // still verified by its own field set, while an R3+ candidate is verified by
    // the one it actually ships - a missing field is still INVALID (R1-O04), it
    // is just measured against the right revision instead of a hard-coded one.
    private static readonly string[] RequiredFieldsV17 = new string[]
    {
        "sessionEpoch", "mySlot", "myFloor", "hostFloorCounter", "peers", "remotePlayers", "ghosts",
        "enemyStates", "pendingEnemySpawns", "coinSpawnsObserved", "coinCollectRejects", "teamCumulativeEarned"
    };

    private static readonly string[] RequiredFieldsV19 = new string[]
    {
        "sessionEpoch", "mySlot", "myFloor", "hostFloorCounter", "peers", "remotePlayers", "ghosts",
        "enemyStates", "pendingEnemySpawns", "coinSpawnsObserved", "coinCollectRejects",
        "incomeLedger", "incomeWallets", "coinTerminals", "coinClaims"
    };

    private static readonly string[] OptionalFields = new string[]
    {
        "removedEnemyIds", "missingEnemyIds", "nativeDescriptorLoads", "foyerGateStarts",
        "environmentInFlight", "stalePlayerStateRejects", "deferredDrainedPackets", "deferredDrainedBytes",
        "blankQueueRejects", "hitQueueRejects", "envQueueRejects", "enemyRecoveryRequestsSent",
        "coinGrantAcksPending", "worldCoins", "appliedCoinGrantIds", "enemyBodyFrameInvalid",
        "projectileCreationFailures", "recoveryInvalidEscrow", "blankStaleGenerationRejects",
        "enemyTombstoneLedgerHits", "exactDeadEnemyIds",
        "coinAnnounceDuplicates", "coinAnnounceStarved", "coinTerminalStaleRejects",
        "coinClaimStarved", "incomePersistWrites", "incomePersistFailures",
        "incomeDeliveriesRetired", "incomeDeliveriesAbandoned", "incomeBaselineInstalls",
        // P5-25①：冻结被击碎时的死亡表现分派（诊断计数）
        "deathVariantShatterPlays", "deathVariantQuickShatterPlays", "deathVariantFreezePlays",
        "deathVariantDissolve", "deathShatterVfxSpawned", "deathShatterVfxMissing", "deathStatusFrozen"
    };

    private readonly int productRevision;

    // The revision the loaded product declares (0 when it cannot be read).
    public int ProductRevision { get { return productRevision; } }

    private static int ReadProductRevision()
    {
        try
        {
            Type type = typeof(EtgMultiplayer.EtgMultiplayerPlugin).Assembly.GetType("EtgMultiplayer.WireProtocol");
            FieldInfo field = type != null ? type.GetField("Revision") : null;
            return field == null ? 0 : Convert.ToInt32(field.GetRawConstantValue(), CultureInfo.InvariantCulture);
        }
        catch (Exception) { return 0; }
    }

    public TestObservationAdapter(EtgMultiplayer.EtgMultiplayerPlugin plugin)
    {
        mod = plugin;
        productRevision = ReadProductRevision();
        requiredFields = productRevision >= 19 ? RequiredFieldsV19 : RequiredFieldsV17;
        if (mod != null)
        {
            Type type = typeof(EtgMultiplayer.EtgMultiplayerPlugin);
            foreach (FieldInfo field in type.GetFields(Hidden))
                if (!fields.ContainsKey(field.Name)) fields[field.Name] = field;
        }
    }

    private readonly string[] requiredFields;

    public string RequiredFieldSetName
    {
        get { return productRevision >= 19 ? "v19" : "v17"; }
    }

    public bool Available { get { return mod != null; } }

    public List<string> MissingRequired()
    {
        List<string> missing = new List<string>();
        foreach (string name in requiredFields)
            if (!fields.ContainsKey(name)) missing.Add(name);
        return missing;
    }

    public List<string> MissingOptional()
    {
        List<string> missing = new List<string>();
        foreach (string name in OptionalFields)
            if (!fields.ContainsKey(name)) missing.Add(name);
        return missing;
    }

    public object Raw(string name)
    {
        FieldInfo field;
        if (!fields.TryGetValue(name, out field)) throw new MissingFieldException("protocol17 adapter", name);
        return field.GetValue(mod);
    }

    public long Number(string name)
    {
        object value = fields.ContainsKey(name) ? Raw(name) : null;
        if (value == null) return -1;
        try { return Convert.ToInt64(value, CultureInfo.InvariantCulture); }
        catch { return -1; }
    }

    public string Text(string name)
    {
        object value = Raw(name);
        return value == null ? "<missing>" : value.ToString();
    }

    public int Count(string name)
    {
        object value = Raw(name);
        if (value == null) return -1;
        try { return ((System.Collections.IDictionary)value).Count; }
        catch { return -1; }
    }

    // Recovery format is a private const on the recovery partial; the protocol
    // revision has no single constant, so it is recorded from the frozen input
    // manifest instead and only the recovery format is read here.
    public static int RecoveryFormat()
    {
        try
        {
            FieldInfo field = typeof(EtgMultiplayer.EtgMultiplayerPlugin).GetField("RecoveryFormat",
                BindingFlags.NonPublic | BindingFlags.Static);
            if (field != null) return Convert.ToInt32(field.GetRawConstantValue(), CultureInfo.InvariantCulture);
        }
        catch { }
        return -1;
    }

    public string Describe()
    {
        StringBuilder text = new StringBuilder();
        text.Append("adapter role=").Append(ScenarioOracle.Slot());
        text.Append(" recoveryFormat=").Append(RecoveryFormat());
        text.Append(" peers=").Append(Count("peers"));
        text.Append(" remotes=").Append(Count("remotePlayers"));
        text.Append(" ghosts=").Append(Count("ghosts"));
        text.Append(" enemies=").Append(Count("enemyStates"));
        text.Append(" sessionEpoch=").Append(Number("sessionEpoch"));
        List<string> missing = MissingRequired();
        text.Append(" missingRequired=").Append(missing.Count == 0 ? "none" : string.Join(",", missing.ToArray()));
        return text.ToString();
    }

    public void WriteProbe(string path)
    {
        List<string> lines = new List<string>();
        lines.Add("field\tkind\tpresent\tvalue");
        lines.Add("productRevision\trequired\tTrue\t" + productRevision);
        lines.Add("requiredSet\trequired\tTrue\t" + RequiredFieldSetName);
        foreach (string name in requiredFields)
        {
            FieldInfo field;
            bool present = fields.TryGetValue(name, out field);
            lines.Add(name + "\trequired\t" + present + "\t" + (present ? SafeValue(name) : ""));
        }
        foreach (string name in OptionalFields)
        {
            FieldInfo field;
            bool present = fields.TryGetValue(name, out field);
            lines.Add(name + "\toptional\t" + present + "\t" + (present ? SafeValue(name) : ""));
        }
        lines.Add("recoveryFormat\tconst\ttrue\t" + RecoveryFormat().ToString(CultureInfo.InvariantCulture));
        File.WriteAllLines(path + ".pending", lines.ToArray());
        File.Move(path + ".pending", path);
    }

    private string SafeValue(string name)
    {
        object value = fields.ContainsKey(name) ? Raw(name) : null;
        if (value == null) return "<null>";
        System.Collections.IDictionary dictionary = value as System.Collections.IDictionary;
        if (dictionary != null) return "count=" + dictionary.Count.ToString(CultureInfo.InvariantCulture);
        Array array = value as Array;
        if (array != null) return "length=" + array.Length.ToString(CultureInfo.InvariantCulture);
        return value.ToString();
    }
}
