using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

// Ticket #235 (tests-only candidate A): offline fixture for the enemy/boss held-gun
// fire/reload/muzzle observation subset.  The PowerShell runner parses
// tests/gun-sync/cases.json, normalises the case into a TSV manifest, copies the read-only
// source inputs and then compiles this file with csc 4.0 / -langversion:5 (System.dll and
// System.Core.dll only).  This fixture never parses JSON and never touches Unity.
//
// Groups:
//   A  cases.json shape (the scripted-in manifest: 33 guns / 76 variant labels / 108
//      bindings with a unique (variant,gunId) key / class and reload distributions /
//      the 12 declaredUncovered entries).
//   B  action gates in tests/GunSyncFixtureActions.cs (host-only, tentacle and AIShooter
//      branches, conditional reload, input notes).
//   C  world/resource gates in the same file.
//   D  observer contract in tests/GunSyncFixtureObservers.cs (source-enemy-gun side,
//      25-column row, source-only columns, receiver-enemy-hierarchy only, no product
//      remoteGunVisuals read on that path).
//   E  event/note contract (reload timeout is UNCOVERED, action end does not claim PASS,
//      explicit NA reload note, EnemyGuid admission is this case only).
//   F  incremental coverage: the shared weapon-presentation gate is recorded by live
//      hash and compared with the PREREG value (never hardcoded), and the catalog still
//      has exactly 42 cases.
//
// Exit code 0 only when every check passes AND every negative control fails as expected.
// This fixture is not a product acceptance: productAcceptance is recorded false by the
// runner and the U1-U12 dimensions stay UNCOVERED.

internal static class EnemyGunPresentationTests
{
    private const string CaseId = "gun-sync/enemy-gun-events";

    private static readonly int[] FrozenGuns = new int[]
    {
        1, 2, 8, 9, 13, 15, 22, 30, 32, 35, 38, 42, 43, 49, 50, 51, 90, 93, 129, 183,
        202, 227, 299, 336, 346, 347, 355, 380, 472, 650, 668, 747, 751
    };

    private static readonly string[] UncoveredIds = new string[]
    {
        "U1", "U2", "U3", "U4", "U5", "U6", "U7", "U8", "U9", "U10", "U11", "U12"
    };

    private static readonly string[] TentacleOwnerVariants = new string[]
    {
        "owner-1-tentacle-middle-right", "owner-22-tentacle-upper-left",
        "owner-25-tentacle-bottom-left", "owner-30-tentacle-middle-left",
        "owner-48-tentacle-upper-right", "owner-70-tentacle-bottom-right"
    };

    // owner-N labels whose AIShooter explicitly disables gun reload (shouldUseGunReload=0).
    private static readonly string[] ReloadZeroOwnerVariants = new string[]
    {
        "owner-26-bulletshotgunman-blue", "owner-43-superspaceturtle-xtreme-synergy",
        "owner-47-superspaceturtle", "owner-51-payday-shoot", "owner-64-bulletshotgunman-west"
    };

    private static readonly string[] ExpectedInputs = new string[]
    {
        "tests/gun-sync/cases.json", "tests/GunSyncFixtureActions.cs",
        "tests/GunSyncFixtureObservers.cs", "tests/GunSyncFixture.cs",
        "tests/run_gun_sync_fixture.ps1", "tests/analyze_gun_sync_fixture.ps1",
        "tests/test_weapon_presentation.ps1"
    };

    private static readonly string[] FrozenColumns = new string[]
    {
        "utcTicks", "frame", "phase", "side", "gunId", "collection", "spriteId", "visible",
        "angle", "rootX", "rootY", "muzzleX", "muzzleY", "ammo", "clip", "charging",
        "reloading", "firing", "lightPresent", "lightEnabled", "lightIntensity", "lightX",
        "lightY", "handedness", "additionalHands"
    };

    private static readonly Regex FileLine = new Regex(
        "[A-Za-z0-9_]+\\.cs:[0-9]+(-[0-9]+)?", RegexOptions.CultureInvariant);

    private static readonly Regex Hex64 = new Regex("^[0-9A-Fa-f]{64}$", RegexOptions.CultureInvariant);

    private static List<string> currentFailures;
    private static bool emitting;

    private sealed class Binding
    {
        public string variant;
        public int gunId;
        public string enemyClass;
        public string enemyName;
        public int reload;
        public string identity;
        public string guidance;

        public Binding Copy()
        {
            Binding copy = new Binding();
            copy.variant = variant;
            copy.gunId = gunId;
            copy.enemyClass = enemyClass;
            copy.enemyName = enemyName;
            copy.reload = reload;
            copy.identity = identity;
            copy.guidance = guidance;
            return copy;
        }
    }

    private sealed class Uncovered
    {
        public string id;
        public string reason;
    }

    private sealed class Manifest
    {
        public string caseId = "?";
        public int issue = -1;
        public string ownerRoles = "";
        public bool enemyGuidAllowed;
        public bool nativeExecuted = true;
        public int gunCount = -1;
        public int variantCount = -1;
        public int bindingCount = -1;
        public int catalogCaseCount = -1;
        public string limitations = "";
        public string preregGate = "";
        public readonly List<int> guns = new List<int>();
        public readonly List<string> variants = new List<string>();
        public readonly List<Binding> bindings = new List<Binding>();
        public readonly List<Uncovered> uncovered = new List<Uncovered>();
        public readonly List<string> inputPaths = new List<string>();
        public readonly List<string> inputHashes = new List<string>();
        public readonly List<string> laneWrite = new List<string>();

        public Binding BindingFor(string variant, int gunId)
        {
            for (int i = 0; i < bindings.Count; i++)
            {
                Binding item = bindings[i];
                if (item.variant == variant && item.gunId == gunId) return item;
            }
            return null;
        }

        public string InputHash(string path)
        {
            for (int i = 0; i < inputPaths.Count; i++)
                if (inputPaths[i] == path) return i < inputHashes.Count ? inputHashes[i] : null;
            return null;
        }

        public static Manifest Parse(string text)
        {
            Manifest manifest = new Manifest();
            string[] lines = text.Replace("\r\n", "\n").Split('\n');
            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i];
                if (line.Length == 0) continue;
                string[] fields = line.Split('\t');
                if (fields.Length == 0) continue;
                string kind = fields[0];
                if (kind == "case" && fields.Length >= 9)
                {
                    manifest.caseId = fields[1];
                    manifest.issue = ParseInt(fields[2], -1);
                    manifest.ownerRoles = fields[3];
                    manifest.enemyGuidAllowed = fields[4] == "true";
                    manifest.nativeExecuted = fields[5] != "false";
                    manifest.gunCount = ParseInt(fields[6], -1);
                    manifest.variantCount = ParseInt(fields[7], -1);
                    manifest.bindingCount = ParseInt(fields[8], -1);
                }
                else if (kind == "catalog" && fields.Length >= 2)
                {
                    manifest.catalogCaseCount = ParseInt(fields[1], -1);
                }
                else if (kind == "gun" && fields.Length >= 2)
                {
                    manifest.guns.Add(ParseInt(fields[1], -1));
                }
                else if (kind == "variant" && fields.Length >= 2)
                {
                    manifest.variants.Add(fields[1]);
                }
                else if (kind == "binding" && fields.Length >= 8)
                {
                    Binding binding = new Binding();
                    binding.variant = fields[1];
                    binding.gunId = ParseInt(fields[2], -1);
                    binding.enemyClass = fields[3];
                    binding.enemyName = fields[4];
                    binding.reload = ParseInt(fields[5], -2);
                    binding.identity = fields[6];
                    binding.guidance = fields[7];
                    manifest.bindings.Add(binding);
                }
                else if (kind == "declaredUncovered" && fields.Length >= 3)
                {
                    Uncovered item = new Uncovered();
                    item.id = fields[1];
                    item.reason = fields[2];
                    manifest.uncovered.Add(item);
                }
                else if (kind == "limitations" && fields.Length >= 2)
                {
                    manifest.limitations = fields[1];
                }
                else if (kind == "input" && fields.Length >= 3)
                {
                    manifest.inputPaths.Add(fields[1]);
                    manifest.inputHashes.Add(fields[2]);
                }
                else if (kind == "prereg-shared-gate" && fields.Length >= 2)
                {
                    manifest.preregGate = fields[1];
                }
                else if (kind == "lane-write" && fields.Length >= 3)
                {
                    for (int fieldIndex = 2; fieldIndex < fields.Length; fieldIndex++)
                        manifest.laneWrite.Add(fields[fieldIndex]);
                }
            }
            return manifest;
        }
    }

    private sealed class TextSet
    {
        public string actions = "";
        public string observers = "";
        public string fixture = "";
        public string runner = "";
        public string directory = "";

        public static TextSet Load(string inputsDirectory)
        {
            TextSet texts = new TextSet();
            texts.directory = inputsDirectory;
            texts.actions = ReadInput(inputsDirectory, "GunSyncFixtureActions.cs");
            texts.observers = ReadInput(inputsDirectory, "GunSyncFixtureObservers.cs");
            texts.fixture = ReadInput(inputsDirectory, "GunSyncFixture.cs");
            texts.runner = ReadInput(inputsDirectory, "run_gun_sync_fixture.ps1");
            return texts;
        }
    }

    private static int ParseInt(string text, int fallback)
    {
        int value;
        if (int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out value)) return value;
        return fallback;
    }

    private static string ReadInput(string directory, string name)
    {
        return File.ReadAllText(Path.Combine(directory, name), Encoding.UTF8);
    }

    private static void Check(string group, string name, bool condition)
    {
        if (!condition)
        {
            currentFailures.Add(group + "." + name);
            if (emitting) Console.WriteLine("CHECK\t" + group + "\t" + name + "\tFAIL");
            return;
        }
        if (emitting) Console.WriteLine("CHECK\t" + group + "\t" + name + "\tPASS");
    }

    private static int CountOccurrences(string text, string token)
    {
        if (text == null || token == null || token.Length == 0) return 0;
        int count = 0;
        int index = 0;
        while (true)
        {
            index = text.IndexOf(token, index, StringComparison.Ordinal);
            if (index < 0) return count;
            count++;
            index += token.Length;
        }
    }

    private static string ExtractMethod(string text, string signature)
    {
        if (text == null) return null;
        int start = text.IndexOf(signature, StringComparison.Ordinal);
        if (start < 0) return null;
        int end = text.IndexOf("\n    private ", start + signature.Length, StringComparison.Ordinal);
        if (end < 0) end = text.Length;
        return text.Substring(start, end - start);
    }

    private static bool AllTokensInOrder(string text, string startToken, string[] tokens)
    {
        if (text == null) return false;
        int start = text.IndexOf(startToken, StringComparison.Ordinal);
        if (start < 0) return false;
        int cursor = start;
        for (int i = 0; i < tokens.Length; i++)
        {
            int found = text.IndexOf(tokens[i], cursor, StringComparison.Ordinal);
            if (found < 0) return false;
            cursor = found + tokens[i].Length;
        }
        return true;
    }

    private static List<string> RunAll(Manifest manifest, TextSet texts, bool emit)
    {
        emitting = emit;
        currentFailures = new List<string>();
        CheckA(manifest);
        CheckB(texts);
        CheckC(texts);
        CheckD(texts);
        CheckE(texts);
        CheckF(manifest, texts);
        emitting = false;
        return currentFailures;
    }

    private static List<string> RunText(TextSet texts, bool emit)
    {
        emitting = emit;
        currentFailures = new List<string>();
        CheckB(texts);
        CheckC(texts);
        CheckD(texts);
        CheckE(texts);
        emitting = false;
        return currentFailures;
    }

    private static void CheckA(Manifest m)
    {
        Check("A", "A1-case-identity", m.caseId == CaseId && m.issue == 235 && m.ownerRoles == "A"
            && m.enemyGuidAllowed && !m.nativeExecuted);
        Check("A", "A2-gun-set", m.guns.Count == 33 && m.gunCount == 33 && GunSetMatches(m));
        Check("A", "A3-variant-labels", m.variants.Count == 76 && m.variantCount == 76
            && VariantLabelsMatch(m));
        Check("A", "A4-binding-shape", m.bindings.Count == 108 && m.bindingCount == 108
            && BindingShapeMatches(m));
        Check("A", "A5-distributions", DistributionsMatch(m));
        Check("A", "A6-gun38-owner-reuse", CountGun38OwnerBindings(m) == 23);
        Check("A", "A7-no-orphans", NoOrphans(m));
        Check("A", "A8-limitations", m.limitations.Length > 0
            && m.limitations.IndexOf("75", StringComparison.Ordinal) >= 0
            && m.limitations.IndexOf("owner", StringComparison.Ordinal) >= 0);
        Check("A", "A9-declared-uncovered", DeclaredUncoveredMatches(m));
    }

    private static bool GunSetMatches(Manifest m)
    {
        if (m.guns.Count != FrozenGuns.Length) return false;
        List<int> sorted = new List<int>(m.guns);
        sorted.Sort();
        for (int i = 0; i < FrozenGuns.Length; i++)
            if (sorted[i] != FrozenGuns[i]) return false;
        return true;
    }

    private static bool VariantLabelsMatch(Manifest m)
    {
        if (m.variants.Count != 76) return false;
        if (m.variants[0] != "default") return false;
        List<string> seen = new List<string>();
        for (int owner = 0; owner <= 74; owner++)
        {
            string prefix = "owner-" + owner.ToString(CultureInfo.InvariantCulture) + "-";
            string match = null;
            for (int i = 1; i < m.variants.Count; i++)
            {
                if (m.variants[i].StartsWith(prefix, StringComparison.Ordinal))
                {
                    if (match != null) return false;
                    match = m.variants[i];
                }
            }
            if (match == null) return false;
            if (seen.Contains(match)) return false;
            seen.Add(match);
        }
        return seen.Count == 75;
    }

    private static bool BindingShapeMatches(Manifest m)
    {
        if (m.bindings.Count != 108) return false;
        List<string> keys = new List<string>();
        for (int i = 0; i < m.bindings.Count; i++)
        {
            Binding b = m.bindings[i];
            if (!m.guns.Contains(b.gunId)) return false;
            if (b.enemyClass != "AIShooter" && b.enemyClass != "BeholsterTentacleController") return false;
            if (b.identity == null || !b.identity.StartsWith("CAB-", StringComparison.Ordinal)
                || b.identity.Length <= 4) return false;
            if (b.guidance == null || b.guidance.Length == 0) return false;
            bool failClosed = b.guidance.IndexOf("不臆造", StringComparison.Ordinal) >= 0
                || b.guidance.IndexOf("GetOrLoadBy", StringComparison.Ordinal) >= 0;
            if (!failClosed) return false;
            string key = b.variant + "/" + b.gunId.ToString(CultureInfo.InvariantCulture);
            if (keys.Contains(key)) return false;
            keys.Add(key);
        }
        return keys.Count == 108;
    }

    private static int CountClass(Manifest m, string enemyClass)
    {
        int count = 0;
        for (int i = 0; i < m.bindings.Count; i++)
            if (m.bindings[i].enemyClass == enemyClass) count++;
        return count;
    }

    private static int CountReload(Manifest m, int reload)
    {
        int count = 0;
        for (int i = 0; i < m.bindings.Count; i++)
            if (m.bindings[i].reload == reload) count++;
        return count;
    }

    private static bool DistributionsMatch(Manifest m)
    {
        if (CountClass(m, "AIShooter") != 98) return false;
        if (CountClass(m, "BeholsterTentacleController") != 10) return false;
        if (CountReload(m, 1) != 89 || CountReload(m, 0) != 9 || CountReload(m, -1) != 10) return false;
        // reload=0 set: five named owners plus the default variant on guns 1/299/650/747.
        List<string> zero = new List<string>();
        for (int i = 0; i < m.bindings.Count; i++)
        {
            Binding b = m.bindings[i];
            if (b.reload != 0) continue;
            zero.Add(b.variant + "/" + b.gunId.ToString(CultureInfo.InvariantCulture));
        }
        if (zero.Count != 9) return false;
        string[] expectedZero = new string[]
        {
            "owner-26-bulletshotgunman-blue/1", "owner-43-superspaceturtle-xtreme-synergy/747",
            "owner-47-superspaceturtle/299", "owner-51-payday-shoot/650",
            "owner-64-bulletshotgunman-west/1", "default/1", "default/299", "default/650",
            "default/747"
        };
        for (int i = 0; i < expectedZero.Length; i++)
            if (!zero.Contains(expectedZero[i])) return false;
        // Ten tentacle bindings, all -1: six owner variants and four default guns.
        int tentacle = 0;
        List<string> tentacleOwners = new List<string>();
        List<int> tentacleDefaultGuns = new List<int>();
        for (int i = 0; i < m.bindings.Count; i++)
        {
            Binding b = m.bindings[i];
            if (b.enemyClass != "BeholsterTentacleController") continue;
            tentacle++;
            if (b.reload != -1) return false;
            if (b.variant == "default") tentacleDefaultGuns.Add(b.gunId);
            else if (!tentacleOwners.Contains(b.variant)) tentacleOwners.Add(b.variant);
        }
        if (tentacle != 10 || tentacleOwners.Count != 6 || tentacleDefaultGuns.Count != 4) return false;
        for (int i = 0; i < TentacleOwnerVariants.Length; i++)
            if (!tentacleOwners.Contains(TentacleOwnerVariants[i])) return false;
        int[] defaultTentacleGuns = new int[] { 30, 32, 90, 129 };
        for (int i = 0; i < defaultTentacleGuns.Length; i++)
            if (!tentacleDefaultGuns.Contains(defaultTentacleGuns[i])) return false;
        return true;
    }

    private static int CountGun38OwnerBindings(Manifest m)
    {
        int count = 0;
        for (int i = 0; i < m.bindings.Count; i++)
            if (m.bindings[i].gunId == 38 && m.bindings[i].variant != "default") count++;
        return count;
    }

    private static bool NoOrphans(Manifest m)
    {
        // Each (variant,gunId) appears exactly once; each variant label carries the expected
        // number of bindings (default 33, owner-N 1); every gun is referenced at least once.
        for (int i = 0; i < m.variants.Count; i++)
        {
            int count = 0;
            for (int j = 0; j < m.bindings.Count; j++)
                if (m.bindings[j].variant == m.variants[i]) count++;
            if (m.variants[i] == "default")
            {
                if (count != 33) return false;
            }
            else if (count != 1) return false;
        }
        for (int i = 0; i < m.guns.Count; i++)
        {
            bool referenced = false;
            for (int j = 0; j < m.bindings.Count; j++)
                if (m.bindings[j].gunId == m.guns[i]) { referenced = true; break; }
            if (!referenced) return false;
        }
        return true;
    }

    private static bool DeclaredUncoveredMatches(Manifest m)
    {
        if (m.uncovered.Count != 12) return false;
        List<string> ids = new List<string>();
        for (int i = 0; i < m.uncovered.Count; i++)
        {
            Uncovered item = m.uncovered[i];
            if (item.id == null || item.reason == null || item.reason.Length == 0) return false;
            if (!FileLine.IsMatch(item.reason)) return false;
            if (item.reason.IndexOf("PASS", StringComparison.Ordinal) >= 0) return false;
            if (item.reason.IndexOf("已同步", StringComparison.Ordinal) >= 0) return false;
            if (ids.Contains(item.id)) return false;
            ids.Add(item.id);
        }
        for (int i = 0; i < UncoveredIds.Length; i++)
            if (!ids.Contains(UncoveredIds[i])) return false;
        return true;
    }

    private static void CheckB(TextSet t)
    {
        string actions = t.actions;
        Check("B", "B1-host-only-gate", actions.IndexOf(
            "Require(role == \"A\" && actionTargets.Length == 1", StringComparison.Ordinal) >= 0);
        Check("B", "B2-tentacle-branch", actions.IndexOf("selected.StartFiring();", StringComparison.Ordinal) >= 0
            && actions.IndexOf("selected.CeaseAttack();", StringComparison.Ordinal) >= 0
            && actions.IndexOf("candidate.GunId == request.gunId", StringComparison.Ordinal) >= 0
            && actions.IndexOf("Beholster tentacle resource has no shouldUseGunReload", StringComparison.Ordinal) >= 0);
        Check("B", "B3-aishooter-branch", actions.IndexOf("shooter.CurrentGun != null", StringComparison.Ordinal) >= 0
            && actions.IndexOf("nativeGun.PickupObjectId == request.gunId", StringComparison.Ordinal) >= 0
            && actions.IndexOf("shooter.ContinueShoot(", StringComparison.Ordinal) >= 0
            && actions.IndexOf("nativeGun.CeaseAttack(false, null)", StringComparison.Ordinal) >= 0);
        Check("B", "B4-reload-gate-and-notes",
            actions.IndexOf("if (shooter.shouldUseGunReload)", StringComparison.Ordinal) >= 0
            && actions.IndexOf("shooter.Reload();", StringComparison.Ordinal) >= 0
            && CountOccurrences(actions, "\"input-enemy-gun\"") == 2
            && CountOccurrences(actions, "\"input-enemy-reload\"") == 1);
    }

    private static void CheckC(TextSet t)
    {
        string actions = t.actions;
        Check("C", "C1-enemy-database-both-paths",
            actions.IndexOf("EnemyDatabase.GetOrLoadByName", StringComparison.Ordinal) >= 0
            && actions.IndexOf("EnemyDatabase.GetOrLoadByGuid", StringComparison.Ordinal) >= 0);
        Check("C", "C2-fail-closed-guid-note", actions.IndexOf(
            "Enemy owner not resolvable; supply its actual enemyGuid", StringComparison.Ordinal) >= 0);
        Check("C", "C3-tentacle-enumeration", actions.IndexOf(
            "GetComponentsInChildren<BeholsterTentacleController>(true)", StringComparison.Ordinal) >= 0);
        Check("C", "C4-single-target-purpose",
            actions.IndexOf("actionTargets.Length == 1", StringComparison.Ordinal) >= 0
            && actions.IndexOf("purposes.Add(\"enemy-gun-owner\")", StringComparison.Ordinal) >= 0);
        Check("C", "C5-aishooter-identity-triple",
            actions.IndexOf("equippedGunId == request.gunId", StringComparison.Ordinal) >= 0
            && actions.IndexOf("shooter.shouldUseGunReload == (actionBinding.shouldUseGunReload == 1)", StringComparison.Ordinal) >= 0
            && actions.IndexOf("String.Equals(prefab.name, actionBinding.enemyName, StringComparison.OrdinalIgnoreCase)", StringComparison.Ordinal) >= 0);
    }

    private static void CheckD(TextSet t)
    {
        string observers = t.observers;
        string writeVisual = ExtractMethod(observers, "private void WriteVisual(");
        string sampleReceiver = ExtractMethod(observers, "private void SampleReceiver()");
        string enemyBranch = null;
        if (sampleReceiver != null)
        {
            int branchStart = sampleReceiver.IndexOf("if (request.caseId == \"gun-sync/enemy-gun-events\")", StringComparison.Ordinal);
            int branchEnd = sampleReceiver.IndexOf("int slot = request.ownerRole", StringComparison.Ordinal);
            if (branchStart >= 0 && branchEnd > branchStart)
                enemyBranch = sampleReceiver.Substring(branchStart, branchEnd - branchStart);
        }
        Check("D", "D1-source-sample-call", observers.IndexOf(
            "SampleNativeGun(gun, \"source-enemy-gun\")", StringComparison.Ordinal) >= 0);
        bool signatureOk = writeVisual != null && writeVisual.IndexOf(
            "private void WriteVisual(", StringComparison.Ordinal) == 0;
        int parameters = -1;
        if (signatureOk)
        {
            int open = writeVisual.IndexOf('(');
            int close = writeVisual.IndexOf(')', open + 1);
            if (close > open)
            {
                string between = writeVisual.Substring(open + 1, close - open - 1);
                parameters = 1 + CountOccurrences(between, ",");
            }
        }
        Check("D", "D2-writevisual-15-params-25-columns",
            parameters == 15 && writeVisual != null && AllTokensInOrder(observers, "visuals.WriteLine(", FrozenColumns));
        Check("D", "D3-source-only-columns", writeVisual != null
            && CountOccurrences(writeVisual, "(source ?") == 7
            && writeVisual.IndexOf("(source ? F(muzzle.x) : \"NA\")", StringComparison.Ordinal) >= 0
            && writeVisual.IndexOf("(source ? ammo.ToString() : \"NA\")", StringComparison.Ordinal) >= 0
            && writeVisual.IndexOf("(source ? firing.ToString() : \"NA\")", StringComparison.Ordinal) >= 0);
        Check("D", "D4-receiver-enemy-hierarchy", observers.IndexOf(
            "SampleChildren(target.gameObject, \"receiver-enemy-hierarchy\")", StringComparison.Ordinal) >= 0);
        Check("D", "D5-receiver-does-not-read-product-map",
            enemyBranch != null && enemyBranch.IndexOf("remoteGunVisuals", StringComparison.Ordinal) < 0
            && observers.IndexOf("remoteGunVisuals", StringComparison.Ordinal) >= 0);
        Check("D", "D6-child-signals-and-change-log",
            observers.IndexOf("\"anim:\"", StringComparison.Ordinal) >= 0
            && observers.IndexOf("\"particles:\"", StringComparison.Ordinal) >= 0
            && observers.IndexOf("\"sprite:\"", StringComparison.Ordinal) >= 0
            && observers.IndexOf("lastChildren", StringComparison.Ordinal) >= 0
            && observers.IndexOf("\"visual-children\"", StringComparison.Ordinal) >= 0);
    }

    private static void CheckE(TextSet t)
    {
        string actions = t.actions;
        Check("E", "E1-reload-timeout-uncovered", actions.IndexOf(
            "Uncovered(\"Native reload has not ended inside the sample window", StringComparison.Ordinal) >= 0);
        Check("E", "E2-action-end-no-product-pass", actions.IndexOf(
            "inspect native observations", StringComparison.Ordinal) >= 0);
        Check("E", "E3-explicit-na-reload", actions.IndexOf(
            "Selected AIShooter explicitly disables gun reload.", StringComparison.Ordinal) >= 0
            && actions.IndexOf("Note(\"na\"", StringComparison.Ordinal) >= 0);
        Check("E", "E4-input-note-content",
            actions.IndexOf("native StartFiring/Update/CeaseAttack", StringComparison.Ordinal) >= 0
            && actions.IndexOf("native AIShooter path", StringComparison.Ordinal) >= 0
            && actions.IndexOf("Note(\"input-enemy-gun\"", StringComparison.Ordinal) >= 0
            && actions.IndexOf("Note(\"input-enemy-reload\"", StringComparison.Ordinal) >= 0);
        Check("E", "E5-enemyguid-admission-only-here", t.runner.IndexOf(
            "EnemyGuid is only for enemy-gun-events.", StringComparison.Ordinal) >= 0);
    }

    private static void CheckF(Manifest m, TextSet t)
    {
        // F1 is record-only for the PREREG value (no pass/fail on the recorded base hash);
        // the live hash is independently recomputed from the copied input so a tampered
        // manifest or input copy fails the check without hardcoding any SHA.
        string sharedGate = m.InputHash("tests/test_weapon_presentation.ps1");
        string recomputed = null;
        if (t.directory != null && t.directory.Length > 0 && sharedGate != null)
            recomputed = Sha256Hex(Path.Combine(t.directory, "test_weapon_presentation.ps1"));
        Check("F", "F1-shared-gate-record-only",
            sharedGate != null && Hex64.IsMatch(sharedGate)
            && m.preregGate != null && Hex64.IsMatch(m.preregGate)
            && recomputed != null && recomputed == sharedGate);
        bool inputsOk = m.inputPaths.Count >= ExpectedInputs.Length;
        for (int i = 0; i < ExpectedInputs.Length; i++)
        {
            string hash = m.InputHash(ExpectedInputs[i]);
            if (hash == null || !Hex64.IsMatch(hash)) inputsOk = false;
        }
        Check("F", "F2-catalog-and-lane-files",
            m.catalogCaseCount == 42 && m.laneWrite.Count == 2
            && m.laneWrite.Contains("tests/EnemyGunPresentationTests.cs")
            && m.laneWrite.Contains("tests/test_enemy_gun_presentation.ps1")
            && inputsOk);
    }

    private static List<string> Lines(string text)
    {
        string[] split = text.Replace("\r\n", "\n").Split('\n');
        List<string> lines = new List<string>();
        for (int i = 0; i < split.Length; i++)
        {
            if (split[i].Length == 0) continue;
            lines.Add(split[i]);
        }
        return lines;
    }

    private static string Sha256Hex(string path)
    {
        using (FileStream stream = File.OpenRead(path))
        using (SHA256 sha = SHA256.Create())
        {
            byte[] hash = sha.ComputeHash(stream);
            StringBuilder builder = new StringBuilder(hash.Length * 2);
            for (int i = 0; i < hash.Length; i++)
                builder.Append(hash[i].ToString("X2", CultureInfo.InvariantCulture));
            return builder.ToString();
        }
    }

    private static string Join(List<string> lines)
    {
        StringBuilder builder = new StringBuilder();
        for (int i = 0; i < lines.Count; i++)
        {
            builder.Append(lines[i]);
            builder.Append('\n');
        }
        return builder.ToString();
    }

    private static string MutateManifest(string text, int kind)
    {
        List<string> lines = Lines(text);
        if (kind == 1)
        {
            for (int i = lines.Count - 1; i >= 0; i--)
            {
                if (lines[i].StartsWith("binding\t", StringComparison.Ordinal))
                {
                    lines.RemoveAt(i);
                    break;
                }
            }
        }
        else if (kind == 2)
        {
            string first = null;
            for (int i = 0; i < lines.Count; i++)
            {
                if (lines[i].StartsWith("binding\t", StringComparison.Ordinal)) { first = lines[i]; break; }
            }
            for (int i = lines.Count - 1; i >= 0; i--)
            {
                if (lines[i].StartsWith("binding\t", StringComparison.Ordinal)) { lines[i] = first; break; }
            }
        }
        else if (kind == 3 || kind == 4 || kind == 5)
        {
            for (int i = 0; i < lines.Count; i++)
            {
                if (!lines[i].StartsWith("binding\t", StringComparison.Ordinal)) continue;
                string[] fields = lines[i].Split('\t');
                if (fields.Length < 8) continue;
                if (kind == 3)
                {
                    fields[3] = "AIShooterX";
                    lines[i] = JoinFields(fields);
                    break;
                }
                if (kind == 4 && fields[5] == "1")
                {
                    fields[5] = "2";
                    lines[i] = JoinFields(fields);
                    break;
                }
                if (kind == 5 && fields[3] == "BeholsterTentacleController")
                {
                    fields[3] = "AIShooter";
                    lines[i] = JoinFields(fields);
                    break;
                }
            }
        }
        else if (kind == 6 || kind == 7)
        {
            for (int i = 0; i < lines.Count; i++)
            {
                string[] fields = lines[i].Split('\t');
                if (kind == 6 && fields[0] == "case" && fields.Length >= 6)
                {
                    fields[5] = "true";
                    lines[i] = JoinFields(fields);
                    break;
                }
                if (kind == 7 && fields[0] == "declaredUncovered" && fields.Length >= 3 && fields[1] == "U10")
                {
                    fields[2] = "PASS";
                    lines[i] = JoinFields(fields);
                    break;
                }
            }
        }
        return Join(lines);
    }

    private static string JoinFields(string[] fields)
    {
        StringBuilder builder = new StringBuilder();
        for (int i = 0; i < fields.Length; i++)
        {
            if (i > 0) builder.Append('\t');
            builder.Append(fields[i]);
        }
        return builder.ToString();
    }

    private static TextSet MutateText(TextSet source, int kind)
    {
        TextSet copy = new TextSet();
        copy.actions = source.actions;
        copy.observers = source.observers;
        copy.fixture = source.fixture;
        copy.runner = source.runner;
        if (kind == 6)
        {
            copy.actions = copy.actions.Replace("\"input-enemy-gun\"", "\"input-removed\"");
            copy.actions = copy.actions.Replace("\"input-enemy-reload\"", "\"input-removed\"");
        }
        else if (kind == 7)
        {
            copy.observers = copy.observers.Replace(
                "foreach (AIActor target in actionTargets)",
                "if (remoteGunVisuals != null) { }\n                foreach (AIActor target in actionTargets)");
        }
        else if (kind == 9)
        {
            copy.observers = copy.observers.Replace(
                "(source ? ammo.ToString() : \"NA\")", "ammo.ToString()");
        }
        else if (kind == 10)
        {
            copy.actions = copy.actions.Replace(
                "Require(role == \"A\" && actionTargets.Length == 1",
                "Require(role == \"B\" && actionTargets.Length == 1");
        }
        return copy;
    }

    private static bool AnyFailureIn(List<string> failures, string namePrefix)
    {
        // failures are recorded as "<group>.<check-name>"; compare the check-name prefix.
        for (int i = 0; i < failures.Count; i++)
        {
            string name = failures[i];
            int dot = name.IndexOf('.');
            if (dot >= 0) name = name.Substring(dot + 1);
            if (name == namePrefix || name.StartsWith(namePrefix + "-", StringComparison.Ordinal)) return true;
        }
        return false;
    }

    private static int RunTextOnly(string inputsDirectory)
    {
        TextSet texts = TextSet.Load(inputsDirectory);
        List<string> baseline = RunText(texts, false);
        int weak = 0;
        weak += RunTextNegative(texts, 6, "6-remove-input-notes", "B4");
        weak += RunTextNegative(texts, 7, "7-receiver-reads-product-map", "D5");
        weak += RunTextNegative(texts, 9, "9-remove-source-conditionals", "D3");
        weak += RunTextNegative(texts, 10, "10-host-gate-to-b", "B1");
        if (baseline.Count != 0 || weak != 0)
        {
            Console.WriteLine("SUMMARY\ttextBaselineFailures=" + baseline.Count + "\tweak=" + weak);
            return 1;
        }
        Console.WriteLine("SUMMARY\ttextBaselineFailures=0\tweak=0");
        return 0;
    }

    private static int RunTextNegative(TextSet originals, int kind, string name, string expectedGroup)
    {
        TextSet mutated = MutateText(originals, kind);
        List<string> fails = RunText(mutated, false);
        bool hit = AnyFailureIn(fails, expectedGroup);
        Console.WriteLine("NEGCTL\t" + name + "\t" + (hit ? "FAIL" : "PASS"));
        return hit ? 0 : 1;
    }

    private static int RunNegative(string manifestText, TextSet originals, string name, string expectedGroup)
    {
        Manifest mutated = Manifest.Parse(manifestText);
        List<string> fails = RunAll(mutated, originals, false);
        bool hit = AnyFailureIn(fails, expectedGroup);
        Console.WriteLine("NEGCTL\t" + name + "\t" + (hit ? "FAIL" : "PASS"));
        return hit ? 0 : 1;
    }

    private static int Main(string[] args)
    {
        if (args.Length == 2 && args[0] == "--negatives-only")
            return RunTextOnly(args[1]);
        if (args.Length != 2)
        {
            Console.WriteLine("USAGE\t<manifest.txt> <inputs-dir> | --negatives-only <inputs-dir>");
            return 2;
        }
        string manifestText = File.ReadAllText(args[0], Encoding.UTF8);
        TextSet texts = TextSet.Load(args[1]);
        Manifest manifest = Manifest.Parse(manifestText);
        List<string> failures = RunAll(manifest, texts, true);
        int weak = 0;

        weak += RunNegative(MutateManifest(manifestText, 1), texts, "1-drop-binding", "A4");
        weak += RunNegative(MutateManifest(manifestText, 2), texts, "2-duplicate-binding-key", "A4");
        weak += RunNegative(MutateManifest(manifestText, 3), texts, "3-bad-enemy-class", "A4");
        weak += RunNegative(MutateManifest(manifestText, 4), texts, "4-reload-two", "A5");
        weak += RunNegative(MutateManifest(manifestText, 5), texts, "5-tentacle-as-aishooter", "A5");

        bool nativeExecutedHit = AnyFailureIn(
            RunAll(Manifest.Parse(MutateManifest(manifestText, 6)), texts, false), "A1");
        bool passReasonHit = AnyFailureIn(
            RunAll(Manifest.Parse(MutateManifest(manifestText, 7)), texts, false), "A9");
        bool nativeMarkHit = nativeExecutedHit && passReasonHit;
        Console.WriteLine("NEGCTL\t8-native-marked-pass\t" + (nativeMarkHit ? "FAIL" : "PASS"));
        if (!nativeMarkHit) weak++;

        weak += RunTextNegative(texts, 6, "6-remove-input-notes", "B4");
        weak += RunTextNegative(texts, 7, "7-receiver-reads-product-map", "D5");
        weak += RunTextNegative(texts, 9, "9-remove-source-conditionals", "D3");
        weak += RunTextNegative(texts, 10, "10-host-gate-to-b", "B1");

        Console.WriteLine("SUMMARY\tchecks=" + (failures.Count > 0 ? "with-failures" : "all-pass")
            + "\tbaselineFailures=" + failures.Count + "\tweak=" + weak);
        if (failures.Count != 0 || weak != 0) return 1;
        return 0;
    }
}
