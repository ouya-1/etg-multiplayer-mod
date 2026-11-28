using System;
using System.Collections.Generic;
using UnityEngine;

namespace EtgMultiplayer
{
    internal static class Environment
    {
        public static int TickCount;
    }

    public partial class EtgMultiplayerPlugin
    {
        private const uint Magic = 0x4D475445;
        private sealed class Peer { public uint originBinding; }
        private sealed class BabyDragunIdentity { public int ownerSlot; public uint companionKey; }
        private BabyDragunIdentity babyDragunHost, babyDragunView;
        private bool sessionStarted = true;
        private Guid wireSessionId = new Guid("16770000-0000-0000-0000-000000000001");
        private uint sessionEpoch = 1;
        private bool IsClient = true;
        private byte mySlot = 1;
        private int myFloor = 1, hostFloorCounter = 1, manualPeer;
        private uint localBinding = 77, companionSequence;
        private float companionStateTimer, companionNextDefinitionAt;
        private long companionStateRejected, companionDefinitionPending, companionEntriesSent,
            companionStatesSent, companionEntryOverflow, companionEndsSent, companionStateReceived,
            companionEndsReceived, companionDestroyed, companionHoverProxyAwaitingAnchor;
        private int companionProxiesLive, builds, hoverBuilds;
        private string companionLastEvent;
        private bool anchorAvailable = true;
        private Vector2 hoverRoot = new Vector2(5f, 6f);
        private readonly Dictionary<int, Peer> remotePlayers = new Dictionary<int, Peer>();
        private readonly Dictionary<int, Dictionary<uint, CompanionProxy>> companionProxies =
            new Dictionary<int, Dictionary<uint, CompanionProxy>>();
        private readonly List<LocalCompanion> companionLocalLive = new List<LocalCompanion>();
        private readonly List<uint> companionRemovedKeys = new List<uint>();
        private readonly List<int> companionScratchSlots = new List<int>();
        private readonly List<uint> companionScratchKeys = new List<uint>();
        private readonly List<byte[]> sent = new List<byte[]>();
        private static int checks, failures;
        private static readonly tk2dSpriteCollectionData collection = new tk2dSpriteCollectionData();
        private static readonly tk2dSpriteAnimationClip[] resourceClips = MakeClips();

        private static tk2dSpriteAnimationClip[] MakeClips()
        {
            var frames = new tk2dSpriteAnimationFrame[4];
            for (int index = 0; index < frames.Length; index++)
                frames[index] = new tk2dSpriteAnimationFrame { spriteCollection = collection, spriteId = index + 1 };
            return new[] { new tk2dSpriteAnimationClip { name = "source", fps = 10f,
                wrapMode = tk2dSpriteAnimationClip.WrapMode.Loop, frames = frames } };
        }

        private uint LocalOriginBinding() { return localBinding; }
        private void SendWorldPacket(byte[] packet, int peer) { sent.Add(packet); }
        private void BroadcastWorldPacket(byte[] packet) { sent.Add(packet); }
        private void LogCompanionProxy(CompanionProxy proxy) { }
        private bool TryCompanionAnchor(int slot, out Vector2 anchor)
        {
            anchor = new Vector2(300f, -250f);
            return anchorAvailable;
        }
        private bool TryCompanionHoverAnchor(int slot, out Vector2 anchor)
        {
            anchor = hoverRoot;
            return anchorAvailable;
        }
        private bool TryResolveCompanionPrefab(byte kind, string guid, int itemId, string variant, out GameObject prefab)
        {
            prefab = new GameObject();
            if (IsCompanionOrbital(kind)) prefab.orbital = new PlayerOrbital {
                shouldRotate = true, orbitDegreesPerSecond = 120f,
                SpecialID = PlayerOrbital.SpecialOrbitalIdentifier.BABY_DRAGUN
            };
            return true;
        }
        private void BuildCompanionProxy(CompanionProxy proxy, GameObject prefab)
        {
            builds++;
            proxy.go = prefab;
            prefab.transform.position = new Vector3(proxy.pos.x, proxy.pos.y, 0f);
            prefab.sprite = new tk2dBaseSprite { Collection = collection, transform = prefab.transform };
            proxy.sprite = prefab.sprite;
            proxy.clips = resourceClips;
            ReadCompanionProxySettings(proxy, prefab);
        }
        private void BuildCompanionHoverProxy(CompanionProxy proxy)
        {
            hoverBuilds++;
            proxy.go = new GameObject();
            proxy.go.sprite = new tk2dBaseSprite { Collection = collection, transform = proxy.go.transform,
                spriteId = proxy.hoverSpriteId };
            proxy.sprite = proxy.go.sprite;
        }

        private static void Check(bool condition, string name)
        {
            checks++;
            if (!condition) { failures++; Console.WriteLine("FAIL " + name); }
        }
        private static bool Near(float actual, float expected) { return Math.Abs(actual - expected) < 0.002f; }
        private static void Position(CompanionProxy proxy, float horizontal, float vertical, string label)
        {
            Check(Near(proxy.pos.x, horizontal) && Near(proxy.pos.y, vertical)
                && proxy.go != null && Near(proxy.go.transform.position.x, horizontal)
                && Near(proxy.go.transform.position.y, vertical), label);
        }
        private static EtgMultiplayerPlugin Receiver(int slot, uint binding)
        {
            var plugin = new EtgMultiplayerPlugin { mySlot = 3 };
            plugin.remotePlayers[slot] = new Peer { originBinding = binding };
            return plugin;
        }
        private LocalCompanion Source(uint key, byte kind, float horizontal, float vertical, int guidLength)
        {
            var sprite = new tk2dBaseSprite { Collection = collection };
            var animator = new tk2dSpriteAnimator { Library = new tk2dSpriteAnimation { clips = resourceClips },
                CurrentClip = resourceClips[0], CurrentFrame = 1 };
            UnityEngine.Object target;
            if (kind == CompanionKindActor)
            {
                var actor = new AIActor { sprite = sprite, spriteAnimator = animator,
                    specRigidbody = new SpeculativeRigidbody { Velocity = new Vector2(1f, 0f) },
                    companion = new CompanionController() };
                actor.transform.position = new Vector3(horizontal, vertical, 0f);
                sprite.transform = actor.transform;
                target = actor;
            }
            else
            {
                var orbital = new PlayerOrbital { sprite = sprite, spriteAnimator = animator };
                orbital.transform.position = new Vector3(horizontal, vertical, 0f);
                sprite.transform = orbital.transform;
                target = orbital;
            }
            var local = new LocalCompanion { key = key, kind = kind, target = target,
                guid = kind == CompanionKindActor ? new string('a', guidLength) : "",
                itemId = 263, spawnedAt = 10f };
            PrepareCompanionDefinition(local);
            companionLocalLive.Add(local);
            return local;
        }
        private static void Move(LocalCompanion local, float horizontal, float vertical)
        {
            var actor = local.target as AIActor;
            Transform transform = actor != null ? actor.transform : ((PlayerOrbital)local.target).transform;
            transform.position = new Vector3(horizontal, vertical, 0f);
        }
        private static tk2dBaseSprite SourceSprite(LocalCompanion local)
        {
            var actor = local.target as AIActor;
            return actor != null ? actor.sprite : ((PlayerOrbital)local.target).sprite;
        }
        private byte[][] Capture(uint tick, float now)
        {
            Time.unscaledTime = now;
            Environment.TickCount = unchecked((int)tick);
            sent.Clear();
            foreach (LocalCompanion local in companionLocalLive)
            {
                ReadLocalCompanionState(local, local.kind);
                PrepareCompanionDefinition(local);
            }
            SendCompanionState();
            return sent.ToArray();
        }
        private void Receive(byte[] packet, float arrival)
        {
            Time.unscaledTime = arrival;
            HandleCompanionState(packet);
        }
        private CompanionProxy Proxy(int slot, uint key) { return companionProxies[slot][key]; }
        private void Render(CompanionProxy proxy, float sourceTime, float delta)
        {
            Time.unscaledTime = proxy.positionClock.Offset + proxy.positionClock.Delay + sourceTime;
            DriveCompanionProxy(proxy, new Vector2(300f, -250f), delta);
        }

        private static void ProductPathCases()
        {
            foreach (byte kind in new[] { CompanionKindActor, CompanionKindOrbital, CompanionKindOrbitalUpgrade })
            foreach (bool client in new[] { true, false })
            {
                BraveTime.ScaledTimeSinceStartup = 10f;
                GameManager.Instance.PrimaryPlayer.CenterPosition = Vector2.zero;
                var sender = new EtgMultiplayerPlugin { IsClient = client, mySlot = client ? (byte)1 : (byte)0 };
                LocalCompanion local = sender.Source(1u, kind, -3.25f, 7.5f, 32);
                tk2dBaseSprite sprite = SourceSprite(local);
                sprite.FlipX = true;
                sprite.centerOffset = new Vector2(80f, -90f);
                byte[] packet = sender.Capture(1000u, 10f)[0];
                string label = "path kind=" + kind + " client=" + client;
                Check(CompanionsWire.StateHeader == 26 && CompanionsWire.RecordHeaderSize == 18,
                    label + " wire layout is header26 record18");
                Check(packet[5] == (client ? 1 : 0) && BitConverter.ToUInt32(packet, 22) == 1000u,
                    label + " source tick and owner slot sent");
                Check(Near(local.position.x, -3.25f) && Near(local.position.y, 7.5f), label + " actual transform sampled");
                Check(Near(BitConverter.ToSingle(packet, CompanionsWire.StateHeader + 10), -3.25f)
                    && Near(BitConverter.ToSingle(packet, CompanionsWire.StateHeader + 14), 7.5f), label + " XY at record10/14");
                Check(CompanionsWire.IsStateShape(packet, ProtocolRevision), label + " real send passes real shape");
                var receiver = Receiver(packet[5], 77u);
                receiver.Receive(packet, 20f);
                CompanionProxy proxy = receiver.Proxy(packet[5], 1u);
                Check(proxy.positionHistory.Count == 1 && proxy.positionClock.Started && receiver.builds == 1,
                    label + " Handle and Apply seed history and build");
                Check(proxy.wireClip == 0 && proxy.wireFrame == 1 && proxy.flip && proxy.visible,
                    label + " source animation flip and visibility retained");
                receiver.Render(proxy, 0f, 0.01f);
                Position(proxy, -3.25f, 7.5f, label + " Drive uses source XY despite unrelated owner anchor");
                Check(proxy.sprite.FlipX && receiver.companionStateRejected == 0, label + " rendered source flip");
            }
        }

        private static void TrajectoryCases()
        {
            foreach (byte kind in new[] { CompanionKindActor, CompanionKindOrbital, CompanionKindOrbitalUpgrade })
            {
                var sender = new EtgMultiplayerPlugin();
                var receiver = Receiver(1, 77u);
                LocalCompanion local = sender.Source(1u, kind, 0f, 0f, 32);
                receiver.Receive(sender.Capture(1000u, 10f)[0], 20f);
                CompanionProxy proxy = receiver.Proxy(1, 1u);
                receiver.Render(proxy, 0f, 0.001f);
                Move(local, 4f, 0f);
                receiver.Receive(sender.Capture(1120u, 10.12f)[0], 20.12f);
                receiver.Render(proxy, 0.06f, 0.001f);
                Position(proxy, 2f, 0f, "first segment midpoint kind=" + kind);
                Move(local, 4f, 4f);
                receiver.Receive(sender.Capture(1240u, 10.24f)[0], 20.24f);
                receiver.Render(proxy, 0.18f, 0.001f);
                Position(proxy, 4f, 2f, "polyline corner follows second leg kind=" + kind);
                receiver.Receive(sender.Capture(1360u, 10.36f)[0], 20.36f);
                receiver.Render(proxy, 0.30f, 0.001f);
                Position(proxy, 4f, 4f, "stationary source does not move toward owner kind=" + kind);
                int pausedFrame = proxy.frame;
                float pausedRotation = proxy.go.transform.localRotation.z;
                Move(local, 1f, 4f);
                receiver.Receive(sender.Capture(1480u, 10.48f)[0], 20.48f);
                receiver.Render(proxy, 0.48f, 0f);
                Position(proxy, 4f, 4f, "pause freezes XY with pending state kind=" + kind);
                Check(proxy.frame == pausedFrame && Near(proxy.go.transform.localRotation.z, pausedRotation),
                    "pause freezes animation and rotation kind=" + kind);
                receiver.Render(proxy, 0.48f, 0.001f);
                Position(proxy, 1f, 4f, "resume draws admitted latest sample kind=" + kind);
                receiver.Render(proxy, 2f, 0.02f);
                Position(proxy, 1f, 4f, "moving last segment clamps latest without extrapolation kind=" + kind);
            }
        }

        private static void RotationCases()
        {
            foreach (byte kind in new[] { CompanionKindOrbital, CompanionKindOrbitalUpgrade })
            {
                BraveTime.ScaledTimeSinceStartup = 10f;
                var sender = new EtgMultiplayerPlugin();
                var receiver = Receiver(1, 77u);
                sender.Source(1u, kind, 3f, 2f, 32);
                receiver.Receive(sender.Capture(1000u, 10f)[0], 20f);
                CompanionProxy proxy = receiver.Proxy(1, 1u);
                Check(proxy.sineMotion, "SpecialID retained for BabyDragun partial kind=" + kind);
                receiver.Render(proxy, 0f, 0.01f);
                float firstRotation = proxy.go.transform.localRotation.z;
                BraveTime.ScaledTimeSinceStartup += 0.05f;
                receiver.Render(proxy, 0.05f, 0.05f);
                Check(Near(CompanionsWire.ShortestAngleDelta(firstRotation, proxy.go.transform.localRotation.z), 6f),
                    "rotation continues at native speed between packets kind=" + kind);
                Position(proxy, 3f, 2f, "smooth rotation never synthesizes XY kind=" + kind);
                proxy.shouldRotate = false;
                float disabledRotation = proxy.go.transform.localRotation.z;
                BraveTime.ScaledTimeSinceStartup += 0.1f;
                receiver.Render(proxy, 0.15f, 0.1f);
                Check(Near(proxy.go.transform.localRotation.z, disabledRotation), "shouldRotate gate retained kind=" + kind);
                Position(proxy, 3f, 2f, "disabled rotation also leaves sampled XY kind=" + kind);
            }
        }

        private static void SplitCases()
        {
            var sender = new EtgMultiplayerPlugin();
            for (uint key = 1u; key <= 20u; key++) sender.Source(key, CompanionKindActor, key, -key, 40);
            byte[][] packets = sender.Capture(1000u, 10f);
            Check(packets.Length == 2 && packets[0][6] == 19 && packets[1][6] == 1, "20 maximal definitions split 19+1");
            Check(BitConverter.ToUInt32(packets[1], 8) == unchecked(BitConverter.ToUInt32(packets[0], 8) + 1u),
                "each split packet has its own source sequence");
            Check(BitConverter.ToUInt32(packets[0], 22) == 1000u && BitConverter.ToUInt32(packets[1], 22) == 1000u,
                "split packets share the sampling tick");
            foreach (byte[] packet in packets)
                Check(packet.Length <= 1164 && CompanionsWire.IsStateShape(packet, ProtocolRevision), "every split fits and parses");
            var receiver = Receiver(1, 77u);
            receiver.Receive(packets[0], 20f);
            Check(receiver.companionProxies[1].Count == 19, "first chunk only creates its 19 identities");
            receiver.Receive(packets[1], 20f);
            Check(receiver.companionProxies[1].Count == 20, "second chunk adds without deleting first chunk");
            CompanionProxy twentieth = receiver.Proxy(1, 20u);
            GameObject twentiethRoot = twentieth.go;
            Move(sender.companionLocalLive[0], 2f, -1f);
            byte[][] next = sender.Capture(1120u, 10.12f);
            receiver.Receive(next[0], 20.12f);
            Time.unscaledTime = 20.5f;
            receiver.TickCompanionProxies(0.01f);
            Check(receiver.companionProxies[1].Count == 20 && receiver.companionProxiesLive == 20
                && ReferenceEquals(receiver.Proxy(1, 20u), twentieth) && twentieth.go == twentiethRoot,
                "lost second chunk does not delete absent identities or presentation");
            Position(twentieth, 20f, -20f, "missing record holds actual last XY");
            var reordered = Receiver(1, 77u);
            reordered.Receive(packets[1], 20f);
            reordered.Receive(packets[0], 20.01f);
            Check(reordered.companionProxies[1].Count == 1 && reordered.companionStateRejected == 1,
                "older split sequence cannot rewind namespace");
            reordered.Receive(next[0], 20.12f);
            reordered.Receive(next[1], 20.12f);
            Check(reordered.companionProxies[1].Count == 20, "next snapshot repairs reordered or lost chunk");
        }

        private static void BindingAndEndsCases()
        {
            var sender = new EtgMultiplayerPlugin();
            LocalCompanion local = sender.Source(1u, CompanionKindActor, 1f, 2f, 32);
            var receiver = Receiver(1, 77u);
            byte[] initial = sender.Capture(1000u, 10f)[0];
            receiver.Receive(initial, 20f);
            CompanionProxy original = receiver.Proxy(1, 1u);
            GameObject originalRoot = original.go;
            Move(local, 2f, 3f);
            byte[] previous = sender.Capture(1120u, 10.12f)[0];
            receiver.Receive(previous, 20.12f);
            Check(original.positionHistory.Count == 2, "pre-binding history has two samples");
            receiver.remotePlayers[1].originBinding = 88u;
            sender.localBinding = 88u;
            sender.companionSequence = 0;
            Move(local, 80f, -20f);
            byte[] replacement = sender.Capture(50u, 10.24f)[0];
            receiver.Receive(replacement, 20.24f);
            CompanionProxy current = receiver.Proxy(1, 1u);
            Check(originalRoot.destroyed && !ReferenceEquals(original, current) && current.positionHistory.Count == 1
                && Near(current.latestPositionTime, 0f), "binding replacement resets history tick base and sequence namespace");
            receiver.Render(current, 0f, 0.01f);
            Position(current, 80f, -20f, "binding replacement starts at its own actual XY");
            receiver.Receive(previous, 20.25f);
            Check(ReferenceEquals(receiver.Proxy(1, 1u), current) && current.positionHistory.Count == 1,
                "previous binding state cannot contaminate new history");
            sender.companionLocalLive.Clear();
            sender.companionRemovedKeys.Add(1u);
            sender.sent.Clear();
            sender.SendCompanionEnds();
            byte[] ending = sender.sent[0];
            Check(CompanionsWire.IsEndsShape(ending, ProtocolRevision), "actual Ends sender keeps its own shape");
            Time.unscaledTime = 20.3f;
            GameObject currentRoot = current.go;
            receiver.HandleCompanionEnds(ending);
            Check(currentRoot.destroyed && !receiver.companionProxies.ContainsKey(1), "Ends removes proxy root and identity");
            receiver.Receive(replacement, 20.31f);
            receiver.HandleCompanionEnds(ending);
            Check(!receiver.companionProxies.ContainsKey(1), "old state and duplicate Ends cannot resurrect identity");
            sender.companionRemovedKeys.Clear();
            sender.Source(2u, CompanionKindActor, -2f, 3f, 32);
            receiver.Receive(sender.Capture(170u, 10.36f)[0], 20.36f);
            CompanionProxy survivor = receiver.Proxy(1, 2u);
            receiver.HandleCompanionEnds(ending);
            Check(ReferenceEquals(receiver.Proxy(1, 2u), survivor) && survivor.go != null,
                "delayed Ends cannot delete a newer different identity");
        }

        private static void LeaseAndDefinitionCases()
        {
            var sender = new EtgMultiplayerPlugin();
            LocalCompanion local = sender.Source(1u, CompanionKindActor, 1f, 2f, 32);
            var receiver = Receiver(1, 77u);
            receiver.Receive(sender.Capture(1000u, 10f)[0], 30f);
            CompanionProxy proxy = receiver.Proxy(1, 1u);
            GameObject oldRoot = proxy.go;
            Time.unscaledTime = 31.59f;
            receiver.TickCompanionProxies(0f);
            Check(proxy.go == oldRoot && !oldRoot.destroyed, "wall lease retains presentation before 1.6 seconds");
            Time.unscaledTime = 31.61f;
            receiver.TickCompanionProxies(0f);
            Check(oldRoot.destroyed && proxy.go == null && receiver.companionProxies[1].ContainsKey(1u)
                && proxy.hasDefinition, "paused wall lease retires presentation while retaining identity");
            sender.Capture(3100u, 12.1f);
            Move(local, 4f, 5f);
            byte[] compact = sender.Capture(3220u, 12.22f)[0];
            Check((compact[CompanionsWire.StateHeader + 4] & CompanionsWire.FlagDefinition) == 0,
                "steady packet actually omits definition");
            receiver.Receive(compact, 31.7f);
            Check(proxy.go != null && !ReferenceEquals(proxy.go, oldRoot), "compact packet rebuilds cached identity after lease suspension");
            receiver.Render(proxy, 10f, 0.01f);
            Position(proxy, 4f, 5f, "rebuilt proxy retains actual new sample");
            Time.unscaledTime = 46.71f;
            receiver.TickCompanionProxies(0f);
            Check(!receiver.companionProxies.ContainsKey(1), "paused wall lease expires identity after 15 seconds");
            var lateJoin = Receiver(1, 77u);
            lateJoin.Receive(compact, 32f);
            CompanionProxy pending = lateJoin.Proxy(1, 1u);
            Check(!pending.hasDefinition && pending.go == null && pending.positionHistory.Count == 1,
                "lost definition leaves sampled identity pending without invented prefab");
            lateJoin.Receive(sender.Capture(5320u, 14.32f)[0], 34.1f);
            Check(pending.hasDefinition && pending.go != null, "periodic actual definition resend restores pending identity");
        }

        private LocalCompanion HoverSource()
        {
            GameManager.Instance.PrimaryPlayer.transform.position = new Vector3(10f, 20f, 0f);
            var sprite = new tk2dBaseSprite { spriteId = 5, FlipY = true, Collection = collection,
                transform = new Transform { position = new Vector3(12.5f, 18.5f, 0f),
                    rotation = Quaternion.Euler(0f, 0f, 90f) } };
            var local = new LocalCompanion { key = 1u, kind = CompanionKindHover,
                target = new HoveringGunController { sprite = sprite }, hoverTargetGunId = 100,
                hoverCreatorKind = CompanionsWire.HoverCreatorKindWeapon, hoverCreatorIndex = 2,
                position = new Vector2(900f, -800f), spawnedAt = 10f };
            companionLocalLive.Add(local);
            return local;
        }

        private static void HoverCases()
        {
            var sender = new EtgMultiplayerPlugin();
            LocalCompanion local = sender.HoverSource();
            var receiver = Receiver(1, 77u);
            byte[] first = sender.Capture(1000u, 10f)[0];
            Check(CompanionsWire.IsStateShape(first, ProtocolRevision) && Near(local.hoverRelX, 2.5f)
                && Near(local.hoverRelY, -1.5f), "hover actual source still samples dedicated relative pose");
            receiver.Receive(first, 20f);
            CompanionProxy proxy = receiver.Proxy(1, 1u);
            Check(proxy.positionHistory.Count == 0 && !proxy.positionClock.Started && receiver.builds == 0,
                "hover bypasses XY history and actor construction");
            receiver.DriveCompanionHoverProxy(proxy, receiver.hoverRoot, 0f);
            Position(proxy, 7.5f, 4.5f, "hover uses anchor plus relative pose rather than record XY");
            Check(proxy.sprite.FlipY && Near(proxy.go.transform.rotation.z, 90f) && proxy.visible,
                "hover preserves dedicated flip aim and visibility");
            GameObject originalRoot = proxy.go;
            var sprite = ((HoveringGunController)local.target).sprite;
            sprite.FlipY = false;
            sprite.transform.position = new Vector3(15f, 20f, 0f);
            sprite.transform.rotation = Quaternion.Euler(0f, 0f, 180f);
            receiver.Receive(sender.Capture(1120u, 10.12f)[0], 20.12f);
            receiver.DriveCompanionHoverProxy(proxy, receiver.hoverRoot, 0f);
            Position(proxy, 10f, 6f, "hover updated relative pose remains direct during pause");
            Check(proxy.go == originalRoot && receiver.hoverBuilds == 1 && !proxy.sprite.FlipY
                && Near(proxy.go.transform.rotation.z, 180f), "hover pose changes do not rebuild identity");
            sprite.renderer.enabled = false;
            receiver.Receive(sender.Capture(1240u, 10.24f)[0], 20.24f);
            receiver.DriveCompanionHoverProxy(proxy, receiver.hoverRoot, 0f);
            Check(!proxy.visible && !proxy.sprite.renderer.enabled, "hover invisible pose hides existing renderer");
            sprite.renderer.enabled = true;
            local.hoverTargetGunId = 107; // Actual stock gun slot (101 is empty).
            receiver.Receive(sender.Capture(1360u, 10.36f)[0], 20.36f);
            Check(originalRoot.destroyed && proxy.go != null && proxy.go != originalRoot && receiver.hoverBuilds == 2,
                "hover binding identity change rebuilds exactly once");
        }

        private static void InvalidFloatCases()
        {
            foreach (byte kind in new[] { CompanionKindActor, CompanionKindOrbital, CompanionKindOrbitalUpgrade, CompanionKindHover })
            {
                var sender = new EtgMultiplayerPlugin();
                if (kind == CompanionKindHover) sender.HoverSource();
                else sender.Source(1u, kind, 1f, 2f, 32);
                byte[] valid = sender.Capture(1000u, 10f)[0];
                foreach (float invalid in new[] { float.NaN, float.PositiveInfinity, float.NegativeInfinity })
                foreach (int offset in new[] { 10, 14 })
                {
                    var malformed = (byte[])valid.Clone();
                    BitConverter.GetBytes(invalid).CopyTo(malformed, CompanionsWire.StateHeader + offset);
                    var receiver = Receiver(1, 77u);
                    Check(!CompanionsWire.IsStateShape(malformed, ProtocolRevision), "non-finite XY rejected kind=" + kind + " offset=" + offset);
                    receiver.Receive(malformed, 20f);
                    Check(receiver.companionProxies.Count == 0 && receiver.companionCursors.Count == 0
                        && receiver.companionStateRejected == 1, "invalid XY cannot partially apply or advance cursor kind=" + kind);
                    receiver.Receive(valid, 20.01f);
                    Check(receiver.companionProxies[1].Count == 1, "valid same-sequence packet survives prior malformed XY kind=" + kind);
                }
            }
            var two = new EtgMultiplayerPlugin();
            two.Source(1u, CompanionKindActor, 1f, 2f, 32);
            two.Source(2u, CompanionKindActor, 3f, 4f, 32);
            byte[] packet = two.Capture(1000u, 10f)[0];
            int second = CompanionsWire.StateHeader + CompanionsWire.RecordHeaderSize + packet[CompanionsWire.StateHeader + 9];
            BitConverter.GetBytes(float.NaN).CopyTo(packet, second + 14);
            var target = Receiver(1, 77u);
            target.Receive(packet, 20f);
            Check(target.companionProxies.Count == 0, "bad second record rejects whole packet before first record application");
        }

        public static int RunCompanionPosition()
        {
            ProductPathCases();
            TrajectoryCases();
            RotationCases();
            SplitCases();
            BindingAndEndsCases();
            LeaseAndDefinitionCases();
            HoverCases();
            InvalidFloatCases();
            Console.WriteLine("COMPANION_POSITION checks=" + checks + " failures=" + failures + " native=false");
            return failures == 0 ? 0 : 1;
        }
    }
}

public static class CompanionPositionEntry
{
    public static int Main() { return EtgMultiplayer.EtgMultiplayerPlugin.RunCompanionPosition(); }
}
