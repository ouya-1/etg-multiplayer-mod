path = r'multiplayer_mod\src\EtgMultiplayerMod.cs'
with open(path, 'r', encoding='utf-8') as f:
    src = f.read()

# ---- A. replace enemy field block ----
old_fields_start = 'enemy sync (v0.6.11): registration'
old_fields_end = '        private bool IsClient'
i0 = src.index(old_fields_start)
i1 = src.index(old_fields_end)
new_fields = '''        // ---- enemy sync (v0.6.11): registration via AIActor.OnEnable ----
        private int nextEnemyId;
        private float enemySnapTimer;
        private int unseenSnapWarnings;

        private sealed class EnemyState
        {
            public AIActor actor;
            public Vector3 prev;
            public Vector3 net;
            public float lastPacket = -99f;
            public bool flip;
        }

        private readonly Dictionary<int, EnemyState> enemyStates = new Dictionary<int, EnemyState>();

'''
src = src[:i0] + new_fields + src[i1:]

# ---- B. replace enemy sync method region ----
m_start = '        internal bool EnemySpawnPrefixCore()'
m_end = '        private void TickGhosts(float dt)'
i0 = src.index(m_start)
i1 = src.index(m_end)
new_methods = '''        internal static void EnemyEnableHook(AIActor __instance)
        {
            EtgMultiplayerPlugin inst = Instance;
            if (inst == null) return;
            inst.OnEnemyEnabled(__instance);
        }

        internal void OnEnemyEnabled(AIActor actor)
        {
            if (actor is PlayerController) return;
            try
            {
                EnemyState st = new EnemyState();
                st.actor = actor;
                st.prev = st.net = actor.transform.position;
                int id = nextEnemyId++;
                enemyStates[id] = st;
                if (IsClient)
                {
                    // freeze: no brain, no damage - the instance becomes the
                    // snapshot-driven dummy itself
                    AIAnimator[] brains = actor.GetComponentsInChildren<AIAnimator>(true);
                    for (int i = 0; i < brains.Length; i++) brains[i].enabled = false;
                    if (actor.healthHaver != null) actor.healthHaver.PreventAllDamage = true;
                }
            }
            catch (Exception e) { LogBoth("OnEnemyEnabled failed: " + e.Message); }
        }

        private void TickEnemySync(float dt)
        {
            if (hosting)
            {
                enemySnapTimer -= dt;
                if (enemySnapTimer <= 0f)
                {
                    enemySnapTimer = EnemySnapInterval;
                    BroadcastEnemySnap();
                }
            }
            else
            {
                TickEnemyGhosts(dt);
            }
        }

        private void BroadcastEnemySnap()
        {
            if (udp == null || listenFailed || enemyStates.Count == 0) return;

            List<int> removeIds = new List<int>();
            List<KeyValuePair<int, EnemyState>> alive = new List<KeyValuePair<int, EnemyState>>();
            List<int> purge = new List<int>();
            foreach (KeyValuePair<int, EnemyState> kv in enemyStates)
            {
                AIActor a = kv.Value.actor;
                if (a == null) { purge.Add(kv.Key); continue; }
                bool dead = false;
                try { dead = (a.healthHaver != null && a.healthHaver.IsDead); } catch { dead = true; }
                if (dead) removeIds.Add(kv.Key);
                else alive.Add(kv);
            }
            for (int i = 0; i < purge.Count; i++) enemyStates.Remove(purge[i]);
            for (int i = 0; i < removeIds.Count; i++) enemyStates.Remove(removeIds[i]);

            if (removeIds.Count > 0)
            {
                byte[] rm = new byte[8 + 2 * removeIds.Count];
                Array.Copy(BitConverter.GetBytes(Magic), 0, rm, 0, 4);
                rm[4] = MsgEnemyRemove;
                rm[6] = (byte)Mathf.Min(removeIds.Count, 255);
                for (int i = 0; i < rm[6]; i++)
                    Array.Copy(BitConverter.GetBytes((ushort)removeIds[i]), 0, rm, 8 + 2 * i, 2);
                BroadcastPacket(rm);
            }

            int n = Mathf.Min(alive.Count, 100);
            if (n == 0) return;
            byte[] pkt = new byte[8 + 12 * n];
            Array.Copy(BitConverter.GetBytes(Magic), 0, pkt, 0, 4);
            pkt[4] = MsgEnemySnap;
            pkt[6] = (byte)n;
            int off = 8;
            for (int i = 0; i < n; i++)
            {
                AIActor a = alive[i].Value.actor;
                Vector3 p = a.transform.position;
                bool flip = false;
                try { flip = a.sprite != null && a.sprite.FlipX; } catch { }
                Array.Copy(BitConverter.GetBytes((ushort)alive[i].Key), 0, pkt, off, 2);
                Array.Copy(BitConverter.GetBytes((short)Mathf.Clamp(p.x * 8f, -32000f, 32000f)), 0, pkt, off + 2, 2);
                Array.Copy(BitConverter.GetBytes((short)Mathf.Clamp(p.y * 8f, -32000f, 32000f)), 0, pkt, off + 4, 2);
                pkt[off + 6] = flip ? (byte)1 : (byte)0;
                off += 12;
            }
            BroadcastPacket(pkt);
        }

        private void HandleEnemySnap(byte[] data)
        {
            int n = data[6];
            int off = 8;
            int missing = 0;
            for (int i = 0; i < n && off + 12 <= data.Length; i++, off += 12)
            {
                int id = BitConverter.ToUInt16(data, off);
                float x = BitConverter.ToInt16(data, off + 2) / 8f;
                float y = BitConverter.ToInt16(data, off + 4) / 8f;
                bool flip = (data[off + 6] & 1) != 0;

                EnemyState st;
                if (!enemyStates.TryGetValue(id, out st) || st.actor == null)
                {
                    missing++;
                    continue;
                }
                if (st.lastPacket < -50f)
                {
                    st.prev = new Vector3(x, y, y);
                    st.net = st.prev;
                }
                else
                {
                    st.prev = st.net;
                    st.net = new Vector3(x, y, y);
                }
                st.lastPacket = Time.unscaledTime;
                st.flip = flip;
            }
            if (missing > 0)
            {
                unseenSnapWarnings++;
                if (unseenSnapWarnings == 1 || unseenSnapWarnings % 50 == 0)
                    LogBoth("snap: " + missing + "/" + n + " unknown ids, warnings=" + unseenSnapWarnings);
            }
        }

        private void HandleEnemyRemove(byte[] data)
        {
            int n = data[6];
            int off = 8;
            for (int i = 0; i < n && off + 2 <= data.Length; i++, off += 2)
            {
                int id = BitConverter.ToUInt16(data, off);
                EnemyState st;
                if (enemyStates.TryGetValue(id, out st))
                {
                    if (st.actor != null)
                    {
                        try { st.actor.gameObject.SetActive(false); } catch { }
                    }
                    enemyStates.Remove(id);
                }
            }
        }

        private void TickEnemyGhosts(float dt)
        {
            if (enemyStates.Count == 0) return;
            float interval = EnemySnapInterval;
            float k = 1f - Mathf.Exp(-16f * dt);
            List<int> gone = new List<int>();
            foreach (KeyValuePair<int, EnemyState> kv in enemyStates)
            {
                EnemyState st = kv.Value;
                if (st.actor == null) { gone.Add(kv.Key); continue; }
                if (st.lastPacket < -50f) continue; // no snapshot yet
                Vector3 target = InterpEntity(st.prev, st.net, st.lastPacket, interval);
                Vector3 cur = st.actor.transform.position;
                st.actor.transform.position = Vector3.Lerp(cur, target, k);
                tk2dBaseSprite spr = null;
                try { spr = st.actor.sprite; } catch { }
                if (spr != null) spr.FlipX = st.flip;
            }
            for (int i = 0; i < gone.Count; i++) enemyStates.Remove(gone[i]);
        }

        private void ClearEnemies()
        {
            enemyStates.Clear();
            nextEnemyId = 0;
        }

'''
src = src[:i0] + new_methods + src[i1:]

# ---- C. replace the Spawn patch block with OnEnable patch ----
p_start = '                try\n                {\n                    MethodInfo[] spawnMethods = typeof(AIActor).GetMethods()'
i0 = src.index(p_start)
marker = 'Log.LogError("Spawn patch failed: " + e.Message); }'
i1 = src.index(marker, i0) + len(marker)
new_patch = '''                try
                {
                    MethodInfo onEnable = typeof(AIActor).GetMethod("OnEnable", BindingFlags.NonPublic | BindingFlags.Instance);
                    if (onEnable != null)
                    {
                        h.Patch(onEnable, prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin).GetMethod("EnemyEnableHook")));
                        Log.LogInfo("AIActor.OnEnable patched.");
                    }
                    else Log.LogError("AIActor.OnEnable not found!");
                }
                catch (Exception e) { Log.LogError("OnEnable patch failed: " + e.Message); }'''
src = src[:i0] + new_patch + src[i1:]

# ---- D. version ----
src = src.replace('public const string PluginVersion = "0.6.10";', 'public const string PluginVersion = "0.6.11";')

with open(path, 'w', encoding='utf-8') as f:
    f.write(src)
print('enemy sync v2 refactored')
