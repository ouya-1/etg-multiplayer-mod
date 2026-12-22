# Offline, real GoopWire.cs; no Unity, game assemblies, transport or build/deploy scripts.
$ErrorActionPreference = 'Stop'

function Resolve-EtgmSrc([string]$Root, [string]$FileName) {
    $hits = @(Get-ChildItem -LiteralPath (Join-Path $Root 'src') -Recurse -File -Force -Filter $FileName |
        Where-Object Name -eq $FileName)
    if ($hits.Count -ne 1) { throw "Expected one $FileName under src, found $($hits.Count)" }
    $hits[0].FullName
}

$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../../..'))
$wire = Resolve-EtgmSrc $root 'EtgMultiplayerGoopWire.cs'
$protocol = Get-Content (Resolve-EtgmSrc $root 'EtgMultiplayerProtocol.cs') -Raw
if ($protocol -notmatch 'const byte Revision\s*=\s*255;' -or $protocol -notmatch 'const int CompatibilityRevision\s*=\s*411;') {
    throw 'Expected wire=255 compat=411'
}
$probe = @'
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Text;
using EtgMultiplayer;
using W = EtgMultiplayer.GoopWire;

public static class R8BGoopWire
{
    const byte Rev = 255;
    const int N = 8192;
    static int checks, failures;
    static long warmBytes;
    static uint sink;

    static void Check(bool result, string name)
    {
        checks++;
        if (!result) { failures++; Console.WriteLine("FAIL " + name); }
    }

    static void Measure(string name, Action work, bool owned)
    {
        for (int i = 0; i < 1024; i++) work();
        long start = Stopwatch.GetTimestamp();
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < N; i++) work();
        long bytes = GC.GetAllocatedBytesForCurrentThread() - before;
        double ms = 1000.0 * (Stopwatch.GetTimestamp() - start) / Stopwatch.Frequency;
        Console.WriteLine("{0} x{1}: {2} B {3:F2}ms", name, N, bytes, ms);
        if (!owned) { warmBytes += bytes; Check(bytes == 0, name + " allocation"); }
    }

    static byte[] Embed(byte[] data)
    {
        byte[] copy = new byte[data.Length + 13];
        Array.Copy(data, 0, copy, 7, data.Length);
        return copy;
    }

    static GoopDefinitionWire Def(ushort index, string name, ulong fingerprint)
    {
        byte[] bytes = Encoding.UTF8.GetBytes(name);
        return new GoopDefinitionWire { index = index, name = name, nameBytes = bytes,
            nameHash = W.Fnv1a(bytes, 0, bytes.Length), contentHash = fingerprint };
    }

    static void Table(List<GoopDefinitionWire> entries, GoopWireError expected, string label)
    {
        byte[] packet = W.BuildDefinitions(entries, Rev);
        bool good = expected == GoopWireError.None;
        Check(W.ValidateShape(packet, Rev) == good, label + " exact");
        Check(W.ValidateDefinitionsShape(Embed(packet), 7, packet.Length, Rev) == good, label + " range");
        List<GoopDefinitionWire> read;
        GoopWireError error;
        Check(W.ValidateDefinitions(packet, Rev, out read, out error) == good && error == expected
            && read.Count == (good ? entries.Count : 0), label + " decode/atomic");
        if (!good || read.Count != entries.Count) return;
        for (int i = 0; i < read.Count; i++)
            Check(read[i].index == i && read[i].contentHash == entries[i].contentHash
                && read[i].name == entries[i].name && read[i].nameHash == entries[i].nameHash
                && Convert.ToBase64String(entries[i].nameBytes) == Convert.ToBase64String(read[i].nameBytes),
                label + " entry");
        packet[W.DefinitionsHeaderSize + W.DefinitionEntryFixed] ^= 1;
        Check(read[0].nameBytes[0] == entries[0].nameBytes[0], label + " owned bytes");
    }

    static void Definitions()
    {
        string mixed = "\u6cb9\U0001f4a7";
        foreach (string name in new string[] { null, "", mixed, new string('x', 64), new string('y', 180), "\ud800" })
        {
            byte[] bytes = Encoding.UTF8.GetBytes(name ?? "");
            Check(W.StableStringHash(name) == (bytes.Length == 0 ? 1u : W.Fnv1a(bytes, 0, bytes.Length)), "UTF8 hash");
        }
        var defs = new List<GoopDefinitionWire> { Def(0, "oil", 1), Def(1, "oil", 0x100000001UL), Def(2, mixed, 1) };
        Table(defs, GoopWireError.None, "same name different fingerprint");
        defs[2].index = 0;
        Table(defs, GoopWireError.BadDefinitionIndex, "duplicate slot");
        defs[2].index = 3;
        Table(defs, GoopWireError.BadDefinitionIndex, "skipped slot");
        defs[2].index = 1; defs[1].index = 2;
        Table(defs, GoopWireError.BadDefinitionIndex, "swapped slots");
        defs.Clear();
        defs.Add(Def(0, "oil_13rlsyw", 7)); defs.Add(Def(1, "oil_06vkect", 7));
        Check(defs[0].nameHash == defs[1].nameHash, "FNV collision control");
        Table(defs, GoopWireError.None, "distinct colliding names");
        defs.Add(Def(2, defs[0].name, 7));
        Table(defs, GoopWireError.BadDefinitionIndex, "duplicate behind collision");
        defs.Clear();
        defs.Add(Def(0, "\ufffd", 7)); defs[0].nameBytes = new byte[] { 0xff };
        Table(defs, GoopWireError.None, "UTF8 replacement compatibility");
        defs.Add(Def(1, "\ufffd", 7));
        Table(defs, GoopWireError.BadDefinitionIndex, "same normalized identity");
        defs.Clear();
        for (ushort i = 0; i < W.MaxDefinitions; i++) defs.Add(Def(i, "goop_" + i, (ulong)i + 1));
        Table(defs, GoopWireError.None, "new floor/full table");
        byte[] packet = W.BuildDefinitions(defs, Rev), range = Embed(packet);
        Measure("name.hash", delegate { sink ^= W.StableStringHash(mixed); }, false);
        Measure("definitions.shape64", delegate {
            if (!W.ValidateDefinitionsShape(range, 7, packet.Length, Rev)) throw new Exception("shape");
        }, false);
        // The handler owns the resulting list, strings and original bytes; never pool or count these as scratch.
        Measure("definitions.owned64", delegate {
            GoopWireError error; List<GoopDefinitionWire> read;
            if (!W.ValidateDefinitions(packet, Rev, out read, out error) || read.Count != 64) throw new Exception("table");
            sink ^= read[63].nameHash;
        }, true);
    }

    static void Baseline()
    {
        var parts = new List<GoopChunkHash>();
        foreach (int count in new int[] { 0, 1, 2, 64, 4096, 128 })
        {
            parts.Clear();
            byte[] bytes = new byte[20 * count];
            for (int i = 0; i < count; i++)
            {
                // Caller order includes descending room IDs; it is not a global coordinate sort.
                GoopChunkHash p = new GoopChunkHash { chunkX = 7 - i / 4, chunkY = -9 + i / 4,
                    partIndex = (ushort)(i % 4), partCount = 4, revision = 0x80000001u,
                    payloadHash = (uint)(0xffffffffu - i) };
                parts.Add(p);
                int at = i * 20;
                W.WriteInt32(bytes, at, p.chunkX); W.WriteInt32(bytes, at + 4, p.chunkY);
                W.WriteUInt16(bytes, at + 8, p.partIndex); W.WriteUInt16(bytes, at + 10, p.partCount);
                W.WriteUInt32(bytes, at + 12, p.revision); W.WriteUInt32(bytes, at + 16, p.payloadHash);
            }
            Check(W.AggregateChunkHash(parts) == W.Fnv1a(bytes, 0, bytes.Length), "aggregate reference " + count);
        }
        uint hash = W.AggregateChunkHash(parts);
        Measure("aggregate.128", delegate {
            if (W.AggregateChunkHash(parts) != hash) throw new Exception("aggregate");
        }, false);
        var cell = new GoopCellRecord { sourceId = -1, stateFlags = GoopCellFlags.OnFire, friendlySource = true };
        var chunk = W.BuildChunk(8, 0, 1, 1, -2, 5, 0, 3, W.EncodeCellRun(cell, 3), Rev);
        GoopChunkWire parsed; GoopWireError error; List<GoopCellRecord> cells;
        Check(!W.ValidateChunk(chunk, Rev, 9, 1, out parsed, out cells, out error)
            && error == GoopWireError.StaleBaseline && cells.Count == 0, "stale baseline");
        Check(W.ValidateChunk(chunk, Rev, 8, 1, out parsed, out cells, out error) && cells.Count == 3
            && cells[2].friendlySource, "current baseline");
        var end = W.BuildBaselineEnd(8, hash, Rev);
        Check(!W.ValidateBaselineEnd(end, Rev, 9, hash, out error) && error == GoopWireError.StaleBaseline, "stale end");
        Check(W.ValidateBaselineEnd(end, Rev, 8, hash, out error), "current end");
        uint id, reported; ushort floor; int countApplied;
        Check(W.ValidateBaselineApplied(W.BuildBaselineRefused(8, 2, hash, Rev), Rev, out id, out floor,
            out countApplied, out reported, out error) && id == 8 && floor == 2 && reported == hash
            && W.IsBaselineRefusedCells(countApplied), "floor/refusal");
    }

    static void Ops()
    {
        var sent = new List<GoopOpWire>();
        for (byte k = 0; k <= W.OpKindMax; k++)
        {
            var op = new GoopOpWire { opId = (ulong)k + 1, tick = k, remainingTicks = 27, definitionIndex = (ushort)(k % 2),
                sourceCauseId = W.EncodeSourceCause(-42), friendlySource = (k & 1) != 0, suppressSplashes = (k & 2) != 0,
                kind = k, ax = -2, ay = 1, bx = W.IsCellKind(k) ? 0 : 1 };
            if (k == W.OpAddCell) op.bx = 0.5f;
            if (k == W.OpRing || k == W.OpRect) op.by = 3;
            if (W.IsLineKind(k)) op.cx = 2;
            sent.Add(op);
        }
        var read = new List<GoopOpWire>(14);
        uint seq; GoopWireError error;
        for (int i = 0; i < sent.Count; i++)
        {
            var one = W.BuildOps(sent.GetRange(i, 1), 70, 20, false, Rev);
            Check(W.TryReadOpsInto(one, Rev, 2, read, out seq, out error) && seq == 70 && read.Count == 1
                && read[0].Equals(sent[i]), "all fields kind " + i);
        }
        byte[] live = W.BuildOps(sent.GetRange(0, 14), 72, 20, false, Rev);
        byte[] replay = W.BuildSettleMarkers(1, 14, 60, 18, Rev);
        Check(live.Length == 16 + 14 * 44 && W.ValidateShape(live, Rev), "wire layout");
        byte[] bad = (byte[])live.Clone();
        W.WriteSingle(bad, W.OpsHeaderSize + 13 * W.OpRecordSize + 23, 1.5f);
        byte kind; ulong id; float x, y;
        Check(!W.ValidateOpsRange(Embed(bad), 7, bad.Length, Rev, 2, out error, out kind, out id, out x, out y)
            && error == GoopWireError.AreaOutOfRange && kind == 13 && id == 14 && x == 1.5f && y == 1, "last record diagnostic");
        byte[] legacy = (byte[])live.Clone();
        legacy[16 + 43] = 0; legacy[16 + 44 + 43] = 0x50;
        Check(W.TryReadOpsInto(legacy, Rev, null, read, out seq, out error) && !read[0].causeFormUnknown
            && read[1].causeFormUnknown && read[1].sourceCauseId == uint.MaxValue && !read[1].friendlySource
            && !read[1].suppressSplashes, "legacy and unknown cause");
        Measure("ops.live14", delegate {
            if (!W.TryReadOpsInto(live, Rev, null, read, out seq, out error) || seq != 72
                || read.Count != 14 || read[13].opId != 14) throw new Exception("live");
        }, false);
        Measure("ops.rollback+olderReplay14", delegate {
            if (W.TryReadOpsInto(bad, Rev, null, read, out seq, out error) || seq != 0 || read.Count != 0
                || error != GoopWireError.AreaOutOfRange) throw new Exception("partial batch");
            if (!W.TryReadOpsInto(replay, Rev, null, read, out seq, out error) || seq != 60 || read.Count != 14
                || read[13].remainingTicks != 0 || read[13].sourceCauseId != uint.MaxValue) throw new Exception("settle");
        }, false);
    }

    public static int Run()
    {
        Definitions(); Baseline(); Ops();
        Console.WriteLine("R8B checks={0} failures={1} iterations={2} warmBytes={3} wire=255 compat=411 CLR={4}",
            checks, failures, N, warmBytes, Environment.Version);
        return failures;
    }
}
'@

$csc = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
$dir = (New-Item -ItemType Directory -Path (Join-Path ([IO.Path]::GetTempPath()) ('.r8b-' + [guid]::NewGuid().ToString('N')))).FullName
$cs = Join-Path $dir 'R8B.cs'
$dll = Join-Path $dir 'R8B.dll'
$oldTemp, $oldTmp = $env:TEMP, $env:TMP
try {
    $env:TEMP = $env:TMP = $dir
    [IO.File]::WriteAllText($cs, $probe)
    & $csc /nologo /langversion:5 /target:library /optimize+ "/out:$dll" $wire $cs
    if ($LASTEXITCODE -ne 0) { throw "C# 5 compile failed: $LASTEXITCODE" }
    $assembly = [Reflection.Assembly]::Load([IO.File]::ReadAllBytes($dll))
    if ($assembly.GetType('R8BGoopWire', $true)::Run() -ne 0) { throw 'R8B GoopWire failed' }
} finally {
    $env:TEMP, $env:TMP = $oldTemp, $oldTmp
    foreach ($file in $dll, $cs) {
        if ([IO.File]::Exists($file)) { [IO.File]::Delete($file) }
    }
    [IO.Directory]::Delete($dir, $false)
}
