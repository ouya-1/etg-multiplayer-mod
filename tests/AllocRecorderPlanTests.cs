using System;
using EtgMultiplayer;

// #23 记录仪保留决策的离线验证（无 Unity、无游戏进程、无正式探针）。
// 编译方式见 tests/run_alloc_recorder_plan_tests.ps1；退出码 0 = 全部通过。
internal static class AllocRecorderPlanTests
{
    private static int failures;
    private static int checks;

    private static void Check(bool ok, string what)
    {
        checks++;
        if (ok) return;
        failures++;
        Console.WriteLine("FAIL " + what);
    }

    private static void Equal(int expected, int actual, string what)
    {
        Check(expected == actual, what + " expected=" + expected + " actual=" + actual);
    }

    // 复刻记录仪的槽位语义：只在命中 ReasonTop 时写槽，其余理由各写各的位置。
    private sealed class Recorder
    {
        public const int Slots = 3;
        public float[] topWall = new float[Slots];
        public long[] topHeap = new long[Slots];
        public int count;
        public float loadWall = -1f;
        public bool loadSet;
        public long heapMaxDelta = -1L;
        public bool heapMaxSet;
        public float heapMaxWall = -1f;
        public int snapshots;      // 构造了多少份摘要
        public int gameplay;       // 合格帧计数（原语义）

        public void Frame(bool loading, float wallMs, long heapDelta)
        {
            int lightestSlot = -1;
            float lightestWall = 0f;
            if (!loading && count >= Slots)
            {
                lightestSlot = 0; lightestWall = topWall[0];
                for (int i = 1; i < count; i++)
                    if (topWall[i] < lightestWall) { lightestSlot = i; lightestWall = topWall[i]; }
            }
            AllocRecorderPlan.Decision d = AllocRecorderPlan.Decide(loading, wallMs, heapDelta,
                count, Slots, lightestWall, lightestSlot,
                loadSet, loadWall, heapMaxSet, heapMaxDelta);
            if (loading) { /* allocRecLoading++ */ }
            else if (d.Qualifies) gameplay++;
            if (!d.NeedsSnapshot) return;
            snapshots++;                       // 入选帧才“构造摘要”，同帧只一次
            if (d.KeepTop)
            {
                if (d.TopSlot == count) { topWall[count] = wallMs; topHeap[count] = heapDelta; count++; }
                else { topWall[d.TopSlot] = wallMs; topHeap[d.TopSlot] = heapDelta; }
            }
            if (d.KeepLoading) { loadWall = wallMs; loadSet = true; }
            if (d.KeepHeapMax) { heapMaxDelta = heapDelta; heapMaxWall = wallMs; heapMaxSet = true; }
        }
    }

    public static int Main()
    {
        // --- 1. 普通未入选帧：不构造摘要，计数与边界照常 ---
        {
            Recorder r = new Recorder();
            r.Frame(false, 12.0f, 1024L);
            Equal(0, r.snapshots, "ordinary frame builds no snapshot");
            Equal(0, r.gameplay, "ordinary frame is not a gameplay sample");
            Equal(0, r.count, "ordinary frame stores nothing");
        }

        // --- 2. 资格阈值保持原语义（wallMs >= 100 或 heapDelta >= 8 MiB） ---
        {
            Recorder r = new Recorder();
            r.Frame(false, 99.9f, 0L);
            Equal(0, r.gameplay, "99.9 ms is below the wall threshold");
            r.Frame(false, 100.0f, 0L);
            Equal(1, r.gameplay, "exactly 100.0 ms qualifies");
            r.Frame(false, 1.0f, 8L * 1048576L - 1L);
            Equal(1, r.gameplay, "8 MiB - 1 byte does not qualify");
            r.Frame(false, 1.0f, 8L * 1048576L);
            Equal(2, r.gameplay, "exactly 8 MiB qualifies");
        }

        // --- 3. Top20 未满 -> 满后替换 -> 不达标不替换 ---
        {
            Recorder r = new Recorder();
            r.Frame(false, 300f, 0L);
            r.Frame(false, 200f, 0L);
            r.Frame(false, 100f, 0L);
            Equal(3, r.count, "top fills slots in arrival order");
            Check(r.topWall[0] == 300f && r.topWall[1] == 200f && r.topWall[2] == 100f, "arrival order kept");
            r.Frame(false, 400f, 0L);
            Equal(3, r.count, "replacement does not grow the array");
            // 原语义：替换“最轻的那一条”所在槽，数组保持到达顺序，不排序。
            Check(r.topWall[2] == 400f, "lightest (100 ms) slot replaced in place");
            Check(r.topWall[0] == 300f && r.topWall[1] == 200f, "other slots untouched");
            r.Frame(false, 150f, 0L);
            Check(r.topWall[0] == 300f && r.topWall[1] == 200f && r.topWall[2] == 400f,
                "a frame lighter than the lightest is not stored");
            Equal(3, r.count, "count unchanged after rejection");
        }

        // --- 4. 进不了 Top20，但仍要刷新 HEAPMAX（例如 105.5 ms 的大占用帧） ---
        {
            Recorder r = new Recorder();
            r.Frame(false, 500f, 0L); r.Frame(false, 400f, 0L); r.Frame(false, 300f, 0L);
            Equal(3, r.count, "saturated");
            r.Frame(false, 105.5f, 64L * 1048576L);
            Check(!r.heapMaxSet == false, "heap max set");
            Check(r.heapMaxWall == 105.5f, "105.5 ms frame refreshed HEAPMAX");
            Check(r.heapMaxDelta == 64L * 1048576L, "heap max carries the delta");
            Check(r.topWall[0] == 500f && r.topWall[1] == 400f && r.topWall[2] == 300f, "top untouched by the heapmax-only frame");
            Equal(4, r.snapshots, "heapmax-only frame still builds one snapshot");
        }

        // --- 5. 加载帧只更新加载最大值，不混进游戏桶 ---
        {
            Recorder r = new Recorder();
            r.Frame(true, 2314f, 0L);
            Check(r.loadSet && r.loadWall == 2314f, "loading max set");
            Equal(0, r.count, "loading frame never enters the top array");
            Equal(0, r.gameplay, "loading frame is not a gameplay sample");
            r.Frame(true, 1000f, 0L);
            Check(r.loadWall == 2314f, "a lighter loading frame does not replace the max");
            r.Frame(true, 3000f, 0L);
            Check(r.loadWall == 3000f, "a slower loading frame replaces the max");
        }

        // --- 6. 同帧命中多个保留理由：一份快照 ---
        {
            Recorder r = new Recorder();
            r.Frame(false, 200f, 0L);
            int before = r.snapshots;
            r.Frame(false, 900f, 32L * 1048576L);   // Top 入槽 + HEAPMAX 同时命中
            Equal(before + 1, r.snapshots, "one snapshot for a frame with two reasons");
            Check(r.topWall[1] == 900f && r.heapMaxWall == 900f, "both stores see the same frame values");
            r.Frame(false, 100f, 64L * 1048576L);   // Top 不满时入槽 + HEAPMAX 刷新
            Check(r.topWall[2] == 100f && r.heapMaxWall == 100f && r.heapMaxDelta == 64L * 1048576L,
                "second multi-reason frame still writes one snapshot to both stores");
        }

        // --- 7. 下一帧清零后回看：已存记录不被覆盖 ---
        {
            Recorder r = new Recorder();
            r.Frame(false, 800f, 0L);
            float stored = r.topWall[0];
            r.Frame(false, 10f, 0L);         // 未入选帧
            r.Frame(false, 5f, 0L);          // 未入选帧
            Check(r.topWall[0] == stored, "stored record survives later unselected frames");
        }

        // --- 8. 相机：上一帧条目在本帧缺席 -> 不输出；缺端点 -> n/a ---
        {
            bool cullOk, preOk, postOk;
            AllocRecorderPlan.CameraEndpoints(7, 8, 1f, 2f, 3f, out cullOk, out preOk, out postOk);
            Check(!cullOk && !preOk && !postOk, "previous-frame entry is not usable this frame");
            AllocRecorderPlan.CameraEndpoints(8, 8, 1f, 2f, 3f, out cullOk, out preOk, out postOk);
            Check(cullOk && preOk && postOk, "same-frame entry with all endpoints is usable");
            AllocRecorderPlan.CameraEndpoints(8, 8, 1f, 2f, 0f, out cullOk, out preOk, out postOk);
            Check(cullOk && preOk && !postOk, "missing postRender endpoint is not fabricated");
            AllocRecorderPlan.CameraEndpoints(8, 8, 0f, 0f, 3f, out cullOk, out preOk, out postOk);
            Check(!cullOk && !preOk && postOk, "only the endpoint that fired is reported");
            AllocRecorderPlan.CameraEndpoints(0, 0, 1f, 2f, 3f, out cullOk, out preOk, out postOk);
            Check(!cullOk && !preOk && !postOk, "unstamped entry (frame 0) is never usable");
        }

        // --- 9. 实际更新序列：上帧三段齐全，本帧只收到一个回调（复核指出的串用路径） ---
        {
            int frameId = 0, frame = 7;
            float cullT = 0f, preT = 0f, postT = 0f;
            AllocRecorderPlan.CameraTouch(ref frameId, ref cullT, ref preT, ref postT, frame, 0, 1.00f);
            AllocRecorderPlan.CameraTouch(ref frameId, ref cullT, ref preT, ref postT, frame, 1, 1.01f);
            AllocRecorderPlan.CameraTouch(ref frameId, ref cullT, ref preT, ref postT, frame, 2, 1.02f);
            bool cullOk, preOk, postOk;
            AllocRecorderPlan.CameraEndpoints(frameId, 7, cullT, preT, postT, out cullOk, out preOk, out postOk);
            Check(cullOk && preOk && postOk, "frame 7 has all three endpoints");

            frame = 8;
            AllocRecorderPlan.CameraTouch(ref frameId, ref cullT, ref preT, ref postT, frame, 1, 2.00f);
            AllocRecorderPlan.CameraEndpoints(frameId, 8, cullT, preT, postT, out cullOk, out preOk, out postOk);
            Check(!cullOk, "stale preCull endpoint from frame 7 is cleared on the new frame");
            Check(preOk, "the endpoint that really fired this frame is usable");
            Check(!postOk, "stale postRender endpoint from frame 7 is cleared on the new frame");
            Check(postT == 0f && cullT == 0f, "stale timestamps are zeroed, not carried over");

            AllocRecorderPlan.CameraTouch(ref frameId, ref cullT, ref preT, ref postT, frame, 2, 2.05f);
            AllocRecorderPlan.CameraEndpoints(frameId, 8, cullT, preT, postT, out cullOk, out preOk, out postOk);
            Check(preOk && postOk, "a later callback in the same frame is added, not replacing the frame");
            Check(preT == 2.00f && postT == 2.05f, "both same-frame timestamps survive");
        }

        Console.WriteLine("CHECKS " + checks + " failures " + failures);
        return failures == 0 ? 0 : 1;
    }
}
