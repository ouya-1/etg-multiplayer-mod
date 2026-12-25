using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using Dungeonator;
using UnityEngine;

namespace EtgMultiplayer
{
    interface IEtgDiagnosticsSink { void LogBoth(string text); }

    public partial class EtgMultiplayerPlugin
    {
        static void Check(bool condition, string label)
        {
            if (!condition) throw new InvalidOperationException(label);
        }

        static int rounds;
        static string source;
        static long sink;
        static EtgMultiplayerPlugin client;
        static readonly List<string> reports = new List<string>();
        static readonly ushort[] patterns = { 0xE24, 0xE18 };
        public static string Failure;

        static void Measure(string label, int count, Func<int> operation, bool zeroBaseline = false)
        {
            for (int warm = 0; warm < 1024; warm++) sink += operation();
            long[] samples = new long[count];
            double scale = 1e9 / Stopwatch.Frequency;
            for (int trial = 1; trial <= rounds; trial++)
            {
                long sum = 0;
                long before = GC.GetAllocatedBytesForCurrentThread();
                long begin = Stopwatch.GetTimestamp();
                for (int index = 0; index < count; index++)
                {
                    long start = Stopwatch.GetTimestamp();
                    sum += operation();
                    samples[index] = Stopwatch.GetTimestamp() - start;
                }
                long elapsed = Stopwatch.GetTimestamp() - begin;
                long bytes = GC.GetAllocatedBytesForCurrentThread() - before;
                sink += sum;
                Array.Sort(samples);
                reports.Add(string.Format(CultureInfo.InvariantCulture,
                    "{0}\t{1}\t{2}\t{3}\t{4}\t{5:F3}\t{6:F2}\t{7:F1}\t{8:F1}\t{9:F1}",
                    source, label, trial, count, bytes, (double)bytes / count, elapsed * scale / count,
                    samples[count / 2] * scale, samples[(count * 99 + 99) / 100 - 1] * scale, samples[count - 1] * scale));
                if (bytes != 0 && (source == "candidate" || zeroBaseline))
                    Failure = "Expected zero raw thread bytes: " + source + " " + label + " round " + trial;
            }
        }

        public static void Verify()
        {
            Check(WireProtocol.CompatibilityRevision == 415 && ProtocolRevision == 255, "unexpected compatibility");
            Check(MaxPlayerMeshVertices == 2048 && CompatBeamMeshCodec.ValidQuadPattern(0xE24)
                && CompatBeamMeshCodec.ValidQuadPattern(0xE18) && !CompatBeamMeshCodec.ValidQuadPattern(0), "quad formats");
            foreach (ushort prefill in patterns)
            {
                int initial = uploadMeshIndices.Capacity;
                FillCache(prefill);
                int filled = uploadMeshIndices.Capacity;
                VerifyMeshes();
                Console.WriteLine("prefill={0:X3} keys=128 topologies=1024 index_capacity_initial/full/max={1}/{2}/{3}",
                    prefill, initial, filled, uploadMeshIndices.Capacity);
            }
            new PickupCases().Verify();
            client = new EtgMultiplayerPlugin();
            client.VerifyViewport();
        }

        public static string[] Run(string variant, int trials)
        {
            source = variant;
            rounds = trials;
            Measure("empty", 64000, delegate { return 1; }, true);
            if (Failure == null)
            {
                foreach (ushort prefill in patterns)
                {
                    FillCache(prefill);
                    int capacity = uploadMeshIndices.Capacity;
                    foreach (ushort pattern in patterns)
                        foreach (int count in new int[] { 36, 72, 512, 516, 2048 })
                        {
                            if (prefill == 0xE18 && count > 512) continue;
                            var sample = new MeshInput(count);
                            bool hit = sharedPatternIndicesCache.ContainsKey((pattern << 12) | count);
                            Check(hit == (pattern == prefill && count <= 512), "wrong hit / miss fixture");
                            string name = "upload_" + pattern.ToString("X3") + "_" + count + (hit ? "_hit" : "_miss");
                            Measure(name, 4096, delegate { return sample.Bind(pattern); }, hit);
                        }
                    Check(sharedPatternIndicesCache.Count == 128 && capacity == uploadMeshIndices.Capacity, "warmed mesh growth");
                }
                new PickupCases().MeasureScans();
                int sentBefore = client.sendCalls;
                int expected = 1024 + 32000 * trials;
                Measure("viewport_tick_send", 32000, client.ReportViewport);
                Check(client.sendCalls - sentBefore == expected && client.sentSequence == expected, "viewport skipped warmed sends");
                client.ready = false;
                int dropsBefore = client.dropped;
                Measure("viewport_tick_rejected", 32000, client.ReportViewport);
                Check(client.dropped - dropsBefore == expected && client.sentSequence == expected
                    && client.enemyViewsState.localViewportSequence == 2 * expected, "rejected viewport sequences");
            }
            GC.KeepAlive(sink);
            return reports.ToArray();
        }

        struct Bounds { internal int stamp; }
        struct Vector3 { internal static readonly Vector3 back = new Vector3(); }
        struct Color32 { }

        sealed class Mesh
        {
            internal int vertexCount, steps, normals, stamp;
            internal List<int> triangles;
            internal void Clear(bool keep) { Check(!keep, "clear layout"); vertexCount = 0; steps = steps * 10 + 1; }
            internal void SetVertices(List<Vector3> verts) { vertexCount = verts.Count; steps = steps * 10 + 2; }
            internal void SetUVs(int channel, List<Vector2> uvs) { Check(channel == 0 && uvs.Count == vertexCount, "UV"); steps = steps * 10 + 3; }
            internal void SetColors(List<Color32> colors) { Check(colors.Count == vertexCount, "colors"); steps = steps * 10 + 4; }
            internal void SetNormals(List<Vector3> values) { normals = values.Count; steps = steps * 10 + 5; }
            internal void SetTriangles(List<int> values, int submesh, bool recalculate)
            {
                Check(submesh == 0 && !recalculate && values.Count <= vertexCount / 4 * 6, "triangle upload");
                triangles = values;
                steps = steps * 10 + 6;
            }
            internal Bounds bounds { set { stamp = value.stamp; steps = steps * 10 + 7; } }
        }

        sealed class MeshInput
        {
            readonly List<Vector3> vertices;
            readonly List<Vector2> uvs;
            readonly List<Color32> colors;
            internal readonly Mesh mesh = new Mesh();
            internal int size, shape = -1;

            internal MeshInput(int count)
            {
                vertices = new List<Vector3>(new Vector3[count]);
                uvs = new List<Vector2>(new Vector2[count]);
                colors = new List<Color32>(new Color32[count]);
            }

            internal void Upload(ushort pattern)
            {
                mesh.steps = 0;
                mesh.triangles = null;
                UploadMeshZeroGc(mesh, vertices, uvs, colors, pattern, ref size, ref shape, new Bounds { stamp = 17 });
            }

            internal int Bind(ushort pattern)
            {
                mesh.vertexCount = 0;
                Upload(pattern);
                return mesh.triangles.Count + mesh.steps;
            }
        }

        static void FillCache(ushort pattern)
        {
            sharedPatternIndicesCache.Clear();
            for (int count = 4; count <= 512; count += 4) new MeshInput(count).Bind(pattern);
            Check(sharedPatternIndicesCache.Count == 128, "full cache");
        }

#if PAIRED_HITS
        public static Func<int> PrepareHit(ushort pattern, int count, bool listOnly)
        {
            FillCache(pattern);
            Check(sharedPatternIndicesCache.ContainsKey((pattern << 12) | count), "paired input must hit");
            var sample = new MeshInput(count);
            if (listOnly)
            {
                sample.Bind(pattern);
                int[] expected = sample.mesh.triangles.ToArray();
                uploadMeshIndices.Clear();
                Check(PrepareIndexList(pattern, count) == expected.Length, "isolated list length");
                for (int index = 0; index < expected.Length; index++)
                    Check(uploadMeshIndices[index] == expected[index], "isolated list order");
                return delegate { return PrepareIndexList(pattern, count); };
            }
            return delegate { return sample.Bind(pattern); };
        }

        public static string[] PairedHits(Func<ushort, int, bool, Func<int>> baseline)
        {
            const int count = 4096;
            double scale = 1e9 / Stopwatch.Frequency;
            var output = new List<string>();
            long[][] times = { new long[count], new long[count] };
            foreach (ushort pattern in patterns)
                foreach (int vertices in new int[] { 36, 72, 512 })
                foreach (bool listOnly in new bool[] { false, true })
                {
                    Func<int>[] operations = { baseline(pattern, vertices, listOnly), PrepareHit(pattern, vertices, listOnly) };
                    for (int warm = 0; warm < 1024; warm++) sink += operations[0]() + operations[1]();
                    for (int trial = 1; trial <= rounds; trial++)
                    {
                        long sum = 0;
                        long before = GC.GetAllocatedBytesForCurrentThread();
                        for (int index = 0; index < count; index++)
                            for (int order = 0; order < 2; order++)
                            {
                                int side = (index + order) % 2;
                                Func<int> upload = operations[side];
                                long start = Stopwatch.GetTimestamp();
                                sum += upload();
                                times[side][index] = Stopwatch.GetTimestamp() - start;
                            }
                        long bytes = GC.GetAllocatedBytesForCurrentThread() - before;
                        sink += sum;
                        Array.Sort(times[0]);
                        Array.Sort(times[1]);
                        int tail = (count * 99 + 99) / 100 - 1;
                        output.Add(string.Format(CultureInfo.InvariantCulture,
                            "paired\t{9}_{0:X3}_{1}\t{2}\t{3}\t{4}\t{5:F1}\t{6:F1}\t{7:F1}\t{8:F1}",
                            pattern, vertices, trial, count, bytes, times[0][count / 2] * scale, times[0][tail] * scale,
                            times[1][count / 2] * scale, times[1][tail] * scale, listOnly ? "indices" : "upload"));
                        if (bytes != 0) Failure = "Nonzero paired hit allocation";
                    }
                }
            return output.ToArray();
        }
#endif

        static void VerifyMeshes()
        {
            var retained = new Dictionary<int, int[]>(sharedPatternIndicesCache);
            foreach (ushort pattern in patterns)
            {
                int[] quad = pattern == 0xE24 ? new[] { 0, 1, 2, 0, 2, 3 } : new[] { 0, 2, 1, 0, 2, 3 };
                for (int count = 4; count <= 2048; count += 4)
                {
                    var sample = new MeshInput(count);
                    sample.Bind(pattern);
                    var mesh = sample.mesh;
                    Check(mesh.steps == 1234567 && mesh.vertexCount == count && mesh.normals == count && mesh.stamp == 17
                        && sample.size == count && sample.shape == pattern && mesh.triangles.Count == count / 4 * 6, "growth");
                    for (int index = 0; index < mesh.triangles.Count; index++)
                        if (mesh.triangles[index] != index / 6 * 4 + quad[index % 6])
                            throw new Exception("index mismatch: " + pattern.ToString("X3") + "/" + count + " at " + index);
                    sample.Upload(pattern);
                    Check(mesh.steps == 2347 && mesh.triangles == null, "stable topology");
                    sample.Upload((ushort)(pattern == 0xE24 ? 0xE18 : 0xE24));
                    Check(mesh.steps == 1234567 && mesh.triangles[1] != quad[1], "same size, new pattern");
                    mesh.vertexCount = count + 4;
                    sample.Upload(pattern);
                    Check(mesh.steps == 623457 && mesh.triangles[1] == quad[1], "shrink before vertices");
                }
            }
            var empty = new MeshInput(0) { size = 4, shape = 0xE24 };
            empty.Upload(0xE24);
            Check(empty.mesh.steps == 1 && empty.size == 0 && empty.shape == -1, "empty reset");
            var broken = new MeshInput(5);
            broken.Upload(0xE24);
            Check(broken.mesh.steps == 0 && broken.shape == -1, "partial quad");
            Check(sharedPatternIndicesCache.Count == 128, "cache did not grow");
            foreach (var pair in retained) Check(sharedPatternIndicesCache[pair.Key] == pair.Value, "retained hit");
        }

        sealed class PickupCases : PickupHighlightController.IHost
        {
            public bool CycleBlocked { get { return false; } }
            public KeyCode CycleKey { get { return KeyCode.V; } }
            public bool Verbose { get { return false; } }
            public bool SessionStarted { get { return true; } }
            public void LogBoth(string text) { }

            readonly NativePickupSourceScanner scanner = new NativePickupSourceScanner();
            readonly PickupHighlightScanCore counters = new PickupHighlightScanCore();
            readonly List<PickupHighlightCandidate> candidates = new List<PickupHighlightCandidate>();
            readonly PickupHighlightScanCore innerCounters = new PickupHighlightScanCore();
            readonly List<PickupHighlightCandidate> innerCandidates = new List<PickupHighlightCandidate>();
            readonly RoomHandler room = new RoomHandler();
            readonly DebrisObject gun, nested;
            readonly MeshRenderer root = new MeshRenderer();
            readonly Transform body = new Transform(), hidden = new Transform();
            readonly List<DebrisObject> debris = StaticReferenceManager.AllDebris;

            internal PickupCases()
            {
                GameManager.Instance = new GameManager();
                GameManager.Instance.PrimaryPlayer.CurrentRoom = room;
                gun = Gun(20);
                nested = Gun(21);
                debris.Clear();
                debris.Add(gun);
                hidden.renderers = new Renderer[] { root, null, new Renderer(), new MeshRenderer { enabled = false },
                    new MeshRenderer { gameObject = new GameObject { activeInHierarchy = false } },
                    new MeshRenderer { gameObject = new GameObject { name = "BraveOutlineSprite" } },
                    new SkinnedMeshRenderer { gameObject = new GameObject { name = "itemSHADOW" } } };
                body.renderers = new Renderer[] { root, new SkinnedMeshRenderer() };
            }

            DebrisObject Gun(int id)
            {
                var sprite = new tk2dBaseSprite { WorldCenter = new Vector2 { x = 1, room = room } };
                var item = new PickupObject { id = id, name = "Gun", sprite = new tk2dBaseSprite { renderer = null } };
                var parent = new DebrisObject { id = id };
                parent.transform.children = new[] { new Transform { pickup = item } };
                parent.transform.sprites = new[] { new tk2dBaseSprite { color = new Color { a = 0.01f } }, sprite, new tk2dBaseSprite() };
                return parent;
            }

            int Scan()
            {
                candidates.Clear();
                counters.BeginScan();
                scanner.Collect(Vector2.zero, room, 6.25f, candidates, counters);
                return candidates[0].instanceId;
            }

            int RendererScan() { return NativePickupSourceScanner.HasDrawnChildRenderer(body, root) ? 1 : 0; }

            void ReenterSprites()
            {
                debris[0] = nested;
                innerCandidates.Clear();
                innerCounters.BeginScan();
                scanner.Collect(Vector2.zero, room, 6.25f, innerCandidates, innerCounters);
                Check(innerCandidates.Count == 1 && innerCandidates[0].instanceId == 21
                    && innerCandidates[0].sprite == nested.transform.sprites[1], "nested gun");
                debris[0] = gun;
            }

            void ReenterRenderers()
            {
                Check(!NativePickupSourceScanner.HasDrawnChildRenderer(hidden, root), "excluded renderers");
            }

            internal void Verify()
            {
                var shown = gun.transform.sprites[1];
                gun.transform.afterSprites = ReenterSprites;
                body.afterRenderers = ReenterRenderers;
                Check(Scan() == 20 && candidates.Count == 1 && candidates[0].sprite == shown
                    && counters.ChildGunHits == 1 && innerCounters.ChildGunHits == 1, "outer gun");
                Check(RendererScan() == 1 && !NativePickupSourceScanner.HasDrawnChildRenderer(null, root), "outer renderer");
                Check(gun.transform.spriteTarget == null || gun.transform.spriteTarget.Count == 0, "sprite references released");
                Check(body.rendererTarget == null || body.rendererTarget.Count == 0, "renderer references released");
                gun.transform.afterSprites = body.afterRenderers = delegate { throw new ApplicationException(); };
                try { Scan(); throw new Exception("lost sprite exception"); } catch (ApplicationException) { }
                try { RendererScan(); throw new Exception("lost renderer exception"); } catch (ApplicationException) { }
                Check(gun.transform.spriteTarget == null || gun.transform.spriteTarget.Count == 0, "sprite exception release");
                Check(body.rendererTarget == null || body.rendererTarget.Count == 0, "renderer exception release");
                gun.transform.afterSprites = body.afterRenderers = null;
                Check(Scan() == 20 && RendererScan() == 1, "reuse after exception");

                var ambiguous = Gun(22);
                ambiguous.transform.children = new[] { ambiguous.transform.children[0], gun.transform.children[0] };
                debris[0] = nested;
                debris.Add(ambiguous);
                debris.Add(gun);
                debris.Add(gun);
                debris.Add(Gun(19));
                debris[4].transform.sprites[1].WorldCenter = new Vector2 { room = new RoomHandler() };
                var mesh = new DebrisObject { id = 25, transform = body, sprite = new tk2dBaseSprite {
                    renderer = new MeshRenderer { enabled = false }, WorldCenter = new Vector2 { x = 2, room = room } } };
                mesh.pickup = new PickupObject { sprite = mesh.sprite };
                debris.Add(mesh);
                var material = shown.outline = new Material { rgb = 39, cutoff = 0.5f, alpha = 0.75f };
                var controller = new PickupHighlightController(this, candidates);
                Time.unscaledTime = 0;
                controller.Tick();
                Check(candidates.Count == 3 && candidates[0].instanceId == 20 && candidates[1].instanceId == 21
                    && candidates[2].sprite == mesh.sprite && candidates[0].sprite == shown, "child, mesh, room, ambiguity, dedupe, tie");
                Check(material.rgb == 255 && material.cutoff == 0 && material.alpha == 1, "highlight child");
                Input.down = KeyCode.V;
                controller.Tick();
                Input.down = KeyCode.None;
                Check(controller.Manual && controller.Selection == 1 && nested.transform.sprites[1].adds == 1
                    && shown.outline == material && material.rgb == 39 && material.cutoff == 0.5f && material.alpha == 0.75f, "switch, restore");
                nested.transform.sprites[1].WorldCenter = new Vector2 { x = 0.5f, room = room };
                Time.unscaledTime = 0.05f;
                controller.Tick();
                Check(controller.Manual && controller.Selection == 0 && candidates[0].instanceId == 21, "manual after reorder");
                debris.Clear();
                debris.Add(mesh);
                Time.unscaledTime = 0.11f;
                controller.Tick();
                Check(!controller.Manual && candidates.Count == 1 && nested.transform.sprites[1].removes == 1
                    && mesh.sprite.outline == null, "remove owned, no outline on hidden mesh root");
            }

            internal void MeasureScans()
            {
                Measure("pickup_child_sprite_3", 16000, Scan);
                Measure("pickup_child_renderer_2", 16000, RendererScan);
                gun.transform.afterSprites = ReenterSprites;
                body.afterRenderers = ReenterRenderers;
                Measure("pickup_nested_sprite", 16000, Scan);
                Measure("pickup_nested_renderer", 16000, RendererScan);
                Check(Scan() == 20 && RendererScan() == 1, "warmed pickup result");
            }
        }

        struct ScopeRect { }
        internal struct Rect
        {
            internal float xMin, yMin, xMax, yMax;
            internal static Rect MinMaxRect(float left, float bottom, float right, float top)
            {
                return new Rect { xMin = left, yMin = bottom, xMax = right, yMax = top };
            }
        }
        enum ViewportType { Gameplay }
        static class Camera { internal static object main = new object(); }
        static class BraveUtility
        {
            internal static Vector2 lower = new Vector2 { x = -3.5f, y = 7.25f };
            internal static Vector2 upper = new Vector2 { x = 28, y = 22 };
            internal static Vector2 ViewportToWorldpoint(Vector2 corner, ViewportType type)
            {
                return corner.x == 0 ? lower : upper;
            }
        }
        sealed class Peer
        {
            internal PlayerViewport viewport;
            internal bool recoveryRequired, hostResumeRequired;
            internal byte assignedSlot;
            internal Guid processIdentity;
        }
        static readonly Guid original = new Guid("00112233-4455-6677-8899-aabbccddeeff");
        static readonly Guid rotated = new Guid("fedcba98-7654-3210-badc-9876543210fe");
        Guid connectionProcessId = original;
        byte mySlot = 1;
        bool sessionStarted = true, IsClient = true, ready = true;
        uint sessionEpoch = 7;
        int hostFloorCounter = 4, manualPeer = 8, sendCalls, dropped, rejected, sentSequence;
        Action<byte[]> observe;

        void ViewportRejected(string reason, Peer peer, byte[] packet) { rejected++; }
        void SendWorldPacket(byte[] packet, int target)
        {
            Check(target == 8, "viewport target");
            sendCalls++;
            if (!ready) { dropped++; return; }
            sentSequence = BitConverter.ToInt32(packet, 24);
            if (observe != null) observe(packet);
        }

        int ReportViewport() { TickPlayerViewport(0.1f); return sentSequence; }

        static byte[] ViewportMessage(byte slot, Guid identity, uint sequence, Rect area, byte[] target)
        {
#if OWNED_VIEWPORT
            return BuildPlayerViewport(slot, identity, sequence, area);
#else
            BuildPlayerViewport(slot, identity, sequence, area, target);
            return target;
#endif
        }

        static void CheckViewport(byte[] packet, byte slot, Guid identity, uint sequence, Rect area)
        {
            Check(packet.Length == 44 && BitConverter.ToUInt32(packet, 0) == 0x4D475445 && packet[4] == 0x7B
                && packet[5] == slot && packet[6] == 0 && packet[7] == 255, "viewport header");
            Check(IsCompletePlayerViewport(packet) == (identity != Guid.Empty), "viewport identity gate");
            byte[] bytes = identity.ToByteArray();
            for (int index = 0; index < 16; index++) Check(bytes[index] == packet[8 + index], "identity encoding");
            Check(BitConverter.ToUInt32(packet, 24) == sequence && BitConverter.ToSingle(packet, 28) == area.xMin
                && BitConverter.ToSingle(packet, 32) == area.yMin && BitConverter.ToSingle(packet, 36) == area.xMax
                && BitConverter.ToSingle(packet, 40) == area.yMax, "sequence / camera rectangle");
        }

        void VerifyViewport()
        {
            var area = Rect.MinMaxRect(-3.5f, 7.25f, 28, 22);
            var other = Rect.MinMaxRect(1, 2, 28, 22);
            var scratch = new byte[44];
            for (int index = 0; index < scratch.Length; index++) scratch[index] = 0xA5;
            scratch = ViewportMessage(2, rotated, uint.MaxValue, other, scratch);
            CheckViewport(scratch, 2, rotated, uint.MaxValue, other);
            scratch[6] = 1;
            Check(!IsCompletePlayerViewport(scratch), "nonzero reserved byte accepted");
            scratch = ViewportMessage(1, Guid.Empty, 0, area, scratch);
            CheckViewport(scratch, 1, Guid.Empty, 0, area);
            scratch = ViewportMessage(3, original, 17, other, scratch);
            CheckViewport(scratch, 3, original, 17, other);
            var initial = BraveUtility.lower;
            IsClient = false; ReportViewport(); IsClient = true;
            sessionStarted = false; ReportViewport(); sessionStarted = true;
            GameManager.Instance.IsFoyer = true; ReportViewport(); GameManager.Instance.IsFoyer = false;
            Camera.main = null; ReportViewport(); Camera.main = new object();
            mySlot = 0; ReportViewport(); mySlot = 1;
            Check(sendCalls == 0 && enemyViewsState.localViewportSequence == 0, "camera and client gates");
            observe = delegate(byte[] outer) {
                CheckViewport(outer, 1, original, 1, area);
                mySlot = 3;
                connectionProcessId = rotated;
                BraveUtility.lower = new Vector2 { x = 1, y = 2 };
                observe = delegate(byte[] inner) {
                    Check(!ReferenceEquals(outer, inner), "overlapping viewport sends");
                    CheckViewport(inner, 3, rotated, 2, other);
                };
                ReportViewport();
                CheckViewport(outer, 1, original, 1, area);
                outer[6] = 99;
            };
            ReportViewport();
            TickPlayerViewport(0.05f);
            Check(sendCalls == 2 && enemyViewsState.localViewportSequence == 2, "10 Hz gate");
            observe = delegate(byte[] packet) { CheckViewport(packet, 3, rotated, 3, other); };
            TickPlayerViewport(0.05f);
            Check(sendCalls == 3, "rotated process after nested call");
            observe = null;
            connectionProcessId = Guid.Empty; ReportViewport();
            connectionProcessId = original;
            BraveUtility.lower = BraveUtility.upper; ReportViewport();
            BraveUtility.lower = new Vector2 { x = float.NaN }; ReportViewport();
            BraveUtility.lower = initial;
            mySlot = 4; ReportViewport(); mySlot = 1;
            Check(sendCalls == 3 && enemyViewsState.localViewportSequence == 7, "malformed samples consume sequence, not sent");
            ready = false; ReportViewport(); ready = true;
            Check(dropped == 1 && sentSequence == 3, "send rejection");
            observe = delegate { throw new ApplicationException(); };
            try { ReportViewport(); throw new Exception("send error lost"); } catch (ApplicationException) { }
            observe = delegate(byte[] packet) { CheckViewport(packet, 1, original, 10, area); };
            Check(ReportViewport() == 10, "resume after rejection and throw");
            observe = null;
            enemyViewsState.localViewportSequence = uint.MaxValue;
            Check(ReportViewport() == 0 && sendCalls == 7, "sequence wrap");

            var peer = new Peer { assignedSlot = 1, processIdentity = original };
            var valid = ViewportMessage(1, original, uint.MaxValue, area, new byte[44]);
            var shortPacket = new byte[43];
            var longPacket = new byte[45];
            Array.Copy(valid, shortPacket, shortPacket.Length);
            Array.Copy(valid, longPacket, valid.Length);
            Check(!IsCompletePlayerViewport(shortPacket) && !IsCompletePlayerViewport(longPacket), "viewport size");
            var wrongRevision = (byte[])valid.Clone();
            wrongRevision[7]--;
            HandlePlayerViewport(wrongRevision, peer);
            HandlePlayerViewport(ViewportMessage(2, original, 3, area, scratch), peer);
            HandlePlayerViewport(ViewportMessage(1, rotated, 3, area, scratch), peer);
            peer.recoveryRequired = true; HandlePlayerViewport(valid, peer); peer.recoveryRequired = false;
            peer.hostResumeRequired = true; HandlePlayerViewport(valid, peer); peer.hostResumeRequired = false;
            Check(rejected == 5 && enemyViewsState.playerViewportAccepted == 0, "viewport participant gates");
            HandlePlayerViewport(valid, peer);
            HandlePlayerViewport(ViewportMessage(1, original, 0, other, scratch), peer);
            float accepted = peer.viewport.receivedAt;
            Time.unscaledTime++;
            HandlePlayerViewport(valid, peer);
            HandlePlayerViewport(ViewportMessage(1, original, 0, area, scratch), peer);
            Check(enemyViewsState.playerViewportAccepted == 2 && peer.viewport.sequence == 0
                && peer.viewport.receivedAt == accepted && peer.viewport.bounds.xMin == 1, "late / duplicate did not refresh");
            peer.processIdentity = rotated;
            HandlePlayerViewport(ViewportMessage(1, rotated, 0, area, scratch), peer);
            Check(enemyViewsState.playerViewportAccepted == 3 && peer.viewport.Matches(rotated, 7, 4), "new process watermark");
        }
    }
}
