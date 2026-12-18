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

    public partial class EtgMultiplayerPlugin
    {
        [StructLayout(LayoutKind.Explicit)]
        private struct IdentityWireBits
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

        private const byte MsgHello = 0x09;
        private const byte HelloRequesterBoundBlankAck = 1 << 3;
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
        private const byte ProtocolRevision = WireProtocol.Revision;
        private Guid participantId;
        private readonly RunIdentityHelloStateCore runIdentityHello = new RunIdentityHelloStateCore();
        private readonly Dictionary<Guid, Peer> participants = new Dictionary<Guid, Peer>();

        // R2 identity state.  A WireSessionId identifies one host process
        // session; it changes when a new host process takes over (resume or
        // coordinated restart) and is carried in every envelope, so a pose from
        // an older host process can never be applied as if it were current.
        private readonly WireSessionAdmissionIdentityCore.State wireAdmission = new WireSessionAdmissionIdentityCore.State();
        private Guid wireSessionId { get { return wireAdmission.WireSessionId; } }
        private long wireSessionHolders;
        private readonly OriginBindingTable originBindings = new OriginBindingTable();
        private Guid localIncarnationId;
        private uint connectionNonce;
        // The binding the host granted this client.  Outgoing datagrams must
        // carry it: the host attributes every gameplay datagram to the binding
        // its own connection table recorded, not to whatever the packet claims.
        private uint localOriginBinding;
        private Guid runId { get { return runIdentityHello.RunId; } }
        private readonly RecoveryReadiness recoveryReadiness = new RecoveryReadiness();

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
        private void BeginWireSession()
        {
            ResetGoopWireSession();
            wireAdmission.BeginHost(DeriveGuid("etgm-wire-session|" + participantId.ToString("N") + "|"
                + boundPort.ToString() + "|" + (++wireSessionHolders).ToString()
                + "|" + DateTime.UtcNow.Ticks.ToString()));
            originBindings.Clear();
            localIncarnationId = Guid.Empty;
            connectionNonce = 0;
            LogBoth("Wire session " + WireSessionKey.ShortId(wireSessionId) + " opened");
        }

        // The session must exist as soon as this process can send or accept
        // gameplay traffic - a host that opens its lobby before starting the
        // run already sends poses, and a bare pose is refused under protocol 18.
        private void EnsureWireSession()
        {
            if (wireSessionId == Guid.Empty) BeginWireSession();
        }

        // A client accepts the host's wire session; every change of that id is a
        // real incarnation change and resets the pose namespaces.
        private bool AcceptWireSession(Guid candidate)
        {
            if (!WireSessionAdmissionIdentityCore.CanAcceptClient(wireSessionId, candidate)) return false;
            if (wireSessionId != Guid.Empty) ClearGoopState();
            ResetGoopWireSession();
            wireAdmission.AcceptClient(candidate);
            originBindings.Clear();
            localIncarnationId = Guid.Empty;
            connectionNonce = 0;
            return true;
        }

        // The incarnation of this process inside the current wire session.  A
        // reconnect inside the same process mints a new one: the host must not
        // treat a re-attached client as the same origin.
        private Guid EnsureLocalIncarnation()
        {
            if (localIncarnationId != Guid.Empty) return localIncarnationId;
            string material = "etgm-incarnation|" + (IsClient ? "client|" : "host|")
                + participantId.ToString("N") + "|" + wireSessionId.ToString("N") + "|" + connectionNonce.ToString();
            localIncarnationId = DeriveGuid(material);
            if (localIncarnationId == Guid.Empty) localIncarnationId = Guid.NewGuid();
            return localIncarnationId;
        }

        // A brand new connection for this client (reconnect, reload) gets a new
        // incarnation; the host is told through the binding it hands back.
        private void RotateLocalIncarnation(string reason)
        {
            localAdrenalineAttempts.Clear();
            connectionNonce++;
            localIncarnationId = Guid.Empty;
            EnsureLocalIncarnation();
            LogBoth("Local incarnation rotated (" + reason + ") -> "
                + WireSessionKey.ShortId(localIncarnationId));
        }

        private uint LocalOriginBinding()
        {
            if (IsClient) return localOriginBinding;
            return originBindings.Bind(participantId, EnsureLocalIncarnation());
        }

        // The binding the host uses for a client connection, allocated when the
        // connection is attached and released with it (so a late datagram from
        // the old connection fails to resolve instead of applying).
        private uint BindPeerOrigin(Peer peer)
        {
            if (peer == null || peer.participantId == Guid.Empty) return 0u;
            if (peer.originBinding != 0u) return peer.originBinding;
            if (peer.incarnationId == Guid.Empty) peer.incarnationId = Guid.NewGuid();
            peer.originBinding = originBindings.Bind(peer.participantId, peer.incarnationId);
            ClearSlotVitalsEquipment(peer.assignedSlot);
            return peer.originBinding;
        }

        // Called when a connection is replaced: the old namespace must not be
        // resolvable any more, so a late datagram from it is refused instead of
        // being applied to the new peer.
        private void ReleasePeerOrigin(Peer peer)
        {
            if (peer == null || peer.originBinding == 0u) return;
            foreach (AdrenalineRoomState state in adrenalineRooms.Values) state.RemoteAttempts.Remove(peer.originBinding);
            originBindings.Release(peer.originBinding);
            peer.originBinding = 0u;
            peer.spiceStage = 0;
            peer.spiceSequence = 0;
            peer.hasClover = peer.hasChestFriendship = peer.hasBankBag = false;
            peer.cloverSequence = 0;
            if (peer.participantId != Guid.Empty)
                RetireCoinAnnounceWindow(peer.participantId, peer.incarnationId);
            peer.incarnationId = Guid.Empty;
            peer.superhot = new SuperhotSample();
            peer.superhotSequence = 0;
            peer.superhotFloor = 0;
            RetirePlayerShotPeer(peer);
        }

        private void InitializeParticipantIdentity()
        {
            // Admission still requires exact compatibility. Audio negotiates separately per Open.
            authoredAudioSackEnabled = Config.Bind("Network", "AuthoredAudioSack", true,
                "Offer cumulative audio acknowledgments when both ends opt in. Restart to apply.").Value;
            string requested = null;
            string[] args = Environment.GetCommandLineArgs();
            for (int i = 0; i + 1 < args.Length; i++)
                if (args[i] == "-etgm-client-id") requested = args[i + 1];
            if (requested == null)
                requested = Config.Bind("Network", "ParticipantId", Guid.NewGuid().ToString("N"),
                    "Stable participant identity. Each installation must use a different value.").Value;
            else identityTailState.explicitParticipantId = true;
            try { participantId = new Guid(requested); }
            catch (FormatException) { participantId = Guid.Empty; }
            if (participantId == Guid.Empty)
            {
                participantId = Guid.NewGuid();
                LogBoth("Invalid ParticipantId; using a temporary identity for this process.");
            }
        }

        // Multiple instances launched from one installation share the config
        // ParticipantId, which makes the host's self-connection guard reject
        // every same-machine client after any re-attach. Derive a per-port
        // identity instead: simultaneously bound ports are unique, and the
        // auto-avoided port is stable for a fixed launch order, so restarts
        // usually keep the same identity.
        private void ApplyPortScopedIdentity()
        {
            if (identityTailState.explicitParticipantId || boundPort <= 0 || participantId == Guid.Empty) return;
            try
            {
                string material = participantId.ToString("N") + "|"
                    + Environment.MachineName + "|" + boundPort;
                byte[] hash = new System.Security.Cryptography.MD5CryptoServiceProvider()
                    .ComputeHash(System.Text.Encoding.UTF8.GetBytes(material));
                participantId = new Guid(hash);
                LogBoth("Participant identity derived for port " + boundPort
                    + ": " + participantId.ToString("N"));
            }
            catch (Exception e)
            {
                LogBoth("Port-scoped identity derivation failed: " + e.Message);
            }
        }

        private static Guid ReadParticipantId(byte[] packet, int offset)
        {
            return EnvelopeCodec.ReadGuid(packet, offset);
        }

        // Identity is control traffic, so it carries its own wire/epoch rather
        // than relying on a gameplay envelope. Only the host names other slots.
        private byte[] BuildIdentityPacket(int slot, byte character, Guid identity)
        {
            if (slot < 0 || slot > MaxPeers || character > MaxLobbyCharacterIdentity
                || identity == Guid.Empty || !EnsureIdentityAnnouncementNamespace()) return null;
            uint binding = 0u;
            if (IsClient ? slot == mySlot && mySlot > 0 : hosting && slot == 0)
            {
                if (identity != participantId) return null;
                binding = LocalOriginBinding();
            }
            else
            {
                if (IsClient || !hosting || slot == 0) return null;
                Peer peer = FindPeerBySlot(slot);
                if (peer == null || !peer.contentVerified || peer.participantId != identity) return null;
                binding = peer.originBinding;
            }
            if (binding == 0u) return null;
            byte[] packet = new byte[IdentityAnnouncementSize];
            Array.Copy(BuildPacket(MsgIdentity, (byte)slot, Vector3.zero, character), packet, PacketSize);
            packet[7] = ProtocolRevision;
            Array.Copy(identity.ToByteArray(), 0, packet, 8, 16);
            IdentityWireBits.Write(packet, 24, binding);
            Array.Copy(wireSessionId.ToByteArray(), 0, packet, 28, 16);
            IdentityWireBits.Write(packet, 44, sessionStarted ? sessionEpoch : 0u);
            IdentityWireBits.Write(packet, 48, identityAnnouncementSequenceCore.AdvanceForPacket());
            IdentityWireBits.Write(packet, 52, IsClient ? lastRosterRevision : rosterRevision);
            return packet;
        }

        private void TickParticipantHello(float dt)
        {
            if (!IsClient || !TransportReady) return;
            if (link == LinkState.Connecting && sinceLastRx >= PeerTimeout)
            {
                connectionRetryTimer -= dt;
                if (connectionRetryTimer <= 0f)
                {
                    connectionRetryCount++;
                    connectionRetryTimer = Mathf.Min(8f, 0.5f * (float)Math.Pow(2, Math.Min(connectionRetryCount, 4)));
                    runIdentityHello.RequestImmediateHello();
                    LogBoth("Connection retry " + connectionRetryCount + " to " + manualPeer);
                }
            }
            // An unsendable transport must not consume any of the hello interval.
            if (!runIdentityHello.TryBeginHello(PeerSendable(manualPeer), dt)) return;
            // R5 (plan 8.2.6 first half): the hello carries the content manifest
            // fingerprint of this install, so the host can refuse a peer that
            // cannot resolve the session's content at join time instead of
            // dropping unknown entities later.
            uint content = LocalContentFingerprint();
            // A hello without a real manifest is indistinguishable from a peer
            // that cannot resolve the session's content, so wait for the databases
            // instead of sending a claim we cannot back.
            if (content == 0u)
            {
                runIdentityHello.DeferForMissingFingerprint();
                // Held back, not silently ignored: the deferral is recorded once
                // per state change and logged with its reason, because a silent
                // hold looks exactly like a lost datagram in a real run.
                if (!identityTailState.contentHelloHeld)
                {
                    identityTailState.contentHelloHeld = true;
                    contentManifestHeldBack++;
                    NoteContentDeferral("client");
                }
                return;
            }
            if (identityTailState.contentHelloHeld)
            {
                identityTailState.contentHelloHeld = false;
                LogBoth("Hello released: content manifest 0x" + content.ToString("X8"));
            }
            byte[] packet = new byte[ContentManifest.HelloSize + CompatCatalogHello.TrailerBytes];
            Array.Copy(BuildPacket(MsgHello, mySlot, Vector3.zero, ProtocolRevision), packet, PacketSize);
            // Bits 0..2: checkpoint deflate, 0x77 visual shells, stable transmogrify VFX tokens.
            packet[7] = 1 | 2 | 4 | HelloRequesterBoundBlankAck;
            Array.Copy(participantId.ToByteArray(), 0, packet, 8, 16);
            Array.Copy(connectionProcessId.ToByteArray(), 0, packet, 24, 16);
            IdentityWireBits.Write(packet, ContentManifest.HelloFingerprintOffset, content);
            Array.Copy(admissionAttemptId.ToByteArray(), 0, packet, ContentManifest.HelloAttemptOffset, 16);
            IdentityWireBits.Write(packet, ContentManifest.HelloCompatibilityOffset, WireProtocol.CompatibilityRevision);
            CompatCatalogHello.Write(packet, ContentManifest.HelloSize, pickupWireMap.CatalogStamp, pickupWireMap.LayoutStamp);
            SendTo(packet, manualPeer);
        }

        // The content this install can serve/resolve: enemy prefabs it can load
        // and guns it can spawn bullets from.  Computed once; both sides of a
        // matching install derive the same value because the order is canonical.
        private CompatPickupWireMap pickupWireMap;
        private sealed class IdentityTailState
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
        private readonly IdentityTailState identityTailState = new IdentityTailState();
        private uint contentFingerprint;
        private bool contentGateReadyLogged;
        private long contentManifestRejections { get { return wireAdmission.ContentManifestRejections; } }
        private long contentManifestMatches, contentManifestDeferred;
        private long contentManifestHeldBack;
        private long protocolMismatchRejects { get { return wireAdmission.ProtocolMismatchRejects; } }

        // A deferred handshake must say why: silently waiting on the content
        // manifest looks identical to a lost hello on the wire.  Throttled to one
        // line per two seconds so a peer retrying every 0.25s cannot flood it.
        private void NoteContentDeferral(string side)
        {
            float now = Time.realtimeSinceStartup;
            if (now - identityTailState.contentDeferralLogTimer < 2f) return;
            identityTailState.contentDeferralLogTimer = now;
            LogBoth("Hello deferred (" + side + "): content manifest not ready, "
                + identityTailState.contentFingerprintDetail);
        }

        private uint LocalContentFingerprint()
        {
            if (identityTailState.contentFingerprintReady) return contentFingerprint;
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
                        pickupWireMap = CompatPickupWireMap.Build(pickupDb.Objects, catalog);
                        if (pickupWireMap != null && !pickupWireMap.HasUnnamedExternal && !pickupWireMap.HasWideLocalIds)
                        {
                            for (int i = 0; i < guns.Count; i++) guns[i] = pickupWireMap.ToWirePickupId(guns[i], true);
                            pickupWireMap.BindShadowGuns(pickupDb.Objects, stockShadowGuns, catalog, CompatApi.ShadowSafeGunIds);
                            pickupWireMap.BindBlankAckLayout();
                            CompatApi.InstalledPickups = catalog;
                        }
                        else
                        {
                            // The installed table cannot be represented. Cache the refusal
                            // (zero), not a partial map, so Hello retries don't rebuild it.
                            identityTailState.contentFingerprintDetail = pickupWireMap == null ? "pickup table exceeds wire ID range"
                                : pickupWireMap.HasWideLocalIds ? "local pickup ID exceeds the recovery range or collides with the empty-gun sentinel"
                                : "external pickup has no unique stable key; register it before content discovery";
                            return 0u;
                        }
                    }
                }
            }
            catch (Exception e) { identityTailState.contentFingerprintError = e.Message; }
            // Not loaded yet: make no claim at all.  Caching an early partial view
            // would freeze a fingerprint that differs from the peer's - a real run
            // showed exactly that, every hello refused because the host answered
            // before the content databases existed.
            if (guids.Count == 0 || guns.Count == 0 || pickupWireMap == null)
            {
                identityTailState.contentFingerprintDetail = "enemies=" + guids.Count + " guns=" + guns.Count
                    + (string.IsNullOrEmpty(identityTailState.contentFingerprintError)
                        ? "" : " error=" + identityTailState.contentFingerprintError);
                return 0u;
            }
            identityTailState.contentFingerprintDetail = "enemies=" + guids.Count + " guns=" + guns.Count;
            contentFingerprint = ContentManifest.Fingerprint(guids, guns);
            identityTailState.contentFingerprintReady = true;
            LogBoth("Content manifest ready: 0x" + contentFingerprint.ToString("X8")
                + " (" + identityTailState.contentFingerprintDetail + ")");
            return contentFingerprint;
        }

        // #313：LocalContentFingerprint() 的第一次调用要 Touch 两个原生数据库，实测在
        // 战斗帧里付掉 ≈1.1s（帧首可见卡顿）。预热把这一次调用提前到菜单/加载期付出：
        // 指纹未就绪时节流重试，就绪后本方法每帧只读一个 bool 就返回。指纹的取值、缓存
        // 条件和「未就绪返回 0 且不缓存」的语义全部仍然只由 LocalContentFingerprint()
        // 决定，这里只观察它的返回值和耗时，不改写任何状态、不吞异常、不提前置位。
        // 门控刻意用 GameManager.HasInstance 而不是 !sessionStarted：测试入口直接进层，
        // sessionStarted 在层开始即为真，用它会让预热错过菜单/加载窗口。
        private const float ContentPrewarmRetrySeconds = 1.75f;

        private void TickContentPrewarm()
        {
            // 缓存已就绪：预热的活已经干完，之后每帧只有这一次 bool 读。
            if (identityTailState.contentFingerprintReady) return;
            // 原生入口可能每帧调到这里；GameManager 未就绪或仍在初始加载时先等待，避免抢跑于第三方模组注册。
            if (!GameManager.HasInstance || GameManager.Instance == null || GameManager.Instance.IsLoadingLevel) return;
            float now = Time.realtimeSinceStartup;
            if (identityTailState.contentPrewarmRan && now - identityTailState.contentPrewarmTimer < ContentPrewarmRetrySeconds) return;
            identityTailState.contentPrewarmRan = true;
            identityTailState.contentPrewarmTimer = now;
            // 直接读 Stopwatch 时间戳：一次预热不分配（Stopwatch.StartNew 会 new 一个实例）。
            long startTicks = System.Diagnostics.Stopwatch.GetTimestamp();
            uint value = LocalContentFingerprint();
            double ms = (System.Diagnostics.Stopwatch.GetTimestamp() - startTicks) * 1000.0
                / System.Diagnostics.Stopwatch.Frequency;
            string elapsed = ms.ToString("F2", System.Globalization.CultureInfo.InvariantCulture);
            if (value != 0u)
            {
                LogBoth("CONTENT-PREWARM ready=1 value=0x" + value.ToString("X8")
                    + " ms=" + elapsed + " detail=" + identityTailState.contentFingerprintDetail);
                return;
            }
            // 未就绪（返回 0，语义与首次 Hello 时完全一致）：只留第一条，重试不刷日志。
            if (identityTailState.contentPrewarmFailureLogged) return;
            identityTailState.contentPrewarmFailureLogged = true;
            LogBoth("CONTENT-PREWARM ready=0 ms=" + elapsed + " detail=" + identityTailState.contentFingerprintDetail);
        }

        private void HandleParticipantHello(byte[] packet, PeerHandle endpoint)
        {
            if (IsClient || !hosting) return;
            if (packet.Length != ContentManifest.HelloSize + CompatCatalogHello.TrailerBytes || packet[6] != ProtocolRevision
                || (packet[7] & HelloRequesterBoundBlankAck) == 0
                || BitConverter.ToInt32(packet, ContentManifest.HelloCompatibilityOffset)
                    != WireProtocol.CompatibilityRevision)
            {
                // 设计 §8「版本/必要内容不符 → 分配席位前拒绝」：回一条明确的原因，
                // 而不是让旧协议端只看到连接超时（reject 是独立 opcode，旧端会忽略）。
                wireAdmission.RejectProtocolMismatch();
                SendTo(BuildPacket(MsgReject, 0, Vector3.zero, RejectReasonProtocol), endpoint);
                return;
            }
            // R5 (plan 8.2.6): the capability/content gate runs before any slot
            // assignment.  A peer whose content fingerprint differs (or that
            // cannot report one) is refused with its own reason, never admitted
            // and then silently starved of entities it cannot resolve.
            uint localContent = LocalContentFingerprint();
            if (localContent == 0u)
            {
                // The host's own content is not resolvable yet, so it cannot judge
                // a peer: defer (no slot, no refusal) instead of guessing.
                contentManifestDeferred++;
                NoteContentDeferral("host");
                return;
            }
            if (!contentGateReadyLogged)
            {
                contentGateReadyLogged = true;
                LogBoth("Content gate active: local manifest 0x" + localContent.ToString("X8"));
            }
            uint peerContent = BitConverter.ToUInt32(packet, ContentManifest.HelloFingerprintOffset);
            if (peerContent != localContent || !CompatCatalogHello.Matches(packet, ContentManifest.HelloSize,
                pickupWireMap.CatalogStamp, pickupWireMap.LayoutStamp))
            {
                wireAdmission.RejectContentManifest();
                SendTo(BuildPacket(MsgReject, 0, Vector3.zero, RejectReasonContentManifest), endpoint);
                LogBoth("Hello refused: content manifest mismatch from " + endpoint + " peer=0x"
                    + peerContent.ToString("X8") + " local=0x" + LocalContentFingerprint().ToString("X8"));
                return;
            }
            contentManifestMatches++;
            Guid identity = ReadParticipantId(packet, 8);
            Guid process = ReadParticipantId(packet, 24);
            Guid attempt = ReadParticipantId(packet, ContentManifest.HelloAttemptOffset);
            if (identity == Guid.Empty || identity == participantId || process == Guid.Empty
                || attempt == Guid.Empty) return;
            if (lobbyRemovedIdentities.Contains(identity) || (IsSteamPeerHandle(endpoint)
                && lobbyRemovedSteamIds.Contains(SteamIdOfPeer(endpoint))))
            {
                QueueLobbyRemoval(identity, attempt, endpoint, 0, true);
                return;
            }
            Peer connected;
            Peer returning;
            peers.TryGetValue(endpoint, out connected);
            participants.TryGetValue(identity, out returning);
            bool isGenuinelyNewSeat = (connected == null || connected.assignedSlot == 0)
                && !(returning != null && returning.assignedSlot > 0 && returning.assignedSlot <= MaxPeers);
            if ((lobbyStage != 0 || lobbyReturning) && !sessionStarted && isGenuinelyNewSeat)
            {
                SendTo(BuildPacket(MsgReject, 0, Vector3.zero, 3), endpoint);
                return;
            }
            // During an active run:
            // 1) Refuse new seats if host disabled mid-run join.
            // 2) Hold new seats until the initial load gate finishes (lobbyGameplayBegun).
            if (sessionStarted && isGenuinelyNewSeat)
            {
                if (!MidRunJoinAllowedInCurrentScene() || (lobbyLoadMembers != 0 && !lobbyGameplayBegun))
                {
                    SendTo(BuildPacket(MsgReject, 0, Vector3.zero, 3), endpoint);
                    return;
                }
            }
            bool restarted = returning != null && returning.processIdentity != Guid.Empty && returning.processIdentity != process;
            bool sameSteamReconnect = returning != null && returning.handle.IsValid && !returning.handle.Equals(endpoint)
                && (attempt != returning.admissionAttempt || restarted)
                && IsSteamPeerHandle(endpoint) && IsSteamPeerHandle(returning.handle)
                && !string.IsNullOrEmpty(SteamIdOfPeer(endpoint))
                && SteamIdOfPeer(endpoint) == SteamIdOfPeer(returning.handle);
            if (restarted && !sameSteamReconnect && returning.handle.IsValid && peers.ContainsKey(returning.handle) && returning.lastRx < PeerTimeout) return;
            if (connected != null && connected.participantId != Guid.Empty
                && connected.participantId != identity) return;
            if (returning != null && !sameSteamReconnect && returning.handle.IsValid && !returning.handle.Equals(endpoint))
            {
                Peer live;
                if (peers.TryGetValue(returning.handle, out live) && live.lastRx < PeerTimeout) return;
            }
            Peer peer = returning ?? connected ?? new Peer();
            bool attached = connected != peer;
            int assignedSlot = peer.assignedSlot;
            if (assignedSlot == 0)
            {
                assignedSlot = NextFreeSlot();
                if (assignedSlot == 0)
                {
                    // R12（计划 14.3.2）：座位被原来那个人占着（离局保留），新身份不接手。
                    rosterAnnouncements.RecordFullRejection();
                    LogBoth("Hello refused: every seat is held for its participant (new identity "
                        + identity.ToString("N") + " on a full run).");
                    SendTo(BuildPacket(MsgReject, 0, Vector3.zero, 1), endpoint);
                    return;
                }
                attached = true;
            }
            if (IsSteamPeerHandle(endpoint)
                && !BindSteamParticipant(endpoint, identity, assignedSlot))
            {
                steamRoomDisposition.NoteUnexpectedPeer();
                SendTo(BuildPacket(MsgReject, 0, Vector3.zero, RejectReasonContentManifest), endpoint);
                LogBoth("Steam hello refused: sender is not bound to the lobby roster.");
                return;
            }
            if (!IsSteamPeerHandle(endpoint) && returning != null)
            {
                ReleaseSteamParticipant(identity);
            }
            if (sessionStarted && isGenuinelyNewSeat)
            {
                NoteMidRunJoinAdmitted(assignedSlot);
            }
            if (returning != null && returning.handle.IsValid && !returning.handle.Equals(endpoint))
            {
                PeerHandle oldHandle = returning.handle;
                CloseHostPeer(oldHandle, "replaced");
                if (hybridHostTransport != null && activeTransport == hybridHostTransport)
                    hybridHostTransport.ForgetPeer(oldHandle);
                RemovePeerAndRetire(oldHandle);
                DiscardConnectionWork(returning);
            }
            else if (returning != null && returning.handle.IsValid && returning.handle.Equals(endpoint)
                && (returning.lastRx >= PeerTimeout
                    || (returning.admissionAttempt != Guid.Empty && returning.admissionAttempt != attempt)))
            {
                RemovePeerAndRetire(returning.handle);
                DiscardConnectionWork(returning);
                attached = true;
            }
            if (peer.admissionAttempt != attempt)
            {
                CaptureDrillParticipantPosition(peer);
                peer.drillRoomReplayCursor = 0;
                peer.drillRoomAcknowledgedCursor = 0;
                peer.drillRoomRetryAt = 0f;
                peer.drillRoomReplayCut = 0;
                peer.drillRoomReplayStarted = false;
                peer.loadedFloor = 0;
                peer.floorReplayedFloor = 0;
                if (assignedSlot > 0)
                {
                    MarkHostChestCarriesAwaitingRebind(assignedSlot);
                    RetireActiveItemAnswersForRebind(assignedSlot, Guid.Empty);
                    ForceRetirePlayerShotSlot(assignedSlot);
                }
            }
            peer.assignedSlot = assignedSlot;
            peer.contentVerified = true;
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
            if (restarted && sessionStarted && !HostAllowsNoJournalFallback(identity)) peer.recoveryRequired = true;
            peer.lastRx = 0f;
            peers[endpoint] = peer;
            participants[identity] = peer;
            if (endpointMoved)
                LogBoth("Participant endpoint moved: " + identity.ToString("N") + " slot=" + peer.assignedSlot
                    + " from=" + previousEndpoint + " to=" + endpoint);
            if (attached)
            {
                peer.loadedFloor = 0;
                peer.floorReplayedFloor = 0;
                RemoveRemotePlayer(peer.assignedSlot);
                rosterAnnouncements.AdvanceMembershipRevision();
                LogBoth("Participant attached: " + identity.ToString("N") + " slot="
                    + peer.assignedSlot + " endpoint=" + endpoint);
                ClearLobbyHoldAndResend(peer.assignedSlot);
            }
            peer.admissionAttempt = attempt;
            byte[] assignment = BuildSlotAssignment(peer);
            PlayerShotProductionTarget accepted = CapturePlayerShotTarget(peer);
            PlayerShotProductionTarget previous = playerShotAcceptedRecipients[assignedSlot - 1];
            if (previous == null || !SamePlayerShotTarget(previous, accepted))
                playerShotAcceptedRecipients[assignedSlot - 1] = accepted;
            SendTo(assignment, endpoint);
            if (attached) BroadcastRoster();
        }

        // protocol 18: the assignment also tells the client which wire session
        // and origin binding it owns, so its pose datagrams can be attributed
        // (and refused) by identity instead of by "some packet from that port".
        private byte[] BuildSlotAssignment(Peer peer)
        {
            EnsureWireSession();
            byte[] packet = new byte[TeamEntryWire.AssignmentSize + CompatCatalogHello.TrailerBytes];
            CompatCatalogHello.Write(packet, TeamEntryWire.AssignmentSize, pickupWireMap.CatalogStamp, pickupWireMap.LayoutStamp);
            Array.Copy(BuildPacket(MsgSlotAssign, (byte)peer.assignedSlot, Vector3.zero,
                peer.hostResumeRequired ? (byte)2 : peer.recoveryRequired ? (byte)1 : (byte)0),
                packet, PacketSize);
            Array.Copy(peer.participantId.ToByteArray(), 0, packet, 8, 16);
            uint binding = BindPeerOrigin(peer);
            Array.Copy(wireSessionId.ToByteArray(), 0, packet, 24, 16);
            IdentityWireBits.Write(packet, 40, binding);
            packet[7] = ProtocolRevision;
            packet[44] = teamEntryCommitted || !Foyer.DoMainMenu ? (byte)1 : (byte)0;
            packet[45] = peer.checkpointDeflate ? (byte)1 : (byte)0;
            packet[46] = peer.playerShotShell ? (byte)1 : (byte)0;
            packet[47] = peer.stablePoof ? (byte)1 : (byte)0;
            IdentityWireBits.Write(packet, TeamEntryWire.CompatibilityOffset, WireProtocol.CompatibilityRevision);
            return packet;
        }

        private bool ParticipantSlotReserved(int slot)
        {
            if (!sessionStarted) return false;
            foreach (Peer peer in participants.Values)
                if (peer.assignedSlot == slot) return true;
            return false;
        }

        private int OccupiedRunSeats()
        {
            int mask = 1; // slot 0 = host
            foreach (Peer peer in peers.Values)
                if (peer != null && peer.assignedSlot > 0 && peer.assignedSlot <= MaxPeers)
                    mask |= 1 << peer.assignedSlot;
            for (int slot = 1; slot <= MaxPeers; slot++)
                if (ParticipantSlotReserved(slot) || LobbySeatHeld(slot))
                    mask |= 1 << slot;
            int count = 0;
            for (int bit = 0; bit <= MaxPeers; bit++)
                if ((mask & (1 << bit)) != 0) count++;
            return count;
        }

        // Recovery authority belongs to a role and a connection incarnation, not just a seat.
        private bool RecoveryIdentityMatches(bool client, int slot, Guid wire, Guid run,
            Guid participant, uint epoch, uint binding)
        {
            return sessionStarted && (client ? IsClient : hosting && !IsClient)
                && slot == (client ? mySlot : 0) && wireSessionId == wire && runId == run
                && participantId == participant && sessionEpoch == epoch && localOriginBinding == binding;
        }

        private Guid ParticipantForSlot(int slot)
        {
            if (slot == (IsClient ? mySlot : 0)) return participantId;
            if (!IsClient)
                foreach (Peer peer in participants.Values)
                    if (peer.assignedSlot == slot) return peer.participantId;
            Peer remote;
            return remotePlayers.TryGetValue(slot, out remote) ? remote.participantId : Guid.Empty;
        }

        // Diagnostics only: which slots currently resolve to a real identity.
        private string ParticipantSlots()
        {
            string result = string.Empty;
            for (int slot = 0; slot <= MaxPeers; slot++)
                if (ParticipantForSlot(slot) != Guid.Empty) result += (result.Length == 0 ? "" : ",") + slot;
            return result.Length == 0 ? "none" : result;
        }

        private void ResetParticipantRun()
        {
            if (IsClient) return;
            checkpointHandoff.ResetParticipantRun();
            participants.Clear();
            foreach (Peer peer in peers.Values)
            {
                peer.loadedFloor = 0;
                peer.floorReplayedFloor = 0;
                peer.recoveryRequired = false;
                peer.hostResumeRequired = false;
                peer.hostResumeSender = null;
                peer.lastDropOperation = 0;
                if (peer.assignedSlot > 0 && peer.participantId != Guid.Empty)
                    participants[peer.participantId] = peer;
            }
        }
    }
}
