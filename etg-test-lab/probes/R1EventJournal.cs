using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

public static class R1Evidence
{
    // Four processes coordinate through this directory, so a reader can hit the
    // instant between another role's write and its rename.  A sharing violation
    // is a transient, not a verdict: both sides retry a bounded number of times
    // instead of turning a scheduling race into a failed case.
    private const int TransientRetries = 20;

    public static void WriteOnce(string path, string text)
    {
        if (File.Exists(path)) throw new IOException("Evidence already exists: " + path);
        string pending = path + ".pending";
        using (FileStream file = new FileStream(pending, FileMode.CreateNew, FileAccess.Write, FileShare.Read))
        using (StreamWriter writer = new StreamWriter(file, new UTF8Encoding(false))) writer.Write(text);
        for (int attempt = 0; ; attempt++)
        {
            // C# 5: no exception filters.
            try { File.Move(pending, path); return; }
            catch (IOException)
            {
                if (attempt >= TransientRetries) throw;
                System.Threading.Thread.Sleep(2);
            }
        }
    }

    // Returns false when the file does not exist or is momentarily unreadable.
    public static bool TryReadAllText(string path, out string text)
    {
        text = null;
        for (int attempt = 0; attempt <= TransientRetries; attempt++)
        {
            try
            {
                if (!File.Exists(path)) return false;
                text = File.ReadAllText(path);
                return true;
            }
            catch (IOException) { System.Threading.Thread.Sleep(2); }
            catch (UnauthorizedAccessException) { System.Threading.Thread.Sleep(2); }
        }
        return false;
    }
}

public sealed class R1EventJournal
{
    public sealed class Entry
    {
        public string key;
        public string kind;
        public string subject;
        public string facts;
        public long ordinal;
        public double time;
    }

    private readonly Queue<Entry> entries = new Queue<Entry>();
    private readonly int capacity;
    private long ordinal;
    public int Evicted { get; private set; }
    public R1EventJournal(int limit) { if (limit < 1) throw new ArgumentOutOfRangeException("limit"); capacity = limit; }
    public void Observe(string key, string kind, string subject, string facts, double time)
    {
        if (string.IsNullOrEmpty(key)) throw new ArgumentException("An observation requires a prepared EventKey.");
        if (entries.Count == capacity) { entries.Dequeue(); Evicted++; }
        entries.Enqueue(new Entry { key=key, kind=kind, subject=subject, facts=facts, time=time, ordinal=++ordinal });
    }
    public Entry[] Snapshot() { return entries.ToArray(); }
    public void ClearPersistedScope() { entries.Clear(); }
    public int Count(string key, string kind)
    {
        int count = 0;
        foreach (Entry entry in entries) if (entry.key == key && entry.kind == kind) count++;
        return count;
    }
    public Entry Find(string key, string kind, string subject)
    {
        foreach (Entry entry in entries)
            if (entry.key == key && entry.kind == kind && entry.subject == subject) return entry;
        return null;
    }
}

public sealed class R1PhaseContract
{
    public enum Phase { Prepare, AllReady, Execute, Observe, Quiesce, Reset }
    private readonly Dictionary<string, string> prepared = new Dictionary<string, string>(StringComparer.Ordinal);
    private readonly string[] roles;
    public Phase Current { get; private set; }
    public R1PhaseContract(string[] participants)
    {
        if (participants == null || participants.Length < 1 || participants.Length > 4)
            throw new ArgumentException("One to four participants required");
        roles = (string[])participants.Clone();
        HashSet<string> unique = new HashSet<string>(roles);
        if (unique.Count != roles.Length) throw new ArgumentException("Duplicate participant");
        Current = Phase.Prepare;
    }
    public void Prepared(string role, string baseline)
    {
        if (Current != Phase.Prepare || Array.IndexOf(roles, role) < 0 || string.IsNullOrEmpty(baseline))
            throw new InvalidOperationException("Invalid Prepare role/phase/baseline");
        if (prepared.ContainsKey(role))
        {
            if (prepared[role] != baseline) throw new InvalidOperationException("Prepared baseline is immutable");
            return;
        }
        prepared.Add(role, baseline);
    }
    public bool Advance(Phase next)
    {
        if ((int)next != (int)Current + 1) return false;
        if (next == Phase.AllReady && prepared.Count != roles.Length) return false;
        Current = next;
        return true;
    }
}

public static class R1Scope
{
    public static string Key(string attempt, string caseId, int ordinal, string action, string actor)
    {
        foreach (string part in new string[] { attempt, caseId, action, actor })
        {
            if (string.IsNullOrEmpty(part) || part == "." || part == "..")
                throw new ArgumentException("Empty or relative EventKey component");
            foreach (char c in part)
                if (!(char.IsLetterOrDigit(c) || c == '-' || c == '_' || c == '.'))
                    throw new ArgumentException("Unsafe EventKey component: " + part);
        }
        if (ordinal < 0) throw new ArgumentOutOfRangeException("ordinal");
        return attempt + "/" + caseId + "/" + ordinal + "/" + action + "/" + actor;
    }
    public static string Marker(string key, string phase, string role)
    {
        return key.Replace('/', '_') + "_" + phase + "_" + role + ".ok";
    }
    public static string SlowRole(string[] roles, int ordinal, bool observe)
    {
        if (roles == null || roles.Length == 0) throw new ArgumentException("Roles missing");
        return roles[(ordinal + (observe ? 1 : 0)) % roles.Length];
    }
}

// The same predicates are used against real native snapshots and mutations
// below. Shadows, a nonblank mesh or counters do not establish a body.
public sealed class R1BodyFacts
{
    public string path = "";
    public int instanceId;
    public bool exactBody;
    public bool active;
    public bool rendererEnabled;
    public bool materialPresent;
    public bool texturePresent;
    public bool validSprite;
    public int vertices;
    public float alpha;
    public bool rigidbodyEnabled;
    public bool collisionEnabled;
    public int pixelColliders;
    public bool Visible
    {
        get { return exactBody && active && rendererEnabled && materialPresent && texturePresent
            && validSprite && vertices >= 4 && alpha > 0.001f; }
    }
    public bool Dangerous
    { get { return active && rigidbodyEnabled && collisionEnabled && pixelColliders > 0; } }
}

public static class R1Outcome
{
    public static string Product(int assertions, int failures)
    { return failures > 0 ? "FAIL" : assertions == 0 ? "NOT_RUN" : "PASS"; }
    public static bool RetryInfrastructure(string reason, int attempts)
    {
        return attempts < 2 && reason != null && reason.StartsWith("STARTUP_TIMEOUT", StringComparison.Ordinal);
    }
    public static bool NativeClear(bool sealedBefore, bool nativeDeaths, bool noEnemies, bool unsealed, bool sameFloor)
    { return sealedBefore && nativeDeaths && noEnemies && unsealed && sameFloor; }
    public static bool NativeDescent(int before, int after, bool nativeDeparture, bool sceneChanged, bool ready)
    { return before > 0 && after == before + 1 && nativeDeparture && sceneChanged && ready; }
}
