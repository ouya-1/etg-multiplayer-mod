path = r'multiplayer_mod\src\EtgMultiplayerMod.cs'
with open(path, 'r', encoding='utf-8') as f:
    src = f.read()

src = src.replace('public const string PluginVersion = "0.6.18";', 'public const string PluginVersion = "0.6.20";')

src = src.replace(
    'private const byte MsgRoomSeal = 0x12;     // host->client: [6]=1 sealed / 0 unsealed',
    'private const byte MsgRoomSeal = 0x12;     // host->client: [6]=1 sealed / 0 unsealed\n'
    '        private const byte MsgEnemySpawn = 0x13;   // host->client: [6..7]=id, [8]=guidLen, [9..]=guid')

src = src.replace(
    '        private int unseenSnapWarnings;',
    '        private int unseenSnapWarnings;\n        private bool spawningDummy;')

old = '''        internal void OnEnemyEnabled(AIActor actor)
        {
            if (actor is PlayerController) return;
            try
            {
                EnemyState st = new EnemyState();
                st.actor = actor;
                st.prev = st.net = actor.transform.position;
                int id = nextEnemyId++;
                enemyStates[id] = st;
                if (IsClient && enemyStates.Count % 10 == 1)
                    LogBoth("client enemy #" + id + " registered (total=" + enemyStates.Count + ")");
                if (IsClient)
                {
                    // full behaviour shutdown: the ONLY authority for enemies is
                    // the host snapshot. Disable every behaviour component (the
                    // enemy brain lives in several: AIAnimator, AIShooter,
                    // BehaviourSpeculator drivers...), keep only the visual
                    // stack (tk2d sprites) so the instance acts as a pure
                    // display driven by host snapshots. This also stops the
                    // local AI from targeting the local player and fighting
                    // the snapshot positions.
                    MonoBehaviour[] comps = actor.GetComponentsInChildren<MonoBehaviour>(true);
                    for (int i = 0; i < comps.Length; i++)
                    {
                        MonoBehaviour mb = comps[i];
                        if (mb is tk2dBaseSprite || mb is tk2dSpriteAnimator) continue;
                        mb.enabled = false;
                    }
                    Collider[] cols = actor.GetComponentsInChildren<Collider>(true);
                    for (int i = 0; i < cols.Length; i++) cols[i].enabled = false;
                }
            }
            catch (Exception e) { LogBoth("OnEnemyEnabled failed: " + e.Message); }
        }'''
new = '''        internal void OnEnemyEnabled(AIActor actor)
        {
            if (spawningDummy) return;           // our own dummies activating
            if (actor is PlayerController) return;
            try
            {
                if (IsClient)
                {
                    // local generation is authoritative for NOTHING on the
                    // client: freeze it, hide it, and move it far away so it
                    // can never be seen or fought. Real enemies arrive via
                    // host SPAWN events keyed by id.
                    MonoBehaviour[] comps = actor.GetComponentsInChildren<MonoBehaviour>(true);
                    for (int i = 0; i < comps.Length; i++)
                    {
                        MonoBehaviour mb = comps[i];
                        if (mb is tk2dBaseSprite || mb is tk2dSpriteAnimator) continue;
                        mb.enabled = false;
                    }
                    Collider[] cols = actor.GetComponentsInChildren<Collider>(true);
                    for (int i = 0; i < cols.Length; i++) cols[i].enabled = false;
                    if (actor.sprite != null && actor.sprite.renderer != null)
                        actor.sprite.renderer.enabled = false;
                    actor.transform.position += new Vector3(500f, 500f, 0f);
                    return;
                }

                // host: register + announce the spawn with its enemy type
                EnemyState st = new EnemyState();
                st.actor = actor;
                st.prev = st.net = actor.transform.position;
                int id = nextEnemyId++;
                enemyStates[id] = st;

                string guid = actor.EnemyGuid;
                if (string.IsNullOrEmpty(guid)) guid = "unknown";
                byte[] gb = System.Text.Encoding.ASCII.GetBytes(guid);
                byte[] pkt = new byte[9 + gb.Length];
                Array.Copy(BitConverter.GetBytes(Magic), 0, pkt, 0, 4);
                pkt[4] = MsgEnemySpawn;
                Array.Copy(BitConverter.GetBytes((ushort)id), 0, pkt, 6, 2);
                pkt[8] = (byte)Mathf.Min(gb.Length, 255);
                Array.Copy(gb, 0, pkt, 9, pkt[8]);
                BroadcastPacket(pkt);
            }
            catch (Exception e) { LogBoth("OnEnemyEnabled failed: " + e.Message); }
        }

        private void HandleEnemySpawn(byte[] data)
        {
            int id = BitConverter.ToUInt16(data, 6);
            int guidLen = data[8];
            if (guidLen == 0 || 9 + guidLen > data.Length) return;
            string guid = System.Text.Encoding.ASCII.GetString(data, 9, guidLen);
            if (enemyStates.ContainsKey(id)) return; // duplicate packet

            AIActor prefab = null;
            try { prefab = EnemyDatabase.GetOrLoadByGuid(guid); } catch { }
            if (prefab == null)
            {
                LogBoth("SPAWN: unknown guid '" + guid + "'");
                return;
            }

            spawningDummy = true;
            GameObject go = null;
            try { go = UnityEngine.Object.Instantiate(prefab.gameObject); }
            finally { spawningDummy = false; }
            if (go == null) return;
            go.name = "EtgmEnemy_" + id;

            // strip every behaviour; keep only the tk2d visual stack
            MonoBehaviour[] comps = go.GetComponentsInChildren<MonoBehaviour>(true);
            for (int i = 0; i < comps.Length; i++)
            {
                MonoBehaviour mb = comps[i];
                if (mb is tk2dBaseSprite || mb is tk2dSpriteAnimator) continue;
                mb.enabled = false;
            }
            Collider[] cols = go.GetComponentsInChildren<Collider>(true);
            for (int i = 0; i < cols.Length; i++) cols[i].enabled = false;

            EnemyState st = new EnemyState();
            st.actor = go.GetComponent<AIActor>();
            if (st.actor == null) st.actor = go.GetComponentInChildren<AIActor>(true);
            st.prev = st.net = go.transform.position;
            enemyStates[id] = st;
        }'''
assert old in src, "OnEnemyEnabled block not found"
src = src.replace(old, new, 1)

old_disp = '''            else if (type == MsgRoomSeal)
            {
                if (IsClient) HandleRoomSeal(data);
            }'''
new_disp = old_disp + '''
            else if (type == MsgEnemySpawn)
            {
                if (IsClient) HandleEnemySpawn(data);
            }'''
assert old_disp in src, "dispatch anchor missing"
src = src.replace(old_disp, new_disp, 1)

old_tick = '''                EnemyState st = kv.Value;
                if (st.actor == null) { gone.Add(kv.Key); continue; }
                if (st.lastPacket < -50f) continue; // no snapshot yet'''
new_tick = '''                EnemyState st = kv.Value;
                if (st.actor == null || st.actor.gameObject == null) { gone.Add(kv.Key); continue; }
                if (st.lastPacket < -50f) continue; // no snapshot yet'''
assert old_tick in src
src = src.replace(old_tick, new_tick, 1)

old_rm = '''                if (enemyStates.TryGetValue(id, out st))
                {
                    if (st.actor != null)
                    {
                        try { st.actor.gameObject.SetActive(false); } catch { }
                    }
                    enemyStates.Remove(id);
                }'''
new_rm = '''                if (enemyStates.TryGetValue(id, out st))
                {
                    if (st.actor != null)
                    {
                        try { UnityEngine.Object.Destroy(st.actor.gameObject); } catch { }
                    }
                    enemyStates.Remove(id);
                }'''
assert old_rm in src, "remove block not found"
src = src.replace(old_rm, new_rm, 1)

old_clear = '''        private void ClearEnemies()
        {
            enemyStates.Clear();
            nextEnemyId = 0;
            currentRoomSealed = false;
        }'''
new_clear = '''        private void ClearEnemies()
        {
            if (IsClient)
            {
                foreach (KeyValuePair<int, EnemyState> kv in enemyStates)
                {
                    if (kv.Value.actor != null)
                        try { UnityEngine.Object.Destroy(kv.Value.actor.gameObject); } catch { }
                }
            }
            enemyStates.Clear();
            nextEnemyId = 0;
            currentRoomSealed = false;
        }'''
assert old_clear in src, "clear block not found"
src = src.replace(old_clear, new_clear, 1)

with open(path, 'w', encoding='utf-8') as f:
    f.write(src)
print('spawn-event driven enemy sync applied')
