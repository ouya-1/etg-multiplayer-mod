using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using Dungeonator;
using EtgMultiplayer;
using UnityEngine;

public sealed partial class FourPlayerScenario
{
    private int activeRoleCount = 4;
    private string caseTracePath;
    private string currentCaseId;
    private string currentRoomId;
    private string currentCaseKey;
    private int caseOrdinal;
    private int stageOrdinal;
    // Null means "every role this run expects"; a late-join case sets it to the early roles for
    // the Prepare phase, whose process count is one lower than the session the case ends with.
    private string[] stageRoles;
    private string slowPrepareRole;
    private string slowObserveRole;
    private int productChecks;
    private int productFailures;
    private bool lastStageOk = true;
    private double coordinatorWaitSeconds;
    private double fixtureCpuMilliseconds;
    private readonly R1EventJournal observations = new R1EventJournal(4096);
    private readonly List<string> phaseTrace = new List<string>();
    private readonly List<Action> caseRestores = new List<Action>();
    private readonly List<GameObject> caseObjects = new List<GameObject>();
    private ScenarioOracle.Snapshot preparedBaseline;
    private TestCaseActions.Binding activeCaseBinding;
    private R1PhaseContract phaseContract;
    private bool resetClean;
    private readonly HashSet<int> baselineProjectiles = new HashSet<int>();

    private string[] ActiveRoles()
    {
        string[] roles = new string[Mathf.Clamp(activeRoleCount, 1, Roles.Length)];
        Array.Copy(Roles, roles, roles.Length);
        return roles;
    }
    // The roles whose entrance markers gate the shared floor.  In a late-join run the runner
    // starts one role's process only after the others are already in the floor, so the entrance
    // must not wait for it; the late role itself satisfies this set unchanged (the early roles
    // marked long before its process existed).
    private string[] EarlyRoles()
    {
        string late = Argument(Environment.GetCommandLineArgs(), "-etgm-latejoin-role");
        if (string.IsNullOrEmpty(late)) return ActiveRoles();
        List<string> roles = new List<string>();
        foreach (string item in ActiveRoles()) if (item != late) roles.Add(item);
        return roles.Count == 0 ? ActiveRoles() : roles.ToArray();
    }
    private void CheckProduct(bool passed, string message)
    {
        productChecks++;
        if (!passed) productFailures++;
        Log((passed ? "PRODUCT-PASS " : "PRODUCT-FAIL ") + message);
        observations.Observe(currentCaseKey ?? "legacy", passed ? "product-pass" : "product-fail", role, message,
            Time.realtimeSinceStartup);
    }
    // 弱网下的期限缩放（2026-09-19）。
    // 实测（`r1-20260920-012208-657`，80ms/20ms/3%）：goop 用例的 `WaitForProduct` 与协调阶段在 LAN 时限内
    // 等不到被复制的 goop/尸体，整跑以 `infra=INVALID` 收场，B 端 4 条 PRODUCT-FAIL 全部源于 deadline——
    // 那是**夹具期限**的问题，不是产品。故障档案本来就是四端一致的输入（`FaultScript.Plan`，见 `tests/FaultScript.cs`），
    // 因此期限按它缩放，而不是在每个调用点各写一个常数。
    private static float FaultDeadlineScale()
    {
        if (!FaultScript.Active) return 1f;
        R1FaultPlan plan = FaultScript.Plan;
        float extra = (plan.latencyMs + plan.jitterMs * 2f + plan.lossPercent * 40f + plan.outageMs) / 100f;
        float scale = Mathf.Clamp(1f + extra, 1f, 12f);
        // E7/F.15 实测：含丢包的链路下，**基线组装本身**就可能花掉 ~37s（修好看门狗后的一次实测），
        // 而 3.4× 的阶段窗口会让主机在 `006-baseline-checked` 上先超时收尾，后面的观测（死亡链）全部拿不到。
        // 因此丢包/高延迟档位给一个下限：宁可让弱网跑批慢一些，也不要让用例在诊断前被砍断。
        if (plan.lossPercent > 0 || plan.latencyMs >= 50) scale = Mathf.Max(scale, 8f);
        return scale;
    }
    private IEnumerator WaitForProduct(string label, Func<bool> predicate, float seconds)
    {
        seconds *= FaultDeadlineScale();
        float start = Time.realtimeSinceStartup;
        bool ready = false;
        while (Time.realtimeSinceStartup - start < seconds)
        {
            // An observation adapter exception is a fixture error, not a
            // product defect or a zero-valued observation.
            try { ready = predicate(); }
            catch (Exception error) { Check(false, "oracle exception " + label + ": " + error); break; }
            if (ready) break;
            yield return null;
        }
        coordinatorWaitSeconds += Time.realtimeSinceStartup - start;
        if (!failed) CheckProduct(ready, label + (ready ? "" : " [deadline expired]"));
    }
    private void InitCoordinator()
    {
        caseTracePath = Path.Combine(directory, "case-trace-" + role + ".tsv");
        phaseTrace.Clear();
        phaseTrace.Add("caseId\troomId\tphase\trole\tstartedUtc\twallSeconds\tmoveSeconds\twaitSeconds\tfixtureCpuMs\tok");
        TestDungeonFactory.TraceSink = delegate(string line) { Log("MAP " + line); };
    }
    private static void WriteOnce(string path, string text)
    {
        R1Evidence.WriteOnce(path, text);
    }
    private string CoordinatorPath(string owner, string stage, bool failure)
    {
        string key = currentCaseKey ?? R1Scope.Key(Path.GetFileName(root), "facility", 0, "case", "all");
        return Path.Combine(Path.Combine(root, owner), R1Scope.Marker(key, stage + (failure ? "-failed" : ""), owner));
    }
    private bool AllCaseMarked(string stage, string[] roles)
    {
        foreach (string other in roles)
        {
            string path = CoordinatorPath(other, stage, false);
            string text;
            if (!R1Evidence.TryReadAllText(path, out text)
                || !text.StartsWith(currentCaseKey + "\n", StringComparison.Ordinal))
                return false;
        }
        return true;
    }
    private bool StageFailed(string caseId, string stage)
    {
        foreach (string other in ActiveRoles())
            if (File.Exists(CoordinatorPath(other, stage, true))) return true;
        return false;
    }
    private IEnumerator CoordinatedStage(string caseId, string roomId, string stage, Func<bool> ready,
        float timeoutSeconds, bool slowRole)
    {
        // A late-join case prepares with the roles that are already running and only coordinates
        // every role from AllReady on; the scope is set by the phase that owns the stage.
        string[] roles = stageRoles ?? ActiveRoles();
        string unique = (++stageOrdinal).ToString("D3") + "-" + stage;
        timeoutSeconds *= FaultDeadlineScale();
        float start = Time.realtimeSinceStartup;
        bool localReady = false;
        while (!localReady && Time.realtimeSinceStartup - start < timeoutSeconds)
        {
            try { localReady = ready(); }
            catch (Exception error) { Check(false, "Prepare predicate: " + error); break; }
            if (!localReady) yield return null;
        }
        if (localReady && slowRole && role == slowPrepareRole) yield return YieldUnscaled(0.75f);
        if (localReady && !failed)
            WriteOnce(CoordinatorPath(role, unique, false), currentCaseKey + "\n" + ScenarioOracle.Capture());
        else
            WriteOnce(CoordinatorPath(role, unique, true), currentCaseKey + "\nlocal predicate failed");
        while (!AllCaseMarked(unique, roles) && !StageFailed(caseId, unique)
            && Time.realtimeSinceStartup - start < timeoutSeconds) yield return null;
        coordinatorWaitSeconds += Time.realtimeSinceStartup - start;
        lastStageOk = localReady && AllCaseMarked(unique, roles) && !StageFailed(caseId, unique);
        if (!lastStageOk) Check(false, "coordinator " + caseId + "/" + unique + ": not all roles completed their predicate");
    }
    private IEnumerator RunBounded(IEnumerator operation, float seconds, string label)
    {
        if (operation == null) yield break;
        seconds *= FaultDeadlineScale();
        Stack<IEnumerator> stack = new Stack<IEnumerator>();
        stack.Push(operation);
        float until = Time.realtimeSinceStartup + seconds;
        try
        {
            while (stack.Count > 0)
            {
                if (Time.realtimeSinceStartup >= until) { Check(false, label + " exceeded its stage deadline"); break; }
                bool moved = false;
                object next = null;
                long start = System.Diagnostics.Stopwatch.GetTimestamp();
                try
                {
                    moved = stack.Peek().MoveNext();
                    if (moved) next = stack.Peek().Current;
                }
                catch (Exception error) { Check(false, label + " exception: " + error); }
                fixtureCpuMilliseconds += 1000.0 * (System.Diagnostics.Stopwatch.GetTimestamp() - start)
                    / System.Diagnostics.Stopwatch.Frequency;
                if (failed) break;
                if (!moved)
                {
                    IDisposable disposable = stack.Pop() as IDisposable;
                    if (disposable != null) disposable.Dispose();
                    continue;
                }
                IEnumerator nested = next as IEnumerator;
                if (nested != null) stack.Push(nested);
                else yield return next;
            }
        }
        finally
        {
            while (stack.Count > 0)
            {
                IDisposable disposable = stack.Pop() as IDisposable;
                if (disposable != null) disposable.Dispose();
            }
        }
    }
    private IEnumerator TimedPhase(string name, IEnumerator operation, float seconds)
    {
        DateTime utc = DateTime.UtcNow;
        float start = Time.realtimeSinceStartup;
        double move = nativeMoveSeconds, wait = coordinatorWaitSeconds, cpu = fixtureCpuMilliseconds;
        yield return RunBounded(operation, seconds, currentCaseId + "/" + name);
        phaseTrace.Add(currentCaseId + "\t" + currentRoomId + "\t" + name + "\t" + role + "\t" + utc.ToString("O")
            + "\t" + (Time.realtimeSinceStartup - start).ToString("F3", CultureInfo.InvariantCulture)
            + "\t" + (nativeMoveSeconds - move).ToString("F3", CultureInfo.InvariantCulture)
            + "\t" + (coordinatorWaitSeconds - wait).ToString("F3", CultureInfo.InvariantCulture)
            + "\t" + (fixtureCpuMilliseconds - cpu).ToString("F3", CultureInfo.InvariantCulture) + "\t" + (!failed));
    }
    private IEnumerator PrepareCase(TestCaseCatalog.CaseEntry entry)
    {
        baselineProjectiles.Clear();
        foreach (Projectile p in StaticReferenceManager.AllProjectiles)
            if (p != null) baselineProjectiles.Add(p.GetInstanceID());
        if (entry.CaseId == "HUB-01" || entry.CaseId == "HUB-02" || entry.CaseId == "T04-01")
            yield return PrepareNativeNavigation(entry.CaseId);
        else
            yield return MovePartyToRoom(entry.RoomId, entry.CaseId);
        if (failed) yield break;
        yield return activeCaseBinding.Prepare(this);
        if (failed) yield break;
        if (role == slowPrepareRole) yield return YieldUnscaled(0.75f);
        preparedBaseline = ScenarioOracle.Capture();
        WriteOnce(Path.Combine(directory, currentCaseId + "-" + caseOrdinal + "-baseline.txt"),
            currentCaseKey + "\n" + preparedBaseline);
    }
    private IEnumerator LockPreparedBaselines(float budgetSeconds)
    {
        // The stage waits for every role's baseline file, so its deadline is the case's own AllReady
        // allowance rather than a constant: a case whose roles are not all present at once (the
        // late-join case starts one process after the others) declares the longer budget, and the
        // phase wrapper above still aborts it at exactly that budget.
        yield return CoordinatedStage(currentCaseId, currentRoomId, "baseline-locked",
            delegate { return preparedBaseline != null; }, budgetSeconds, false);
        if (failed) yield break;
        foreach (string other in ActiveRoles())
        {
            string path = Path.Combine(Path.Combine(root, other), currentCaseId + "-" + caseOrdinal + "-baseline.txt");
            string text;
            if (!R1Evidence.TryReadAllText(path, out text))
            {
                Check(false, "baseline file unreadable for " + other + ": " + path);
                yield break;
            }
            phaseContract.Prepared(other, text);
        }
        Check(phaseContract.Advance(R1PhaseContract.Phase.AllReady), "phase contract: all immutable baselines ready");
    }
    private IEnumerator FinishObservation()
    {
        if (role == slowObserveRole) yield return YieldUnscaled(0.75f);
        yield return activeCaseBinding.Observe(this);
        observations.Observe(currentCaseKey, "native-final", role, ScenarioOracle.Capture().ToString(), Time.realtimeSinceStartup);
        yield return CoordinatedStage(currentCaseId, currentRoomId, "observed", delegate { return true; }, 15f, false);
    }
    private IEnumerator ExecuteCase(CaseAction action, float deadline)
    {
        yield return action();
        // A product timeout on one role must not make faster roles reset while
        // it is still collecting native evidence.
        if (!failed)
            yield return CoordinatedStage(currentCaseId, currentRoomId, "execute-complete",
                delegate { return true; }, deadline, false);
    }
    private IEnumerator QuiesceCase()
    {
        if (phaseContract.Current == R1PhaseContract.Phase.Observe)
            Check(phaseContract.Advance(R1PhaseContract.Phase.Quiesce), "phase contract: Quiesce");
        captureCoins = holdProjectileSnapshots = false;
        ReleaseCaseInputs();
        yield return RequestFaultState("quiesce", false);
        yield return YieldUnscaled(0.5f);
    }
    private IEnumerator ResetOwnedCaseObjects()
    {
        if (phaseContract.Current == R1PhaseContract.Phase.Quiesce)
            Check(phaseContract.Advance(R1PhaseContract.Phase.Reset), "phase contract: Reset");
        ReleaseCaseInputs();
        ReviveOwnedPlayerForReset();
        yield return RequestFaultState("cancel", false);
        // Record before cleanup, then remove only references created by this
        // fixture. Never edit a product ledger or search by a broad name.
        List<string> problems = new List<string>();
        for (int i = caseRestores.Count - 1; i >= 0; i--)
            try { caseRestores[i](); }
            catch (Exception error) { problems.Add("restore callback: " + error.Message); }
        caseRestores.Clear();
        foreach (GameObject owned in caseObjects.ToArray())
        {
            if (owned == null) continue;
            try
            {
                AIActor actor = owned.GetComponent<AIActor>();
                Projectile shot = owned.GetComponent<Projectile>();
                Gun gun = owned.GetComponent<Gun>();
                if (actor != null)
                {
                    if (actor.healthHaver != null && !actor.healthHaver.IsDead)
                        actor.healthHaver.ApplyDamage(100000f, Vector2.zero, "r1-fixture-reset",
                            CoreDamageTypes.None, DamageCategory.Unstoppable, true, null, true);
                }
                else if (shot != null) shot.DieInAir(false, true, true, false);
                else if (gun != null)
                {
                    PlayerController owner = gun.CurrentOwner as PlayerController;
                    if (owner != null) owner.inventory.RemoveGunFromInventory(gun);
                    UnityEngine.Object.Destroy(owned);
                }
                else UnityEngine.Object.Destroy(owned);
            }
            catch (Exception error) { problems.Add("owned object " + owned.GetInstanceID() + ": " + error.Message); }
        }
        yield return YieldUnscaled(3f);
        // W-5：`ApplyDamage` 走的是**原生**死亡路径，尸体在原生宽限期内仍带碰撞（`Dangerous` = 对象活跃 +
        // 刚体启用 + 与世界碰撞 + 有启用的像素碰撞体）⇒ 复位不能只等 3s 就判"残留"。先**有界等待**它自己
        // 变成非危险；仍然危险就按**原生 API** `AIActor.EraseFromExistence(true)` 把这具**夹具自有**的尸体抹掉
        // （产品自己的尸体通道会跟着这次消失走"移除"分支），并把"抹掉过"记进日志 —— 不是静默通过。
        yield return WaitForOwnedBodiesSettled(6f);
        foreach (GameObject owned in caseObjects)
        {
            if (owned == null) continue;
            AIActor actor = owned.GetComponent<AIActor>();
            if (actor != null)
            {
                if (actor.healthHaver == null || !actor.healthHaver.IsDead || ScenarioOracle.EnemyBody(actor).Dangerous)
                    problems.Add("surviving dangerous actor " + actor.GetInstanceID());
            }
            else if (owned.GetComponent<Projectile>() != null)
            {
                Projectile shot = owned.GetComponent<Projectile>();
                bool returned = SpawnManager.IsPooled(owned) && !SpawnManager.IsSpawned(owned)
                    && !owned.activeInHierarchy && !ScenarioOracle.ProjectileBody(shot).Dangerous;
                if (!returned) problems.Add("surviving owned projectile " + owned.GetInstanceID() + " "
                    + ScenarioOracle.DescribeBody(ScenarioOracle.ProjectileBody(shot)));
                else observations.Observe(currentCaseKey, "native-pool-return", owned.GetInstanceID().ToString(),
                    "inactive=True spawned=False dangerous=False", Time.realtimeSinceStartup);
            }
            else problems.Add("surviving owned object " + owned.GetInstanceID() + " name=" + owned.name
                + " active=" + owned.activeInHierarchy);
        }
        CheckNativeResetResidues(problems);
        if (preparedBaseline != null && preparedBaseline.Health > 0 && ScenarioOracle.Health() <= 0)
            problems.Add("player remains down; next case requires a fresh isolated session");
        caseObjects.Clear();
        ReleaseNativeObservers();
        foreach (string problem in problems) Log("RESET-INVALID " + problem);
        Check(problems.Count == 0, "independent reset residue check; count=" + problems.Count);
        yield return CoordinatedStage(currentCaseId, currentRoomId, "reset-clean", delegate { return true; }, 15f, false);
    }
    // W-5：复位时把被用例打倒的本端玩家扶起来 —— 走**产品自己的**新会话复位
    // （`EtgMultiplayerPlugin.ResetCoopSession`：恢复本端身体 + 清 `localDowned`/`localLifePhase`），
    // 而不是夹具自己拼一套恢复步骤：P5-28 那套恢复（血量/输入态/碰撞/精灵色/枪手渲染）只有产品知道全。
    // 只有真的倒着才动手，并把"动手过"记进日志（不静默）。
    private void ReviveOwnedPlayerForReset()
    {
        PlayerController player = ScenarioOracle.Player();
        if (player == null) return;
        HealthHaver health = player.healthHaver;
        if (health == null || !health.IsDead) return;
        EtgMultiplayerPlugin mod = EtgMultiplayerPlugin.Instance;
        if (mod == null)
        {
            Log("RESET-REVIVE skipped (no plugin instance)");
            return;
        }
        MethodInfo reset = typeof(EtgMultiplayerPlugin).GetMethod("ResetCoopSession", Hidden);
        if (reset == null)
        {
            Log("RESET-REVIVE skipped (ResetCoopSession missing)");
            return;
        }
        float before = health.GetCurrentHealth();
        try
        {
            reset.Invoke(mod, null);
            Log("RESET-REVIVE player=" + player.name + " healthBefore=" + before.ToString("0.###", CultureInfo.InvariantCulture)
                + " healthAfter=" + health.GetCurrentHealth().ToString("0.###", CultureInfo.InvariantCulture)
                + " armor=" + health.Armor.ToString("0.###", CultureInfo.InvariantCulture));
        }
        catch (Exception error)
        {
            Log("RESET-REVIVE failed " + error.Message);
        }
    }

    // W-5：夹具自有尸体先等原生宽限（有界），仍危险就按原生 `EraseFromExistence(true)` 抹掉并记账。
    private IEnumerator WaitForOwnedBodiesSettled(float seconds)
    {
        float until = Time.unscaledTime + seconds;
        while (Time.unscaledTime < until)
        {
            bool pending = false;
            for (int i = 0; i < caseObjects.Count; i++)
            {
                GameObject owned = caseObjects[i];
                if (owned == null) continue;
                AIActor actor = owned.GetComponent<AIActor>();
                if (actor != null && actor.healthHaver != null && actor.healthHaver.IsDead
                    && ScenarioOracle.EnemyBody(actor).Dangerous) { pending = true; break; }
            }
            if (!pending) yield break;
            yield return null;
        }
        for (int i = 0; i < caseObjects.Count; i++)
        {
            GameObject owned = caseObjects[i];
            if (owned == null) continue;
            AIActor actor = owned.GetComponent<AIActor>();
            if (actor == null || actor.healthHaver == null || !actor.healthHaver.IsDead) continue;
            if (!ScenarioOracle.EnemyBody(actor).Dangerous) continue;
            Log("RESET-CLEANUP erasing owned corpse " + actor.GetInstanceID() + " name=" + actor.name
                + " (still dangerous after the native grace window)");
            try { actor.EraseFromExistence(true); }
            catch (Exception error) { Log("RESET-CLEANUP failed " + error.Message); }
        }
        yield return YieldUnscaled(0.5f);
    }

    private void CheckNativeResetResidues(List<string> problems)
    {
        Dungeonator.RoomHandler room = ScenarioOracle.Room(currentRoomId);
        if (room == null || currentCaseId == "HUB-02") return;
        foreach (Projectile p in StaticReferenceManager.AllProjectiles)
            if (p != null && !baselineProjectiles.Contains(p.GetInstanceID())
                && room.area.Contains(((Vector2)p.transform.position).ToIntVector2(VectorConversions.Floor))
                && ScenarioOracle.ProjectileBody(p).Dangerous)
                problems.Add("new dangerous native projectile remains " + p.GetInstanceID());
        foreach (AIActor actor in UnityEngine.Object.FindObjectsOfType<AIActor>())
            if (actor != null && actor.ParentRoom == room && actor.healthHaver != null && actor.healthHaver.IsDead
                && ScenarioOracle.EnemyBody(actor).Dangerous)
                problems.Add("native dead body still collides " + actor.GetInstanceID());
    }
    private void ReleaseCaseInputs()
    {
        PlayerController player = ScenarioOracle.Player();
        if (player == null) return;
        if (player.CurrentGun != null) player.CurrentGun.CeaseAttack(false, null);
        player.usingForcedInput = false;
        player.forcedInput = Vector2.zero;
        simulatedRescueHeld = false;
        player.SetInputOverride("etgm-four-test-case");
        player.ClearInputOverride("etgm-four-test");
    }
    private IEnumerator RunCoordinatedCase(TestCaseCatalog.CaseEntry entry, CaseAction action)
    {
        observations.ClearPersistedScope();
        currentCaseId = entry.CaseId; currentRoomId = entry.RoomId; stageOrdinal = 0; caseOrdinal++;
        currentCaseKey = R1Scope.Key(Path.GetFileName(root), entry.CaseId, caseOrdinal, "case", "all");
        activeCaseBinding = TestCaseActions.ById(entry.CaseId);
        if (activeCaseBinding == null) throw new InvalidOperationException("Missing compiled case binding " + entry.CaseId);
        phaseContract = new R1PhaseContract(ActiveRoles());
        preparedBaseline = null;
        resetClean = false;
        slowPrepareRole = R1Scope.SlowRole(ActiveRoles(), caseOrdinal - 1, false);
        slowObserveRole = R1Scope.SlowRole(ActiveRoles(), caseOrdinal - 1, true);
        int infraBefore = failures, checksBefore = productChecks, productBefore = productFailures;
        int evictedBefore = observations.Evicted;
        // Prepare happens before the late joiner's process exists, so its stages (the room move)
        // coordinate the early roles only; AllReady is the first stage the joiner takes part in.
        stageRoles = EarlyRoles();
        yield return TimedPhase("Prepare", PrepareCase(entry), entry.Budgets.Prepare);
        stageRoles = null;
        if (!failed) yield return TimedPhase("AllReady", LockPreparedBaselines(entry.Budgets.AllReady),
            entry.Budgets.AllReady);
        if (!failed) yield return RequestFaultState("arm", true);
        if (!failed)
        {
            Check(phaseContract.Advance(R1PhaseContract.Phase.Execute), "phase contract: Execute");
            yield return TimedPhase("Execute", ExecuteCase(action, entry.Budgets.Execute), entry.Budgets.Execute);
        }
        if (!failed)
        {
            Check(phaseContract.Advance(R1PhaseContract.Phase.Observe), "phase contract: Observe");
            yield return TimedPhase("Observe", FinishObservation(), entry.Budgets.Observe);
        }
        bool actionInvalid = failed;
        WriteOnce(Path.Combine(directory, currentCaseId + "-" + caseOrdinal + "-pre-reset.txt"),
            currentCaseKey + "\n" + ScenarioOracle.Capture());
        failed = false;
        yield return TimedPhase("Quiesce", QuiesceCase(), entry.Budgets.Quiesce);
        failed = false;
        yield return TimedPhase("Reset", ResetOwnedCaseObjects(), entry.Budgets.Reset);
        bool cleanupInvalid = failed;
        if (observations.Evicted != evictedBefore)
        {
            Check(false, "case oracle journal overflowed; evidence cannot be treated as complete");
            cleanupInvalid = true;
        }
        resetClean = !cleanupInvalid;
        failed = actionInvalid || cleanupInvalid || failures != infraBefore;
        string infra = failed ? "INVALID" : "PASS";
        string product = R1Outcome.Product(productChecks - checksBefore, productFailures - productBefore);
        WriteOnce(Path.Combine(directory, currentCaseId + "-" + caseOrdinal + "-result.tsv"),
            "caseId\trole\tinfraResult\tproductResult\tassertions\tfailures\tcleanup\n"
            + currentCaseId + "\t" + role + "\t" + infra + "\t" + product + "\t"
            + (productChecks - checksBefore) + "\t" + (productFailures - productBefore)
            + "\t" + (cleanupInvalid ? "INVALID" : "PASS") + "\n");
        WriteObservationJournal();
        Log("CASE-RESULT " + currentCaseId + " infra=" + infra + " product=" + product);
    }
    private void WriteObservationJournal()
    {
        string path = Path.Combine(directory, currentCaseId + "-" + caseOrdinal + "-observations.tsv");
        List<string> lines = new List<string>();
        lines.Add("ordinal\tkey\tkind\tsubject\tmonotonicSeconds\tfacts");
        foreach (R1EventJournal.Entry entry in observations.Snapshot())
            if (entry.key == currentCaseKey || entry.key.StartsWith(currentCaseKey + "/", StringComparison.Ordinal))
                lines.Add(entry.ordinal + "\t" + entry.key + "\t" + entry.kind + "\t" + entry.subject + "\t"
                    + entry.time.ToString("F3", CultureInfo.InvariantCulture) + "\t" + entry.facts.Replace('\n', ' ').Replace('\r', ' '));
        WriteOnce(path, string.Join("\n", lines.ToArray()));
    }
    // Kept for migrated helpers while the case-level Reset owns cleanup.
    private IEnumerator CaseReset(string caseId, string roomId, string[] names, float seconds)
    {
        if (names.Length != 0) throw new InvalidOperationException("Reset requires owned references, not object names");
        yield return CoordinatedStage(caseId, roomId, "actions-complete", delegate { return true; }, seconds, false);
    }
    private void MergeCaseTraces()
    {
        WriteOnce(caseTracePath, string.Join("\n", phaseTrace.ToArray()) + "\n");
    }
    private IEnumerator RequestFaultState(string command, bool enabled)
    {
        if (Argument(Environment.GetCommandLineArgs(), "-etgm-fault-control") != "true") yield break;
        string key = currentCaseKey.Replace('/', '_') + "-" + command;
        string request = Path.Combine(root, "control/" + key + ".request");
        string response = Path.Combine(root, "control/" + key + ".response");
        if (role == "A") WriteOnce(request, command + "\n" + currentCaseKey + "\n" + enabled);
        float until = Time.realtimeSinceStartup + 10f;
        while (!File.Exists(response) && Time.realtimeSinceStartup < until) yield return null;
        Check(File.Exists(response) && File.ReadAllText(response).StartsWith("OK\n", StringComparison.Ordinal),
            "fault runner completed " + command + " for " + currentCaseId);
    }

    private string CaseFile(string name)
    {
        return Path.Combine(root, currentCaseKey.Replace('/', '_') + "-" + name);
    }
    private void OwnCaseObject(GameObject obj)
    {
        if (obj != null && !caseObjects.Contains(obj)) caseObjects.Add(obj);
    }
}
