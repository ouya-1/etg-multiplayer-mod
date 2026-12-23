using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

// ---------------------------------------------------------------------------
// 接触订阅的"**按 key 配对**"判据（Round 14）。
//
// 背景（为什么不能按两次采样各自的面值判）：
//   · 原生只在**销毁**时解绑那条委派：`AIActor.DeregisterCallbacks`（`decompiled/AIActor.cs:2135-2152`）
//     的唯一调用点在 `AIActor.OnDestroy`（`:1468`），`OnDisable` 是空方法（`:2075-2077`）。
//   · 产品摘订阅那套（`src/EtgMultiplayerEnemyVisuals.cs:496 NeutralizeReplicaTouchDamage`）**结构上
//     进不到主机**：函数第一条语句就是 `if (!IsClient) { replicaTouchSkipHost++; return; }`（`:498`），
//     两个调用点都在客户端路径（`:473` 由 `:278` 的 `if (IsClient && …)` 把门；`Combat.cs:481` 的
//     唯一调用者是 `Mod.cs:1987 HandleEnemySpawn`）。
//   · 于是"主机两窗口都读不到订阅"**不是**产品信号，而"两次采样各自的面值"会被
//     **对象被替换/销毁/池化**污染（探针在 `body == null` 时只能返回 0/0，见夹具的
//     `BossCaseCollisionSubscribers`）——两次采样必须**按 key（wire id）配对**再判。
//
// 本文件**不引用 UnityEngine**：夹具（live）与离线契约套件（`R4GoopContractTests`）编译同一份实现，
// 两边各写一套必然漂移。判据（`Judge`）：
//   ① key 只在其中一次出现            ⇒ `ArtifactMissingKey`（对象被替换/销毁）——**不判红**；
//   ② key 两次都在但后一次 body 已不在 ⇒ `ArtifactDeadBody`（销毁/替换/池化）——**不判红**；
//   ③ 活的 key（`specRigidbodyEnabled=1`、`hasHealthHaver=1`、`currentHealth>0`）但**主机**两窗口都
//      读不到订阅（或两窗口读数不是稳态的 1/1） ⇒ `NeedsEscalation` —— **不判产品红**，具名"需升级排查"；
//   ④ 稳态期望（同 key、两次采样都活、且两条列**成对读**）：
//      · **非主机副本**：恒 `onCollisionAIActorSubscribers==0` **且 `collisionDamage==0`** ⇒ `SteadyContract`；
//        破了 ⇒ `ContractViolation`（**这才是要红的**，也是唯一会红的一类）。
//      · **主机**：**从不判红**。链上 ≥1 且 AIActor 那条在 ⇒ `SteadyContract`；链上 ≥1 但 **AIActor 那条不在**
//        ⇒ `HostLegalNoActorHandler`（原生合法：双子 `BulletBroRepositionBehavior.cs:89-91` 追加自己的处理器
//        且永不摘，而 `AIActor.cs:2128-2131` 在 `Awake` 时若 SR 为空就不绑 ⇒ 该实例终生 0）——记账即可；
//        活体却是**空链**（0/0）或两次读数互不相同 ⇒ `NeedsEscalation`（具名升级排查，仍不红）。
// ---------------------------------------------------------------------------
public static class TouchSubscriptionPairing
{
    // 一次采样里的一具 actor：字段与 `bosscase-twins-colliders.tsv` 的列一一对应。
    public struct Sample
    {
        public int Key;
        public int SpecRigidbodyEnabled;
        public int CollideWithOthers;
        public int OnCollisionSubscribers;
        public int OnCollisionAIActorSubscribers;
        public float CollisionDamage;
        public int HasHealthHaver;
        public float CurrentHealth;
    }

    public enum Verdict
    {
        SteadyContract,
        // 主机侧**原生合法**的一种：链上**有**处理器但**没有** AIActor 那一条 —— 双子的
        // `BulletBroRepositionBehavior` 会往同一条 `OnCollision` 追加自己的一条且永不摘
        //（`decompiled/BulletBroRepositionBehavior.cs:89-91`），而 `AIActor` 的绑定在 `Awake` 时若
        // `specRigidbody` 还不存在就被跳过（`decompiled/AIActor.cs:2128-2131`，`RegisterCallbacks` 不存在）
        // ⇒ 该实例**终生 0 订阅**。这不是缺陷、也不是"被摘"，只记账。
        HostLegalNoActorHandler,
        ArtifactMissingKey,
        ArtifactDeadBody,
        NeedsEscalation,
        ContractViolation
    }

    public static string Name(Verdict verdict)
    {
        switch (verdict)
        {
            case Verdict.SteadyContract: return "steady-contract";
            case Verdict.HostLegalNoActorHandler: return "host-legal-no-actor-handler";
            case Verdict.ArtifactMissingKey: return "artifact-missing-key";
            case Verdict.ArtifactDeadBody: return "artifact-dead-body";
            case Verdict.NeedsEscalation: return "needs-escalation";
            default: return "contract-violation";
        }
    }

    private static string Num(float value)
    {
        return value.ToString("0.###", CultureInfo.InvariantCulture);
    }

    private static Dictionary<int, Sample> Index(IList<Sample> samples)
    {
        Dictionary<int, Sample> map = new Dictionary<int, Sample>();
        if (samples == null) return map;
        for (int i = 0; i < samples.Count; i++) map[samples[i].Key] = samples[i];
        return map;
    }

    // `isHost` = 本端是不是权威（角色 A）。`first` = 结构探针那一刻的采样（与
    // `bosscase-twins-colliders.tsv` 同刻），`second` = 接触探针之后的再一次采样。
    public static Verdict Judge(bool isHost, IList<Sample> first, IList<Sample> second, out string detail)
    {
        Dictionary<int, Sample> a = Index(first);
        Dictionary<int, Sample> b = Index(second);
        List<int> keys = new List<int>();
        foreach (int key in a.Keys) if (!keys.Contains(key)) keys.Add(key);
        foreach (int key in b.Keys) if (!keys.Contains(key)) keys.Add(key);
        keys.Sort();
        if (keys.Count == 0)
        {
            detail = "no actor sampled in either window";
            return Verdict.NeedsEscalation;
        }
        int missing = 0, dead = 0, steady = 0, legal = 0;
        List<string> escalations = new List<string>();
        List<string> violations = new List<string>();
        List<string> notes = new List<string>();
        for (int i = 0; i < keys.Count; i++)
        {
            int key = keys[i];
            bool inA = a.ContainsKey(key);
            bool inB = b.ContainsKey(key);
            if (!inA || !inB)
            {
                // ① 只在其中一次出现 ⇒ 对象被替换/销毁，不是"订阅被摘"。
                missing++;
                notes.Add("key=" + key + " only in " + (inA ? "first" : "second"));
                continue;
            }
            Sample s1 = a[key];
            Sample s2 = b[key];
            // 三条同时成立才允许把读数当判据：同一 key + `specRigidbodyEnabled=1` + `currentHealth>0`
            //（两次采样都要成立；只活一次说明对象被换过 ⇒ artifact）。
            bool aliveBoth = s1.SpecRigidbodyEnabled == 1 && s2.SpecRigidbodyEnabled == 1
                && s1.CurrentHealth > 0f && s2.CurrentHealth > 0f
                && s2.HasHealthHaver == 1;
            if (!aliveBoth)
            {
                // ② 后一次 body 已经不在（销毁/替换/池化）⇒ 0/0 是探针看不到 body，不是订阅被摘。
                dead++;
                notes.Add("key=" + key + " body gone in second (srb=" + s2.SpecRigidbodyEnabled
                    + " healthHaver=" + s2.HasHealthHaver + " hp=" + Num(s2.CurrentHealth) + ")");
                continue;
            }
            if (isHost)
            {
                // **主机侧永远不判红**：我们那套中和代码**进不到主机**（`src/EtgMultiplayerEnemyVisuals.cs:498`
                // 头一句就是 `if (!IsClient) { replicaTouchSkipHost++; return; }`），原生又只在销毁时解绑
                //（`decompiled/AIActor.cs:2150-2152`，唯一调用者 `OnDestroy:1468`）。这里只分类记账，
                // 而且两列**成对读**（单看一列会得相反结论：链上唯一处理器是行为组件的那种）。
                string pair1 = s1.OnCollisionSubscribers + "/" + s1.OnCollisionAIActorSubscribers;
                string pair2 = s2.OnCollisionSubscribers + "/" + s2.OnCollisionAIActorSubscribers;
                if (s1.OnCollisionSubscribers >= 1 && s1.OnCollisionAIActorSubscribers == 1
                    && s2.OnCollisionSubscribers >= 1 && s2.OnCollisionAIActorSubscribers == 1)
                {
                    steady++;
                    continue;
                }
                if (s1.OnCollisionSubscribers >= 1 && s1.OnCollisionAIActorSubscribers == 0
                    && s2.OnCollisionSubscribers >= 1 && s2.OnCollisionAIActorSubscribers == 0)
                {
                    // 原生合法：链上有处理器、只是没有 AIActor 那一条（双子 `BulletBroRepositionBehavior`
                    // 追加的那条；AIActor 的绑定被 `Awake` 时的 null SR 跳过）⇒ 记账，不是红、也不必升级。
                    legal++;
                    notes.Add("key=" + key + " host (total/actor) " + pair1 + "->" + pair2
                        + " = legal no-AIActor-handler chain (BulletBroRepositionBehavior.cs:89-91;"
                        + " AIActor.cs:2128-2131 skipped at Awake)");
                    continue;
                }
                // 其余（例：活体却是**空链** 0/0，或两次读数互不相同）无法用已核实的原生语义解释 ⇒ 具名升级排查。
                escalations.Add("key=" + key + " host (total/actor) " + pair1 + "->" + pair2
                    + " on a live body (srb=" + s2.SpecRigidbodyEnabled + " hp=" + Num(s2.CurrentHealth) + ")");
                continue;
            }
            if (s1.OnCollisionAIActorSubscribers == 0 && s2.OnCollisionAIActorSubscribers == 0
                && s1.CollisionDamage == 0f && s2.CollisionDamage == 0f)
            {
                steady++;
                continue;
            }
            // ④ 非主机副本：恒 0 且 `collisionDamage == 0` —— 破了就是用户报的那条 bug 回来了。
            violations.Add("key=" + key + " replica (total/actor) " + s1.OnCollisionSubscribers + "/"
                + s1.OnCollisionAIActorSubscribers + "->" + s2.OnCollisionSubscribers + "/"
                + s2.OnCollisionAIActorSubscribers + " damage " + Num(s1.CollisionDamage) + "->"
                + Num(s2.CollisionDamage));
        }
        detail = "host=" + (isHost ? 1 : 0) + " keys=" + keys.Count + " steady=" + steady
            + " legalNoActorHandler=" + legal
            + " missing=" + missing + " deadBody=" + dead + " escalation=" + escalations.Count
            + " violation=" + violations.Count
            + (notes.Count > 0 ? " notes=[" + string.Join("; ", notes.ToArray()) + "]" : "")
            + (escalations.Count > 0 ? " escalation=[" + string.Join("; ", escalations.ToArray()) + "]" : "")
            + (violations.Count > 0 ? " violation=[" + string.Join("; ", violations.ToArray()) + "]" : "");
        // 优先级：**违约**（要红）> **需升级**（具名、不红）> **artifact**（两次采样不是同一批活体 ⇒
        // 这一趟判不了，也不红；即使剩下那些 key 是稳态的，配对本身不可靠就不该给稳定结论）> 稳态契约。
        if (violations.Count > 0) return Verdict.ContractViolation;
        if (escalations.Count > 0) return Verdict.NeedsEscalation;
        if (missing > 0) return Verdict.ArtifactMissingKey;
        if (dead > 0) return Verdict.ArtifactDeadBody;
        if (steady > 0) return Verdict.SteadyContract;
        if (legal > 0) return Verdict.HostLegalNoActorHandler;
        return Verdict.NeedsEscalation;
    }
}
