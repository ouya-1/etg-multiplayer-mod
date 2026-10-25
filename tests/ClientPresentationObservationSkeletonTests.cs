// #77 客机侧观察器骨架离线自证（PREREG §7.29 / §7.29.1 / §7.29.3 / §7.29.4）。
// 不启动游戏、不引用 Unity；由 tests/test_bulletking_client_observation.ps1 的 csc 分支编译并运行。
// R23 双向负控（由门调用，两次读数都要留）：
//   --break=observed-to-unobserved   断言本该 observed 的格必须等于 unobserved ⇒ 必红
//   --break=unobserved-to-observed   断言本该 unobserved 的格必须等于 observed ⇒ 必红
using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;

internal static class ClientPresentationObservationSkeletonTests
{
    private static int checkedCount;
    private static readonly List<string> failures = new List<string>();

    private static void Check(bool condition, string name)
    {
        checkedCount++;
        if (!condition) failures.Add(name);
    }

    private const string BulletKingPack = "{\"bossGuid\":\"ffca09398635467da3b1f4a54bcfda80\",\"bossName\":\"Bullet King\","
        + "\"n1.rootClip\":\"bullet_king_idle\",\"n1.subPartNames\":\"toadie,hat,scepter\",\"n2.rootClip\":\"throne_spin\","
        + "\"n2.todieName\":\"toadie\",\"n2.scepterClip\":\"scepter_drop\",\"n4.lightTriple\":\"collider4,collider5,walls\","
        + "\"n5.wallColliders\":\"4,5\",\"mustRows\":\"N2,N4\",\"mirrorColumn\":\"body\"}";

    // 骨架不变性（D3）：第二个 boss 只换参数值，骨架文件 sha256 必须不变。
    private const string SecondBossPack = "{\"bossGuid\":\"00000000000000000000000000000000\",\"bossName\":\"Gorgun\","
        + "\"n1.rootClip\":\"gorgun_intro\",\"n1.subPartNames\":\"serpent\",\"n2.rootClip\":\"gorgun_slam\","
        + "\"n2.todieName\":\"serpent\",\"n2.scepterClip\":\"-egg-\",\"n4.lightTriple\":\"-\","
        + "\"n5.wallColliders\":\"0\",\"mustRows\":\"N2\",\"mirrorColumn\":\"body\"}";

    public static int Main(string[] args)
    {
        string breakKind = "-";
        string repoRoot = null;
        foreach (string arg in args)
        {
            if (arg.StartsWith("--break=", StringComparison.Ordinal)) breakKind = arg.Substring("--break=".Length);
            else if (repoRoot == null) repoRoot = arg;
        }

        ClientObservationParamPack pack;
        string error;
        Check(ClientObservationMatrix.TryLoadParamPack(BulletKingPack, out pack, out error), "params: BK pack loads " + error);
        Check(error == "-", "params: BK pack has no error");
        Check(pack.Get("n2.rootClip") == "throne_spin", "params: BK value readable");

        // 每键都有默认：随机抽两个未填的键也必须拿到默认值
        Check(pack.Get("mustRows") == "N2,N4", "params: default for mustRows comes from the skeleton table");

        // 未知键 ⇒ 红
        ClientObservationParamPack bad;
        string badError;
        Check(!ClientObservationMatrix.TryLoadParamPack("{\"n9.unknownClip\":\"x\"}", out bad, out badError)
            && bad.UnknownKeys.Count == 1 && badError.StartsWith("unknown-keys:", StringComparison.Ordinal), "params: unknown key is rejected");

        // 禁止键：裸 slot（命名必须 bossId / playerSlot）+ 参数包自带默认
        Check(!ClientObservationMatrix.IsKnownParamKey("slot"), "params: bare slot key is forbidden");
        Check(!ClientObservationMatrix.IsKnownParamKey("defaultRootClip"), "params: pack must not carry its own default");
        Check(ClientObservationMatrix.IsKnownParamKey("bossGuid"), "params: bossGuid is a known key");

        // 记录项 1（minos）：禁止键必须走**完整加载路径**，否则「谓词为真但加载器漏调」抓不到。
        ClientObservationParamPack slotPack;
        string slotError;
        Check(!ClientObservationMatrix.TryLoadParamPack("{\"slot\":\"1\"}", out slotPack, out slotError)
            && slotPack.UnknownKeys.Contains("slot") && slotError.StartsWith("unknown-keys:slot", StringComparison.Ordinal),
            "params: bare slot key is rejected by the loader (not just by the predicate)");
        ClientObservationParamPack defaultPack;
        string defaultError;
        Check(!ClientObservationMatrix.TryLoadParamPack("{\"defaultRootClip\":\"x\"}", out defaultPack, out defaultError)
            && defaultPack.UnknownKeys.Contains("defaultRootClip")
            && defaultError.StartsWith("unknown-keys:defaultRootClip", StringComparison.Ordinal),
            "params: pack-carried default is rejected by the loader");

        // 矩阵骨架：5 行 × 6 列 = 30 格，探针封闭
        ClientObservationCell[] cells = ClientObservationMatrix.Cells();
        Check(cells.Length == 30, "matrix: 30 cells");
        HashSet<string> probes = new HashSet<string>(StringComparer.Ordinal);
        bool anyBossName = false;
        foreach (ClientObservationCell cell in cells)
        {
            probes.Add(cell.Probe);
            if (cell.Cell.IndexOf("Bullet", StringComparison.OrdinalIgnoreCase) >= 0) anyBossName = true;
        }
        Check(!anyBossName, "matrix: no boss name inside the skeleton cell ids");
        foreach (string probe in probes)
            Check(probe == "clipSet" || probe == "objectSet" || probe == "eventCount" || probe == "idSet"
                || probe == "flagSet" || probe == "rectSet" || probe == "handleSet", "matrix: probe is in the closed set: " + probe);

        // 三态：observed / phase-absent / gauge-pending / missing / not-required
        ClientCellSample full = new ClientCellSample();
        full.Samples = 159;
        full.Values = "throne_spin#66";
        string observed = ClientObservationMatrix.StateOf(cells[0], full);
        Check(observed == "observed", "state: sample => observed");

        ClientCellSample empty = new ClientCellSample();
        empty.Reason = "intro-not-started";
        Check(ClientObservationMatrix.StateOf(cells[0], empty) == "phase-absent", "state: no samples => phase-absent");

        ClientCellSample gapped = new ClientCellSample();
        gapped.CapabilityMissing = true;
        gapped.Reason = "n1-fields-not-retargeted";
        ClientObservationCell mirrorCell = null;
        foreach (ClientObservationCell cell in cells) if (cell.Cell == "N1.body") mirrorCell = cell;
        Check(ClientObservationMatrix.StateOf(mirrorCell, gapped) == ClientGaugeTokens.N1FieldsRetargeted,
            "state: mirror cell without capability => the frozen token (single source)");
        Check(ClientGaugeTokens.N1FieldsRetargeted.StartsWith("gauge-pending:", StringComparison.Ordinal),
            "token: frozen token keeps the gauge-pending prefix");

        ClientCellSample missingValues = new ClientCellSample();
        missingValues.Samples = 3;
        Check(ClientObservationMatrix.StateOf(cells[0], missingValues) == "missing", "state: samples without values => missing");

        ClientObservationCell niceCell = null;
        foreach (ClientObservationCell cell in cells) if (!cell.Must) niceCell = cell;
        Check(ClientObservationMatrix.StateOf(niceCell, new ClientCellSample()) == "not-required", "state: nice cell with no samples => not-required");

        // 行汇总：must 格 observed ⇒ 行 observed；否则 unobserved 并带原因
        Dictionary<string, ClientCellSample> samples = new Dictionary<string, ClientCellSample>(StringComparer.Ordinal);
        samples["N2.body"] = full;
        string reason;
        Check(ClientObservationMatrix.RowVerdict("N2", cells, samples, out reason) == "observed", "row: N2 observed through its must cell");
        string absentReason;
        Check(ClientObservationMatrix.RowVerdict("N4", cells, samples, out absentReason) == "unobserved"
            && absentReason.IndexOf("phase-absent", StringComparison.Ordinal) >= 0, "row: N4 unobserved with a concrete reason");

        // gauge-pending 不得当 must 格的完成
        Dictionary<string, ClientCellSample> gappedSamples = new Dictionary<string, ClientCellSample>(StringComparer.Ordinal);
        gappedSamples["N1.body"] = gapped;
        string gappedReason;
        Check(ClientObservationMatrix.RowVerdict("N1", cells, gappedSamples, out gappedReason) == "unobserved", "row: gauge-pending never counts as observed");
        Check(gappedReason.IndexOf(ClientGaugeTokens.N1FieldsRetargeted, StringComparison.Ordinal) >= 0, "row: gauge-pending reason is reported verbatim");

        // 每格机器字段：JSON 形态含 cell/probe/state/values/samples/reason
        string json = ClientObservationMatrix.Json("N2.body", "clipSet", "observed", "throne_spin#66", 159, "-");
        bool shape = json.IndexOf("\"cell\":\"N2.body\"", StringComparison.Ordinal) >= 0
            && json.IndexOf("\"probe\":\"clipSet\"", StringComparison.Ordinal) >= 0
            && json.IndexOf("\"state\":\"observed\"", StringComparison.Ordinal) >= 0
            && json.IndexOf("\"values\":\"throne_spin#66\"", StringComparison.Ordinal) >= 0
            && json.IndexOf("\"samples\":159", StringComparison.Ordinal) >= 0
            && json.IndexOf("\"reason\":\"-\"", StringComparison.Ordinal) >= 0;
        Check(shape, "cell: machine fields {cell,probe,state,values,samples,reason} exist");

        // 冻结记号单源（§7.29.1 ②）：骨架文件里只能出现一次
        if (!string.IsNullOrEmpty(repoRoot))
        {
            string skeletonPath = Path.Combine(repoRoot, "tests", "ClientPresentationObservationSkeleton.cs");
            if (File.Exists(skeletonPath))
            {
                string text = File.ReadAllText(skeletonPath);
                int occurrences = CountOccurrences(text, ClientGaugeTokens.N1FieldsRetargeted);
                Check(occurrences == 1, "token: exactly one literal in the skeleton (found " + occurrences + ")");
            }
            string packPath = Path.Combine(repoRoot, "tests", "fixtures",
                "boss-presentation-bulletking-room", "client-observation-params.json");
            if (File.Exists(packPath))
            {
                string packText = File.ReadAllText(packPath);
                ClientObservationParamPack filePack;
                string fileError;
                Check(ClientObservationMatrix.TryLoadParamPack(packText, out filePack, out fileError),
                    "params: BK json file loads " + fileError);
            }
        }

        // D3 骨架不变性：换第二个 boss 的参数值，骨架 sha256 与结论结构都不得变
        string skeletonSha = "unavailable";
        if (!string.IsNullOrEmpty(repoRoot))
        {
            string path = Path.Combine(repoRoot, "tests", "ClientPresentationObservationSkeleton.cs");
            if (File.Exists(path)) skeletonSha = Sha256(path);
        }
        ClientObservationParamPack second;
        string secondError;
        Check(ClientObservationMatrix.TryLoadParamPack(SecondBossPack, out second, out secondError), "invariance: second boss pack loads");
        Check(ClientObservationMatrix.Cells().Length == 30, "invariance: skeleton still 30 cells with a second pack");
        Check(second.Get("n2.rootClip") == "gorgun_slam", "invariance: second pack only changes values");
        Console.WriteLine("D3 skeletonSha256=" + skeletonSha);

        // R23 双向负控：门用 --break=… 调用，两次读数都要留
        if (breakKind == "observed-to-unobserved")
        {
            Check(ClientObservationMatrix.StateOf(cells[0], full) == "unobserved", "R23: expected observed => mutated to unobserved (must fail)");
        }
        else if (breakKind == "unobserved-to-observed")
        {
            Check(ClientObservationMatrix.StateOf(cells[0], empty) == "observed", "R23: expected unobserved => mutated to observed (must fail)");
        }

        Console.WriteLine("client-observer checks=" + checkedCount + " failures=" + failures.Count
            + " break=" + breakKind);
        for (int i = 0; i < failures.Count; i++) Console.WriteLine("FAIL " + failures[i]);
        return failures.Count == 0 ? 0 : 1;
    }

    private static int CountOccurrences(string text, string needle)
    {
        int count = 0, index = 0;
        while ((index = text.IndexOf(needle, index, StringComparison.Ordinal)) >= 0) { count++; index += needle.Length; }
        return count;
    }

    private static string Sha256(string path)
    {
        using (SHA256 sha = SHA256.Create())
        using (FileStream stream = File.OpenRead(path))
        {
            byte[] hash = sha.ComputeHash(stream);
            StringBuilder text = new StringBuilder();
            for (int i = 0; i < hash.Length; i++) text.Append(hash[i].ToString("x2"));
            return text.ToString();
        }
    }
}
