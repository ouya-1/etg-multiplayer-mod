using System;
using System.Runtime.InteropServices;
using System.Collections.Generic;
using System.Net;
using System.Text;
using UnityEngine;

namespace EtgMultiplayer
{
    internal sealed partial class CompatPickupWireMap
    {
        // Older C402 hosts ignore unknown Hello bits. Both Hello and SlotAssign
        // already require an exact online layout, distinct from the saved catalog.
        internal void BindBlankAckLayout()
        {
            // 0x84, layout 1: requester binding. This mix flips the low bit
            // for any prior stamp, so identical content cannot match layout 0.
            LayoutStamp = CompatCatalogHello.Mix(LayoutStamp, 0x8401);
        }
    }

    internal sealed class ParticipantIdentityFlow
    {
        [StructLayout(LayoutKind.Explicit)]
        internal struct IdentityWireBits
        {
            [FieldOffset(0)] public uint Word;
            [FieldOffset(0)] private byte B0;
            [FieldOffset(1)] private byte B1;
            [FieldOffset(2)] private byte B2;
            [FieldOffset(3)] private byte B3;

            public static void Write(byte[] data, int at, int value)
            {
                Write(data, at, unchecked((uint)value));
            }

            public static void Write(byte[] data, int at, uint value)
            {
                Check(data, at, 4);
                IdentityWireBits bits = new IdentityWireBits { Word = value };
                data[at] = bits.B0;
                data[at + 1] = bits.B1;
                data[at + 2] = bits.B2;
                data[at + 3] = bits.B3;
            }

            private static void Check(byte[] data, int at, int size)
            {
                if (data == null) throw new ArgumentNullException("data");
                if (at < 0) throw new ArgumentOutOfRangeException("at");
                if (at > data.Length - size) throw new ArgumentException("Destination too short.");
            }
        }

        internal const byte MsgHello = 0x09;
        internal const byte HelloRequesterBoundBlankAck = 1 << 3;
        // 15: enemy snapshots carry a per-entity sample sequence (B1, plan 6.1).
        // A 14 client cannot be mixed into a 15 session: the enemy record grew
        // from 12 to 16 bytes, so an old decoder would read the sequence bytes
        // as the next entity's id.
        // 17: the player state packet grew by a 4-byte monotonic pose sequence
        // (F3) and the first networked world-coin messages joined (C batch),
        // so a 16 session cannot decode 17 traffic.
        // 18 (R2): every gameplay datagram rides the 36-byte identity envelope
        // (WireSessionId + OriginBindingId + explicit scope), the player pose
        // adds a 4-byte source tick, and the blank/environment transaction
        // streams are namespaced by (WireSession, incarnation, floor, domain).
        // A 17 peer is refused by the handshake instead of being mis-decoded.
        internal const byte ProtocolRevision = WireProtocol.Revision;

        // R2 identity state.  A WireSessionId identifies one host process
        // session; it changes when a new host process takes over (resume or
        // coordinated restart) and is carried in every envelope, so a pose from
        // an older host process can never be applied as if it were current.

        // The binding the host granted this client.  Outgoing datagrams must
        // carry it: the host attributes every gameplay datagram to the binding
        // its own connection table recorded, not to whatever the packet claims.

        // Deterministic on purpose: both ends derive the same Guid from values
        // they already share, so the identity is checkable without inventing
        // another round trip.
        internal static Guid DeriveGuid(string material)
        {
            try
            {
                byte[] hash = new System.Security.Cryptography.MD5CryptoServiceProvider()
                    .ComputeHash(Encoding.UTF8.GetBytes(material));
                return new Guid(hash);
            }
            catch (Exception)
            {
                return Guid.Empty;
            }
        }

        // The host mints a wire session when it opens one; a client adopts the
        // one it is told about.  Either way the value only moves forward.
        internal static void BeginWireSession(EtgMultiplayerPlugin.ParticipantIdentityPort port)
        {
            port.ResetGoopWireSession();
            port.wireAdmission.BeginHost(DeriveGuid("etgm-wire-session|" + port.participantId.ToString("N") + "|"
                + port.boundPort.ToString() + "|" + (++port.wireSessionHolders).ToString()
                + "|" + DateTime.UtcNow.Ticks.ToString()));
            port.originBindings.Clear();
            port.localIncarnationId = Guid.Empty;
            port.connectionNonce = 0;
            port.LogBoth("Wire session " + WireSessionKey.ShortId(port.wireSessionId) + " opened");
        }

        // The session must exist as soon as this process can send or accept
        // gameplay traffic - a host that opens its lobby before starting the
        // run already sends poses, and a bare pose is refused under protocol 18.
        internal static void EnsureWireSession(EtgMultiplayerPlugin.ParticipantIdentityPort port)
        {
            if (port.wireSessionId == Guid.Empty) BeginWireSession(port);
        }

        // A client accepts the host's wire session; every change of that id is a
        // real incarnation change and resets the pose namespaces.
        internal static bool AcceptWireSession(EtgMultiplayerPlugin.ParticipantIdentityPort port, Guid candidate)
        {
            if (!WireSessionAdmissionIdentityCore.CanAcceptClient(port.wireSessionId, candidate)) return false;
            if (port.wireSessionId != Guid.Empty) port.ClearGoopState();
            port.ResetGoopWireSession();
            port.wireAdmission.AcceptClient(candidate);
            port.originBindings.Clear();
            port.localIncarnationId = Guid.Empty;
            port.connectionNonce = 0;
            return true;
        }

        // The incarnation of this process inside the current wire session.  A
        // reconnect inside the same process mints a new one: the host must not
        // treat a re-attached client as the same origin.
        internal static Guid EnsureLocalIncarnation(EtgMultiplayerPlugin.ParticipantIdentityPort port)
        {
            if (port.localIncarnationId != Guid.Empty) return port.localIncarnationId;
            string material = "etgm-incarnation|" + (port.IsClient ? "client|" : "host|")
                + port.participantId.ToString("N") + "|" + port.wireSessionId.ToString("N") + "|" + port.connectionNonce.ToString();
            port.localIncarnationId = DeriveGuid(material);
            if (port.localIncarnationId == Guid.Empty) port.localIncarnationId = Guid.NewGuid();
            return port.localIncarnationId;
        }

        // A brand new connection for this client (reconnect, reload) gets a new
        // incarnation; the host is told through the binding it hands back.
        internal static void RotateLocalIncarnation(EtgMultiplayerPlugin.ParticipantIdentityPort port, string reason)
        {
            port.ClearLocalAttempts();
            port.connectionNonce++;
            port.localIncarnationId = Guid.Empty;
            EnsureLocalIncarnation(port);
            port.LogBoth("Local incarnation rotated (" + reason + ") -> "
                + WireSessionKey.ShortId(port.localIncarnationId));
        }

        internal static uint LocalOriginBinding(EtgMultiplayerPlugin.ParticipantIdentityPort port)
        {
            if (port.IsClient) return port.localOriginBinding;
            return port.originBindings.Bind(port.participantId, EnsureLocalIncarnation(port));
        }

        // The binding the host uses for a client connection, allocated when the
        // connection is attached and released with it (so a late datagram from
        // the old connection fails to resolve instead of applying).
        internal static uint BindPeerOrigin(EtgMultiplayerPlugin.ParticipantIdentityPort port, EtgMultiplayerPlugin.Peer peer)
        {
            if (peer == null || peer.participantId == Guid.Empty) return 0u;
            if (peer.originBinding != 0u) return peer.originBinding;
            if (peer.incarnationId == Guid.Empty) peer.incarnationId = Guid.NewGuid();
            peer.originBinding = port.originBindings.Bind(peer.participantId, peer.incarnationId);
            port.ClearSlotVitalsEquipment(peer.assignedSlot);
            return peer.originBinding;
        }

        // Called when a connection is replaced: the old namespace must not be
        // resolvable any more, so a late datagram from it is refused instead of
        // being applied to the new peer.
        internal static void ReleasePeerOrigin(EtgMultiplayerPlugin.ParticipantIdentityPort port, EtgMultiplayerPlugin.Peer peer)
        {
            if (peer == null || peer.originBinding == 0u) return;
            port.ReleaseAttempts(peer.originBinding);
            port.originBindings.Release(peer.originBinding);
            peer.originBinding = 0u;
            peer.spiceStage = 0;
            peer.spiceSequence = 0;
            peer.hasClover = peer.hasChestFriendship = peer.hasBankBag = false;
            peer.cloverSequence = 0;
            if (peer.participantId != Guid.Empty)
                port.RetireCoinAnnounceWindow(peer.participantId, peer.incarnationId);
            peer.incarnationId = Guid.Empty;
            peer.superhot = new EtgMultiplayerPlugin.SuperhotSample();
            peer.superhotSequence = 0;
            peer.superhotFloor = 0;
            port.RetirePlayerShotPeer(peer);
        }

        internal static void InitializeParticipantIdentity(EtgMultiplayerPlugin.ParticipantIdentityPort port)
        {
            // Admission still requires exact compatibility. Audio negotiates separately per Open.
            port.authoredAudioSackEnabled = port.Config.Bind("Network", "AuthoredAudioSack", true,
                "Offer cumulative audio acknowledgments when both ends opt in. Restart to apply.").Value;
            string requested = null;
            string[] args = Environment.GetCommandLineArgs();
            for (int i = 0; i + 1 < args.Length; i++)
                if (args[i] == "-etgm-client-id") requested = args[i + 1];
            if (requested == null)
                requested = port.Config.Bind("Network", "ParticipantId", Guid.NewGuid().ToString("N"),
                    "Stable participant identity. Each installation must use a different value.").Value;
            else port.identityTailState.explicitParticipantId = true;
            try { port.participantId = new Guid(requested); }
            catch (FormatException) { port.participantId = Guid.Empty; }
            if (port.participantId == Guid.Empty)
            {
                port.participantId = Guid.NewGuid();
                port.LogBoth("Invalid ParticipantId; using a temporary identity for this process.");
            }
        }

        // Multiple instances launched from one installation share the config
        // ParticipantId, which makes the host's self-connection guard reject
        // every same-machine client after any re-attach. Derive a per-port
        // identity instead: simultaneously bound ports are unique, and the
        // auto-avoided port is stable for a fixed launch order, so restarts
        // usually keep the same identity.
        internal static void ApplyPortScopedIdentity(EtgMultiplayerPlugin.ParticipantIdentityPort port)
        {
            if (port.identityTailState.explicitParticipantId || port.boundPort <= 0 || port.participantId == Guid.Empty) return;
            try
            {
                string material = port.participantId.ToString("N") + "|"
                    + Environment.MachineName + "|" + port.boundPort;
                byte[] hash = new System.Security.Cryptography.MD5CryptoServiceProvider()
                    .ComputeHash(System.Text.Encoding.UTF8.GetBytes(material));
                port.participantId = new Guid(hash);
                port.LogBoth("Participant identity derived for port " + port.boundPort
                    + ": " + port.participantId.ToString("N"));
            }
            catch (Exception e)
            {
                port.LogBoth("Port-scoped identity derivation failed: " + e.Message);
            }
        }

        internal static Guid ReadParticipantId(byte[] packet, int offset)
        {
            return EnvelopeCodec.ReadGuid(packet, offset);
        }

        // Identity is control traffic, so it carries its own wire/epoch rather
        // than relying on a gameplay envelope. Only the host names other slots.
        internal static byte[] BuildIdentityPacket(EtgMultiplayerPlugin.ParticipantIdentityPort port, int slot, byte character, Guid identity)
        {
            if (slot < 0 || slot > port.MaxPeers || character > port.MaxLobbyCharacterIdentity
                || identity == Guid.Empty || !port.EnsureIdentityAnnouncementNamespace()) return null;
            uint binding = 0u;
            if (port.IsClient ? slot == port.mySlot && port.mySlot > 0 : port.hosting && slot == 0)
            {
                if (identity != port.participantId) return null;
                binding = LocalOriginBinding(port);
            }
            else
            {
                if (port.IsClient || !port.hosting || slot == 0) return null;
                EtgMultiplayerPlugin.Peer peer = port.FindPeerBySlot(slot);
                if (peer == null || !peer.contentVerified || peer.participantId != identity) return null;
                binding = peer.originBinding;
            }
            if (binding == 0u) return null;
            byte[] packet = new byte[port.IdentityAnnouncementSize];
            Array.Copy(port.BuildPacket(port.MsgIdentity, (byte)slot, Vector3.zero, character), packet, port.PacketSize);
            packet[7] = ProtocolRevision;
            Array.Copy(identity.ToByteArray(), 0, packet, 8, 16);
            IdentityWireBits.Write(packet, 24, binding);
            Array.Copy(port.wireSessionId.ToByteArray(), 0, packet, 28, 16);
            IdentityWireBits.Write(packet, 44, port.sessionStarted ? port.sessionEpoch : 0u);
            IdentityWireBits.Write(packet, 48, port.identityAnnouncementSequenceCore.AdvanceForPacket());
            IdentityWireBits.Write(packet, 52, port.IsClient ? port.lastRosterRevision : port.rosterRevision);
            return packet;
        }

        internal static void TickParticipantHello(EtgMultiplayerPlugin.ParticipantIdentityPort port, float dt)
        {
            if (!port.IsClient || !port.TransportReady) return;
            if (port.link == LinkState.Connected && port.connectionRetryCount != 0)
            {
                port.connectionRetryTimer = 0f;
                port.connectionRetryCount = 0;
            }
            if (port.link == LinkState.Connecting && port.sinceLastRx >= port.PeerTimeout)
            {
                port.connectionRetryTimer -= dt;
                if (port.connectionRetryTimer <= 0f)
                {
                    port.connectionRetryCount++;
                    port.connectionRetryTimer = Mathf.Min(8f, 0.5f * (float)Math.Pow(2, Math.Min(port.connectionRetryCount, 4)));
                    port.runIdentityHello.RequestImmediateHello();
                    port.LogBoth("Connection retry " + port.connectionRetryCount + " to " + port.RetryTarget);
                }
            }
            // An unsendable transport must not consume any of the hello interval.
            if (!port.runIdentityHello.TryBeginHello(port.PeerSendable(port.manualPeer), dt)) return;
            // R5 (plan 8.2.6 first half): the hello carries the content manifest
            // fingerprint of this install, so the host can refuse a peer that
            // cannot resolve the session's content at join time instead of
            // dropping unknown entities later.
            uint content = LocalContentFingerprint(port);
            // A hello without a real manifest is indistinguishable from a peer
            // that cannot resolve the session's content, so wait for the databases
            // instead of sending a claim we cannot back.
            if (content == 0u)
            {
                port.runIdentityHello.DeferForMissingFingerprint();
                // Held back, not silently ignored: the deferral is recorded once
                // per state change and logged with its reason, because a silent
                // hold looks exactly like a lost datagram in a real run.
                if (!port.identityTailState.contentHelloHeld)
                {
                    port.identityTailState.contentHelloHeld = true;
                    port.contentManifestHeldBack++;
                    NoteContentDeferral(port, "client");
                }
                return;
            }
            if (port.identityTailState.contentHelloHeld)
            {
                port.identityTailState.contentHelloHeld = false;
                port.LogBoth("Hello released: content manifest 0x" + content.ToString("X8"));
            }
            byte[] packet = new byte[ContentManifest.HelloSize + CompatCatalogHello.TrailerBytes];
            Array.Copy(port.BuildPacket(MsgHello, port.mySlot, Vector3.zero, ProtocolRevision), packet, port.PacketSize);
            // Bits 0..2: checkpoint deflate, 0x77 visual shells, stable transmogrify VFX tokens.
            packet[7] = 1 | 2 | 4 | HelloRequesterBoundBlankAck;
            Array.Copy(port.participantId.ToByteArray(), 0, packet, 8, 16);
            Array.Copy(port.connectionProcessId.ToByteArray(), 0, packet, 24, 16);
            IdentityWireBits.Write(packet, ContentManifest.HelloFingerprintOffset, content);
            Array.Copy(port.admissionAttemptId.ToByteArray(), 0, packet, ContentManifest.HelloAttemptOffset, 16);
            IdentityWireBits.Write(packet, ContentManifest.HelloCompatibilityOffset, WireProtocol.CompatibilityRevision);
            CompatCatalogHello.Write(packet, ContentManifest.HelloSize, port.pickupWireMap.CatalogStamp, port.pickupWireMap.LayoutStamp);
            port.SendTo(packet, port.manualPeer);
        }

        // The content this install can serve/resolve: enemy prefabs it can load
        // and guns it can spawn bullets from.  Computed once; both sides of a
        // matching install derive the same value because the order is canonical.

        internal sealed class IdentityTailState
        {
            internal bool explicitParticipantId;
            internal bool contentFingerprintReady;
            // Why the manifest is not ready yet (`enemies=N guns=M` plus the load
            // error, if any): a deferred handshake must be diagnosable from the log.
            internal string contentFingerprintDetail = "not computed";
            internal string contentFingerprintError;
            internal bool contentHelloHeld;
            internal float contentDeferralLogTimer;
            internal float contentPrewarmTimer;
            internal bool contentPrewarmRan;
            internal bool contentPrewarmFailureLogged;
        }

        // A deferred handshake must say why: silently waiting on the content
        // manifest looks identical to a lost hello on the wire.  Throttled to one
        // line per two seconds so a peer retrying every 0.25s cannot flood it.
        internal static void NoteContentDeferral(EtgMultiplayerPlugin.ParticipantIdentityPort port, string side)
        {
            float now = Time.realtimeSinceStartup;
            if (now - port.identityTailState.contentDeferralLogTimer < 2f) return;
            port.identityTailState.contentDeferralLogTimer = now;
            port.LogBoth("Hello deferred (" + side + "): content manifest not ready, "
                + port.identityTailState.contentFingerprintDetail);
        }

        internal static uint LocalContentFingerprint(EtgMultiplayerPlugin.ParticipantIdentityPort port)
        {
            if (port.identityTailState.contentFingerprintReady) return port.contentFingerprint;
            List<string> guids = new List<string>();
            List<int> guns = new List<int>();
            try
            {
                // Touch the singletons: `HasInstance` is false until something asks
                // for the database, and a client that never asks would neither send
                // a hello nor accept one (a real run deadlocked exactly that way).
                EnemyDatabase enemyDb = EnemyDatabase.Instance;
                if (enemyDb != null && enemyDb.Entries != null)
                    foreach (EnemyDatabaseEntry entry in enemyDb.Entries)
                        if (entry != null && !string.IsNullOrEmpty(entry.myGuid)) guids.Add(entry.myGuid);
                PickupObjectDatabase pickupDb = PickupObjectDatabase.Instance;
                if (pickupDb != null && pickupDb.Objects != null)
                {
                    for (int i = 0; i < pickupDb.Objects.Count; i++)
                    {
                        PickupObject item = pickupDb.Objects[i];
                        if (item is Gun && item.PickupObjectId == i) guns.Add(i);
                    }
                    if (guids.Count != 0 && guns.Count != 0)
                    {
                        CompatPickupCatalog catalog = CompatPickupDiscovery.Build(pickupDb.Objects, CompatApi.Pickups);
                        port.pickupWireMap = CompatPickupWireMap.Build(pickupDb.Objects, catalog);
                        if (port.pickupWireMap != null && !port.pickupWireMap.HasUnnamedExternal && !port.pickupWireMap.HasWideLocalIds)
                        {
                            for (int i = 0; i < guns.Count; i++) guns[i] = port.pickupWireMap.ToWirePickupId(guns[i], true);
                            port.pickupWireMap.BindShadowGuns(pickupDb.Objects, port.stockShadowGuns, catalog, CompatApi.ShadowSafeGunIds);
                            port.pickupWireMap.BindBlankAckLayout();
                            CompatApi.InstalledPickups = catalog;
                        }
                        else
                        {
                            // The installed table cannot be represented. Cache the refusal
                            // (zero), not a partial map, so Hello retries don't rebuild it.
                            port.identityTailState.contentFingerprintDetail = port.pickupWireMap == null ? "pickup table exceeds wire ID range"
                                : port.pickupWireMap.HasWideLocalIds ? "local pickup ID exceeds the recovery range or collides with the empty-gun sentinel"
                                : "external pickup has no unique stable key; register it before content discovery";
                            return 0u;
                        }
                    }
                }
            }
            catch (Exception e) { port.identityTailState.contentFingerprintError = e.Message; }
            // Not loaded yet: make no claim at all.  Caching an early partial view
            // would freeze a fingerprint that differs from the peer's - a real run
            // showed exactly that, every hello refused because the host answered
            // before the content databases existed.
            if (guids.Count == 0 || guns.Count == 0 || port.pickupWireMap == null)
            {
                port.identityTailState.contentFingerprintDetail = "enemies=" + guids.Count + " guns=" + guns.Count
                    + (string.IsNullOrEmpty(port.identityTailState.contentFingerprintError)
                        ? "" : " error=" + port.identityTailState.contentFingerprintError);
                return 0u;
            }
            port.identityTailState.contentFingerprintDetail = "enemies=" + guids.Count + " guns=" + guns.Count;
            port.contentFingerprint = ContentManifest.Fingerprint(guids, guns);
            port.identityTailState.contentFingerprintReady = true;
            port.LogBoth("Content manifest ready: 0x" + port.contentFingerprint.ToString("X8")
                + " (" + port.identityTailState.contentFingerprintDetail + ")");
            return port.contentFingerprint;
        }

        // #313：LocalContentFingerprint() 的第一次调用要 Touch 两个原生数据库，实测在
        // 战斗帧里付掉 ≈1.1s（帧首可见卡顿）。预热把这一次调用提前到菜单/加载期付出：
        // 指纹未就绪时节流重试，就绪后本方法每帧只读一个 bool 就返回。指纹的取值、缓存
        // 条件和「未就绪返回 0 且不缓存」的语义全部仍然只由 LocalContentFingerprint()
        // 决定，这里只观察它的返回值和耗时，不改写任何状态、不吞异常、不提前置位。
        // 门控刻意用 GameManager.HasInstance 而不是 !sessionStarted：测试入口直接进层，
        // sessionStarted 在层开始即为真，用它会让预热错过菜单/加载窗口。
        internal const float ContentPrewarmRetrySeconds = 1.75f;

        internal static void TickContentPrewarm(EtgMultiplayerPlugin.ParticipantIdentityPort port)
        {
            // 缓存已就绪：预热的活已经干完，之后每帧只有这一次 bool 读。
            if (port.identityTailState.contentFingerprintReady) return;
            // 原生入口可能每帧调到这里；GameManager 未就绪或仍在初始加载时先等待，避免抢跑于第三方模组注册。
            if (!GameManager.HasInstance || GameManager.Instance == null || GameManager.Instance.IsLoadingLevel) return;
            float now = Time.realtimeSinceStartup;
            if (port.identityTailState.contentPrewarmRan && now - port.identityTailState.contentPrewarmTimer < ContentPrewarmRetrySeconds) return;
            port.identityTailState.contentPrewarmRan = true;
            port.identityTailState.contentPrewarmTimer = now;
            // 直接读 Stopwatch 时间戳：一次预热不分配（Stopwatch.StartNew 会 new 一个实例）。
            long startTicks = System.Diagnostics.Stopwatch.GetTimestamp();
            uint value = LocalContentFingerprint(port);
            double ms = (System.Diagnostics.Stopwatch.GetTimestamp() - startTicks) * 1000.0
                / System.Diagnostics.Stopwatch.Frequency;
            string elapsed = ms.ToString("F2", System.Globalization.CultureInfo.InvariantCulture);
            if (value != 0u)
            {
                port.LogBoth("CONTENT-PREWARM ready=1 value=0x" + value.ToString("X8")
                    + " ms=" + elapsed + " detail=" + port.identityTailState.contentFingerprintDetail);
                return;
            }
            // 未就绪（返回 0，语义与首次 Hello 时完全一致）：只留第一条，重试不刷日志。
            if (port.identityTailState.contentPrewarmFailureLogged) return;
            port.identityTailState.contentPrewarmFailureLogged = true;
            port.LogBoth("CONTENT-PREWARM ready=0 ms=" + elapsed + " detail=" + port.identityTailState.contentFingerprintDetail);
        }

        internal static void HandleParticipantHello(EtgMultiplayerPlugin.ParticipantIdentityPort port, byte[] packet, PeerHandle endpoint)
        {
            if (port.IsClient || !port.hosting) return;
            if (packet.Length != ContentManifest.HelloSize + CompatCatalogHello.TrailerBytes || packet[6] != ProtocolRevision
                || (packet[7] & HelloRequesterBoundBlankAck) == 0
                || BitConverter.ToInt32(packet, ContentManifest.HelloCompatibilityOffset)
                    != WireProtocol.CompatibilityRevision)
            {
                // 设计 §8「版本/必要内容不符 → 分配席位前拒绝」：回一条明确的原因，
                // 而不是让旧协议端只看到连接超时（reject 是独立 opcode，旧端会忽略）。
                port.wireAdmission.RejectProtocolMismatch();
                port.SendTo(port.BuildPacket(port.MsgReject, 0, Vector3.zero, port.RejectReasonProtocol), endpoint);
                return;
            }
            // R5 (plan 8.2.6): the capability/content gate runs before any slot
            // assignment.  A peer whose content fingerprint differs (or that
            // cannot report one) is refused with its own reason, never admitted
            // and then silently starved of entities it cannot resolve.
            uint localContent = LocalContentFingerprint(port);
            if (localContent == 0u)
            {
                // The host's own content is not resolvable yet, so it cannot judge
                // a peer: defer (no slot, no refusal) instead of guessing.
                port.contentManifestDeferred++;
                NoteContentDeferral(port, "host");
                return;
            }
            if (!port.contentGateReadyLogged)
            {
                port.contentGateReadyLogged = true;
                port.LogBoth("Content gate active: local manifest 0x" + localContent.ToString("X8"));
            }
            uint peerContent = BitConverter.ToUInt32(packet, ContentManifest.HelloFingerprintOffset);
            if (peerContent != localContent || !CompatCatalogHello.Matches(packet, ContentManifest.HelloSize,
                port.pickupWireMap.CatalogStamp, port.pickupWireMap.LayoutStamp))
            {
                port.wireAdmission.RejectContentManifest();
                port.SendTo(port.BuildPacket(port.MsgReject, 0, Vector3.zero, port.RejectReasonContentManifest), endpoint);
                port.LogBoth("Hello refused: content manifest mismatch from " + endpoint + " peer=0x"
                    + peerContent.ToString("X8") + " local=0x" + LocalContentFingerprint(port).ToString("X8"));
                return;
            }
            port.contentManifestMatches++;
            Guid identity = ReadParticipantId(packet, 8);
            Guid process = ReadParticipantId(packet, 24);
            Guid attempt = ReadParticipantId(packet, ContentManifest.HelloAttemptOffset);
            if (identity == Guid.Empty || identity == port.participantId || process == Guid.Empty
                || attempt == Guid.Empty) return;
            if (port.lobbyRemovedIdentities.Contains(identity) || (port.IsSteamPeerHandle(endpoint)
                && port.lobbyRemovedSteamIds.Contains(port.SteamIdOfPeer(endpoint))))
            {
                if (!port.peers.ContainsKey(endpoint)) port.QueueLobbyRemoval(identity, attempt, endpoint, 0, true);
                return;
            }
            EtgMultiplayerPlugin.Peer connected;
            EtgMultiplayerPlugin.Peer returning;
            port.peers.TryGetValue(endpoint, out connected);
            port.participants.TryGetValue(identity, out returning);
            bool isGenuinelyNewSeat = (connected == null || connected.assignedSlot == 0)
                && !(returning != null && returning.assignedSlot > 0 && returning.assignedSlot <= port.MaxPeers);
            if ((port.lobbyStage != 0 || port.lobbyReturning) && !port.sessionStarted && isGenuinelyNewSeat)
            {
                port.SendTo(port.BuildPacket(port.MsgReject, 0, Vector3.zero, 3), endpoint);
                return;
            }
            // During an active run:
            // 1) Refuse new seats if host disabled mid-run join.
            // 2) Hold new seats until the initial load gate finishes (lobbyGameplayBegun).
            bool newMidRunSeat = port.sessionStarted && isGenuinelyNewSeat;
            if (newMidRunSeat)
            {
                if (!port.MidRunJoinAllowedInCurrentScene() || (port.lobbyLoadMembers != 0 && !port.lobbyGameplayBegun))
                {
                    port.SendTo(port.BuildPacket(port.MsgReject, 0, Vector3.zero, 3), endpoint);
                    return;
                }
            }
            bool restarted = returning != null && returning.processIdentity != Guid.Empty && returning.processIdentity != process;
            bool sameSteamReconnect = returning != null && returning.handle.IsValid && !returning.handle.Equals(endpoint)
                && (attempt != returning.admissionAttempt || restarted)
                && port.IsSteamPeerHandle(endpoint) && port.IsSteamPeerHandle(returning.handle)
                && !string.IsNullOrEmpty(port.SteamIdOfPeer(endpoint))
                && port.SteamIdOfPeer(endpoint) == port.SteamIdOfPeer(returning.handle);
            if (restarted && !sameSteamReconnect && returning.handle.IsValid && port.peers.ContainsKey(returning.handle) && returning.lastRx < port.PeerTimeout) return;
            if (connected != null && connected.participantId != Guid.Empty
                && connected.participantId != identity) return;
            if (returning != null && !sameSteamReconnect && returning.handle.IsValid && !returning.handle.Equals(endpoint))
            {
                EtgMultiplayerPlugin.Peer live;
                if (port.peers.TryGetValue(returning.handle, out live) && live.lastRx < port.PeerTimeout) return;
            }
            EtgMultiplayerPlugin.Peer peer = returning ?? connected ?? new EtgMultiplayerPlugin.Peer();
            bool attached = connected != peer;
            int assignedSlot = peer.assignedSlot;
            if (assignedSlot == 0)
            {
                assignedSlot = port.NextFreeSlot();
                if (assignedSlot == 0)
                {
                    // R12（计划 14.3.2）：座位被原来那个人占着（离局保留），新身份不接手。
                    port.rosterAnnouncements.RecordFullRejection();
                    port.LogBoth("Hello refused: every seat is held for its participant (new identity "
                        + identity.ToString("N") + " on a full run).");
                    port.SendTo(port.BuildPacket(port.MsgReject, 0, Vector3.zero, 1), endpoint);
                    return;
                }
                attached = true;
            }
            if (port.IsSteamPeerHandle(endpoint)
                && !port.BindSteamParticipant(endpoint, identity, assignedSlot))
            {
                port.NoteUnexpectedSteamPeer();
                port.SendTo(port.BuildPacket(port.MsgReject, 0, Vector3.zero, port.RejectReasonContentManifest), endpoint);
                port.LogBoth("Steam hello refused: sender is not bound to the lobby roster.");
                return;
            }
            if (!port.IsSteamPeerHandle(endpoint) && returning != null)
            {
                port.ReleaseSteamParticipant(identity);
            }
            if (newMidRunSeat)
            {
                port.NoteMidRunJoinAdmitted(assignedSlot);
            }
            if (returning != null && returning.handle.IsValid && !returning.handle.Equals(endpoint))
            {
                PeerHandle oldHandle = returning.handle;
                port.CloseHostPeer(oldHandle, "replaced");
                if (port.hybridHostTransport != null && port.activeTransport == port.hybridHostTransport)
                    port.hybridHostTransport.ForgetPeer(oldHandle);
                port.RemovePeerAndRetire(oldHandle);
                port.DiscardConnectionWork(returning);
            }
            else if (returning != null && returning.handle.IsValid && returning.handle.Equals(endpoint)
                && (returning.lastRx >= port.PeerTimeout
                    || (returning.admissionAttempt != Guid.Empty && returning.admissionAttempt != attempt)))
            {
                port.RemovePeerAndRetire(returning.handle);
                port.DiscardConnectionWork(returning);
                attached = true;
            }
            if (peer.admissionAttempt != attempt)
            {
                port.CaptureDrillParticipantPosition(peer);
                peer.drillRoomReplayCursor = 0;
                peer.drillRoomAcknowledgedCursor = 0;
                peer.drillRoomRetryAt = 0f;
                peer.drillRoomReplayCut = 0;
                peer.drillRoomReplayStarted = false;
                peer.loadedFloor = 0;
                peer.floorReplayedFloor = 0;
                if (assignedSlot > 0)
                {
                    port.MarkHostChestCarriesAwaitingRebind(assignedSlot);
                    if (!newMidRunSeat) port.RetireActiveItemAnswersForRebind(assignedSlot, Guid.Empty);
                    port.ForceRetirePlayerShotSlot(assignedSlot);
                }
            }
            peer.assignedSlot = assignedSlot;
            peer.contentVerified = true;
            peer.associatedMeshes = TeamEntryWire.AssociationTransportReady
                && (packet[7] & TeamEntryWire.AssociationBit) != 0;
            peer.playerShotShell = (packet[7] & 2) != 0;
            peer.stablePoof = (packet[7] & 4) != 0;
            bool checkpointDeflate = (packet[7] & 1) != 0;
            if (peer.checkpointDeflate != checkpointDeflate)
            {
                peer.hostResumeSender = null; // Rebuild the retained seat's transfer in its negotiated format.
                peer.checkpointDeflate = checkpointDeflate;
            }
            // 第 16 轮（会话丢失定性，纯读数）：这条 hello 回应**发往它的来源端点**（下面是
            // `SendTo(BuildSlotAssignment(peer), endpoint)`），所以"已挂上的连接的来源端点变了"
            // 会让主机从此把所有下行都发去新端点，而它原来监听的 socket 一条都收不到——
            // 这正是"对端突然彻底静默、主机却认为一切正常"的一种形状。这个事件极其罕见，值得一行日志。
            bool endpointMoved = connected == peer && peer.handle.IsValid && !peer.handle.Equals(endpoint);
            string previousEndpoint = peer.handle.IsValid ? peer.handle.ToString() : "-";
            peer.handle = endpoint;
            peer.participantId = identity;
            peer.processIdentity = process;
            if (restarted && port.sessionStarted && !port.HostAllowsNoJournalFallback(identity)) peer.recoveryRequired = true;
            peer.lastRx = 0f;
            port.peers[endpoint] = peer;
            port.participants[identity] = peer;
            if (endpointMoved)
                port.LogBoth("Participant endpoint moved: " + identity.ToString("N") + " slot=" + peer.assignedSlot
                    + " from=" + previousEndpoint + " to=" + endpoint);
            if (attached)
            {
                peer.loadedFloor = 0;
                peer.floorReplayedFloor = 0;
                port.RemoveRemotePlayer(peer.assignedSlot);
                port.rosterAnnouncements.AdvanceMembershipRevision();
                port.LogBoth("Participant attached: " + identity.ToString("N") + " slot="
                    + peer.assignedSlot + " endpoint=" + endpoint);
                port.ClearLobbyHoldAndResend(peer.assignedSlot);
            }
            peer.admissionAttempt = attempt;
            if (TeamEntryWire.AssociationTransportReady) ApplyMeshRosterPolicy(port, peer);
            byte[] assignment = BuildSlotAssignment(port, peer);
            EtgMultiplayerPlugin.PlayerShotProductionTarget accepted = port.CapturePlayerShotTarget(peer);
            EtgMultiplayerPlugin.PlayerShotProductionTarget previous = port.playerShotAcceptedRecipients[assignedSlot - 1];
            if (previous == null || !port.SamePlayerShotTarget(previous, accepted))
                port.playerShotAcceptedRecipients[assignedSlot - 1] = accepted;
            port.SendTo(assignment, endpoint);
            if (attached) port.BroadcastRoster();
        }

        // Lock an actual host wire, not just the current peers or a remembered
        // mask. A base assignment is a revocation, not a barrier for traffic
        // already in flight. The product feature therefore remains disabled.
        internal static void ApplyMeshRosterPolicy(EtgMultiplayerPlugin.ParticipantIdentityPort port, EtgMultiplayerPlugin.Peer incoming)
        {
            EnsureWireSession(port);
            if (port.wireSessionId == Guid.Empty) { incoming.associatedMeshes = false; return; }
            bool closed = port.hostMeshLegacyWire == port.wireSessionId || !incoming.associatedMeshes;
            foreach (EtgMultiplayerPlugin.Peer p in port.peers.Values)
                if (p != null && p.assignedSlot > 0 && !p.associatedMeshes) closed = true;
            if (!closed) return;
            port.hostMeshLegacyWire = port.wireSessionId;
            incoming.associatedMeshes = false;
            foreach (EtgMultiplayerPlugin.Peer p in port.peers.Values)
            {
                if (p == null || p.assignedSlot <= 0 || !p.associatedMeshes) continue;
                p.associatedMeshes = false;
                port.SendTo(BuildSlotAssignment(port, p), p.handle);
            }
        }

        // protocol 18: the assignment also tells the client which wire session
        // and origin binding it owns, so its pose datagrams can be attributed
        // (and refused) by identity instead of by "some packet from that port".
        internal static byte[] BuildSlotAssignment(EtgMultiplayerPlugin.ParticipantIdentityPort port, EtgMultiplayerPlugin.Peer peer)
        {
            EnsureWireSession(port);
            int catalogOffset = TeamEntryWire.AssignmentSize + (peer.associatedMeshes ? 1 : 0);
            byte[] packet = new byte[catalogOffset + CompatCatalogHello.TrailerBytes];
            if (peer.associatedMeshes) packet[TeamEntryWire.AssignmentSize] = TeamEntryWire.AssociationBit;
            CompatCatalogHello.Write(packet, catalogOffset, port.pickupWireMap.CatalogStamp, port.pickupWireMap.LayoutStamp);
            Array.Copy(port.BuildPacket(port.MsgSlotAssign, (byte)peer.assignedSlot, Vector3.zero,
                peer.hostResumeRequired ? (byte)2 : peer.recoveryRequired ? (byte)1 : (byte)0),
                packet, port.PacketSize);
            Array.Copy(peer.participantId.ToByteArray(), 0, packet, 8, 16);
            uint binding = BindPeerOrigin(port, peer);
            Array.Copy(port.wireSessionId.ToByteArray(), 0, packet, 24, 16);
            IdentityWireBits.Write(packet, 40, binding);
            packet[7] = ProtocolRevision;
            packet[44] = port.teamEntryCommitted || !Foyer.DoMainMenu ? (byte)1 : (byte)0;
            packet[45] = peer.checkpointDeflate ? (byte)1 : (byte)0;
            packet[46] = peer.playerShotShell ? (byte)1 : (byte)0;
            packet[47] = peer.stablePoof ? (byte)1 : (byte)0;
            IdentityWireBits.Write(packet, TeamEntryWire.CompatibilityOffset, WireProtocol.CompatibilityRevision);
            return packet;
        }

        internal static bool ParticipantSlotReserved(EtgMultiplayerPlugin.ParticipantIdentityPort port, int slot)
        {
            if (!port.sessionStarted) return false;
            foreach (EtgMultiplayerPlugin.Peer peer in port.participants.Values)
                if (peer.assignedSlot == slot) return true;
            return false;
        }

        internal static int OccupiedRunSeats(EtgMultiplayerPlugin.ParticipantIdentityPort port)
        {
            int mask = 1; // slot 0 = host
            foreach (EtgMultiplayerPlugin.Peer peer in port.peers.Values)
                if (peer != null && peer.assignedSlot > 0 && peer.assignedSlot <= port.MaxPeers)
                    mask |= 1 << peer.assignedSlot;
            for (int slot = 1; slot <= port.MaxPeers; slot++)
                if (ParticipantSlotReserved(port, slot) || port.LobbySeatHeld(slot))
                    mask |= 1 << slot;
            int count = 0;
            for (int bit = 0; bit <= port.MaxPeers; bit++)
                if ((mask & (1 << bit)) != 0) count++;
            return count;
        }

        // Recovery authority belongs to a role and a connection incarnation, not just a seat.
        internal static bool RecoveryIdentityMatches(EtgMultiplayerPlugin.ParticipantIdentityPort port, bool client, int slot, Guid wire, Guid run,
            Guid participant, uint epoch, uint binding)
        {
            return port.sessionStarted && (client ? port.IsClient : port.hosting && !port.IsClient)
                && slot == (client ? port.mySlot : 0) && port.wireSessionId == wire && port.runId == run
                && port.participantId == participant && port.sessionEpoch == epoch && port.localOriginBinding == binding;
        }

        internal static Guid ParticipantForSlot(EtgMultiplayerPlugin.ParticipantIdentityPort port, int slot)
        {
            if (slot == (port.IsClient ? port.mySlot : 0)) return port.participantId;
            if (!port.IsClient)
                foreach (EtgMultiplayerPlugin.Peer peer in port.participants.Values)
                    if (peer.assignedSlot == slot) return peer.participantId;
            EtgMultiplayerPlugin.Peer remote;
            return port.remotePlayers.TryGetValue(slot, out remote) ? remote.participantId : Guid.Empty;
        }

        // Diagnostics only: which slots currently resolve to a real identity.
        internal static string ParticipantSlots(EtgMultiplayerPlugin.ParticipantIdentityPort port)
        {
            string result = string.Empty;
            for (int slot = 0; slot <= port.MaxPeers; slot++)
                if (ParticipantForSlot(port, slot) != Guid.Empty) result += (result.Length == 0 ? "" : ",") + slot;
            return result.Length == 0 ? "none" : result;
        }

        internal static void ResetParticipantRun(EtgMultiplayerPlugin.ParticipantIdentityPort port)
        {
            if (port.IsClient) return;
            port.ResetCheckpoint();
            port.participants.Clear();
            foreach (EtgMultiplayerPlugin.Peer peer in port.peers.Values)
            {
                peer.loadedFloor = 0;
                peer.floorReplayedFloor = 0;
                peer.recoveryRequired = false;
                peer.hostResumeRequired = false;
                peer.hostResumeSender = null;
                peer.lastDropOperation = 0;
                if (peer.assignedSlot > 0 && peer.participantId != Guid.Empty)
                    port.participants[peer.participantId] = peer;
            }
        }
    }
}
