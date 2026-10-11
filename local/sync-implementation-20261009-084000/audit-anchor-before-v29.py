"""Version-checked, explicitly bounded human reviews over structured audit data."""
import argparse
from collections import Counter, defaultdict, deque
import json
from pathlib import Path

from audit import canonical, digest, stable_id, write_json, write_rows
from coverage import CATEGORIES, LIFECYCLE, STAGES
from graph import connect


def animator_edge_allowed(edge):
    return edge["kind"] in ("component_owner", "component_mount") or (
        edge["kind"] == "resource_reference" and edge.get("evidence", {}).get("property") in
        ("$.library", "$.ChildAnimator"))


def anchor(project, baseline, relative, text):
    path = project / relative
    if path.suffix != ".cs":
        raise ValueError("Review anchors are C# only")
    current = digest(path)
    expected = baseline.get(str(path))
    if relative.startswith("decompiled/"):
        reused = project / "local/decomp-feasibility-20261008-222848/Assembly-CSharp" / path.name
        expected = baseline.get(str(reused))
    if not expected or current != expected:
        raise ValueError("Review input changed or absent from baseline: " + str(path))
    lines = path.read_text(encoding="utf-8-sig").splitlines()
    found = [i + 1 for i, line in enumerate(lines) if text in line]
    if not found:
        raise ValueError("Review anchor absent: " + str(path) + " :: " + text)
    return {"path": str(path), "sha256": current, "lines": found, "text": text,
            "basis": "human_source_review_checked_against_frozen_bytes"}


def review_sites(anchors):
    """Keep physical evidence identity while retaining all semantic anchor aliases."""
    sites, by_identity = {}, {}
    for key, value in sorted(anchors.items()):
        identity = "review-site:" + stable_id(value)
        site = by_identity.get(identity)
        if site is None:
            site = {"id": identity, "kind": "reviewed_source_site", "name": key,
                    "names": [], "evidence": value, "processed": "version_checked_source_anchor"}
            by_identity[identity] = site
        elif site["evidence"] != value:
            raise ValueError("Conflicting review evidence identity: " + identity)
        site["names"].append(key)
        sites[key] = site
    return sites


def implementation_states(source):
    """Recognize reviewed source shapes, never infer runtime correctness."""
    recovery_old = "!recoveryReadiness.Current.SameNamespace(new RecoveryBaseline())"
    recovery_new = (
        "!RecoveryNamespaceMatches(recoveryReadiness.Current)",
        "if (recoveryReadiness.Stage == RecoveryStage.LoadingFloor)",
        "RecoveryBaseline baseline = recoveryReadiness.Current;",
        "if (recoveryReadiness.Stage == RecoveryStage.CatchingUp) recoveryReadiness.Evaluate();",
        "baseline.OriginBinding == localOriginBinding",
        "baseline.WireSessionId == wireSessionId && baseline.SessionEpoch == sessionEpoch",
    )
    clock_old = "st.history.Add(s.x, s.y, Time.unscaledTime, s.seq);"
    clock_new = (
        "float arrivalTime = SampleArrivalTime();",
        "st.history.Add(s.x, s.y, arrivalTime, s.seq);",
        "st.lastPacket = arrivalTime;",
        "pose.receivedAt = arrivalTime;",
    )
    display_old = "Vector3 target = InterpEntityHistory(st.history, st.prev, st.net, st.lastPacket, interval);"
    display_new = (
        "Vector3 target = InterpEnemyHistory(st, interval);",
        "state.history != null && state.history.Count >= 3",
        "state.history.TrySampleFromAge(Time.unscaledTime - state.lastPacket,",
        "return InterpEntityHistory(state.history, state.prev, state.net, state.lastPacket, interval);",
    )
    return {
        "ruleVersion": 3,
        "recovery": ("original_defect_shape" if recovery_old in source else
                     "candidate_handled" if all(s in source for s in recovery_new) else "unrecognized"),
        "clock": ("original_apply_clock_shape" if clock_old in source else
                  "candidate_handled" if all(s in source for s in clock_new) else "unrecognized"),
        "enemyDisplay": ("original_future_stamp_shape" if display_old in source else
                         "candidate_handled" if all(s in source for s in display_new) else "unrecognized"),
        "verificationCeiling": "source_evidence",
    }


def mimic_intro_state(sources):
    """Three explicit native variants only; source recognition is not test evidence."""
    capture = sources.get("EtgMultiplayerMimicIntro.cs", "")
    hook = sources.get("EtgMultiplayerCannonbalrogEyes.cs", "")
    visual = sources.get("EtgMultiplayerBeholsterCharge.cs", "")
    wire = sources.get("EtgMultiplayerBeholsterChargeWire.cs", "")
    if not capture and "ObserveMimicIntro" not in hook and "MimicIntro = 6" not in wire:
        state = "original_capture_gap"
    else:
        markers = {
            "EtgMultiplayerMimicIntro.cs": (
                '"d8d651e3484f471ba8a2daa4bf535ce6"', '"abfb454340294a0992f4173d6e5898a8"',
                '"2ebf8ef6728648089babb507dec4edb7"', 'prefab.name != "VFX_Mimic_Intro_Muzzleflash"',
                "if (found) return null;", "sprites.Length == 1 && sprites[0] is tk2dSprite",
                "IsClient || !hosting || !sessionStarted", "state.floor != hostFloorCounter",
                "IsEnemyTombstoned(id)", "chargeOwners.Count >= BeholsterChargeWire.MaxOwners",
                "owner.sources.Clear();", "SampleBeholsterCharge(id, owner, true);"),
            "EtgMultiplayerCannonbalrogEyes.cs": ('if (name == "intro_shoot") { plugin.ObserveMimicIntro(id, actor); return; }',),
            "EtgMultiplayerBeholsterCharge.cs": (
                "DiscoverChargeSources(owner, owner.mimicIntroPool, BeholsterChargeWire.MimicIntro);",
                "kind == BeholsterChargeWire.MimicIntro ? MimicIntroPool(view.actor)",
                "TrackMimicIntroOwners();"),
            "EtgMultiplayerBeholsterChargeWire.cs": ("MimicIntro = 6", "&& sprite.Kind != MimicIntro"),
        }
        state = "candidate_handled" if all(marker in sources.get(name, "") for name, parts in markers.items()
                                          for marker in parts) else "unrecognized"
        if ".PlayVfx(" in capture or "AnimationEventTriggered(" in capture:
            state = "unrecognized"
    return {"ruleVersion": 1, "state": state, "verificationCeiling": "source_evidence",
            "scope": "silver/green/wood intro_shoot VFX only; no authored audio or other Mimic variants"}


WEAPON_SHAPES = {
    "render": {
        "old": ("private void ApplyRemoteGunSprite(int slot, RemoteGunVisual visual,",
                "sprite.SetSprite(resource.collection, resource.spriteId);"),
        "new": ("private bool ApplyRemoteGunSprite(int slot, ref RemoteGunVisual visual,",
                "sprite.SetSprite(resource.collection, peer.remoteGunSprite);",
                "if (!GunSpriteDrawable(resource, peer.remoteGunSprite))",
                "definition.physicsEngine == tk2dSpriteDefinition.PhysicsEngine.Physics2D",
                "definition.colliderType != tk2dSpriteDefinition.ColliderType.None",
                "if (visual.sprite != null && visual.sprite.renderer != null) visual.sprite.renderer.enabled = false;")},
    "catalog": {
        "old": ("if (!collectionIndexReady)",),
        "new": ("private const int GunVisualCacheCapacity = 128;",
                "private const float GunAtlasRetrySeconds = 1f;",
                "object.ReferenceEquals(cached.nativeGun, gun)",
                "object.ReferenceEquals(cached.collection, gunSprite.Collection)",
                "if (!collectionIndexReady || Time.unscaledTime >= gunAtlasRetryAt)",
                "if (match != null && !object.ReferenceEquals(match, data))",
                "if (gunVisualResources.Count >= GunVisualCacheCapacity) gunVisualResources.Clear();",
                "InvalidateGunVisualResources();")},
    "descriptor": {
        "old": ("revision < current.equipmentRevision",),
        "new": ("BitConverter.GetBytes(IsClient ? myFloor : hostFloorCounter).CopyTo(pkt, 32);",
                "BitConverter.GetBytes(localOriginBinding).CopyTo(pkt, 36);",
                "ReferenceEquals(PeerForSlot(peer.assignedSlot), peer)",
                "ReferenceEquals(descriptor.owner, peer)",
                "descriptor.wireSession == wireSessionId && descriptor.epoch == sessionEpoch",
                "descriptor.originBinding != 0 && descriptor.originBinding == peer.originBinding",
                "descriptor.floor == (IsClient ? myFloor : hostFloorCounter)",
                "unchecked((short)(revision - current.equipmentRevision)) <= 0",
                "if (!SameWeaponIdentity(current.sample, data))",
                "if (!SameWeaponSample(current.sample, data))",
                "unchecked((int)(descriptor.sourceTick - current.sourceTick)) <= 0",
                "remoteWeaponDescriptorHeads[slot] = descriptor;")},
    "lifetime": {
        "old": ("if (ghosts.TryGetValue(p.Key, out ghost) && ghost != null) alive = true;",),
        "new": ("public GameObject body;", "public RemoteWeaponDescriptor origin;",
                "!object.ReferenceEquals(visual.body, ghost)",
                "!WeaponDescriptorOriginCurrent(peer, visual.origin)",
                "new RemoteGunVisual { body = body, origin = origin }",
                "object.ReferenceEquals(kv.Value.body, ghost)",
                "WeaponDescriptorOriginCurrent(p.Value, kv.Value.origin)")}
}


def weapon_states(source):
    """Only recognizes reviewed common-path shapes, not individual gun coverage."""
    return {"ruleVersion": 1, "verificationCeiling": "source_evidence",
            "states": {name: ("original_defect_shape" if all(text in source for text in rule["old"]) else
                              "candidate_handled" if all(text in source for text in rule["new"]) else
                              "unrecognized") for name, rule in WEAPON_SHAPES.items()},
            "scope": "common weapon footer path only; no individual gun, item, synergy or projectile promotion"}


WEAPON_TICK_SHAPES = {
    "EtgMultiplayerWeapons.cs": (
        "public bool drawReady;",
        "visual.drawReady = false;\n                remoteGunVisuals[slot] = visual;",
        "visual.drawReady = true;\n            remoteGunVisuals[slot] = visual;",
    ),
    "EtgMultiplayerPlayerPresentation.cs": (
        "private bool SetRemoteGunVisible(Peer peer, GameObject ghost, bool visible)",
        "SetRemoteGunVisible(peer, ghost, visible && !downed)",
        "if (peer == null || !remoteGunVisuals.TryGetValue(peer.assignedSlot, out visual)",
        "visible = visible && visual.go != null && visual.drawReady",
        "&& object.ReferenceEquals(visual.body, ghost)",
        "&& WeaponDescriptorOriginCurrent(peer, visual.origin);",
        "if (renderer == null || renderer.enabled == visible) return false;",
        "renderer.enabled = visible;",
    ),
}


def weapon_tick_state(sources):
    """Recognizes the cross-file draw/visibility gate, not native renderer behavior."""
    presentation = sources.get("EtgMultiplayerPlayerPresentation.cs", "")
    if ("private bool SetRemoteGunVisible(int slot, bool visible)" in presentation
            and all("drawReady" not in source for source in sources.values())):
        state = "original_defect_shape"
    elif all(marker in sources.get(file, "") for file, markers in WEAPON_TICK_SHAPES.items()
             for marker in markers):
        state = "candidate_handled"
    else:
        state = "unrecognized"
    return {"ruleVersion": 1, "state": state, "verificationCeiling": "source_evidence",
            "scope": "Common weapon draw-to-presentation gate only; no individual gun, item or native acceptance"}


BANDWIDTH_SHAPES = {
    "EtgMultiplayerSteamSocketsTransport.cs": (
        "internal const int MalformedTrafficBucket = 256;",
        "new MessageTraffic[257]", "new int[6]",
        "internal MessageTraffic GetMessageTraffic(int bucket)",
        "return messageTraffic[bucket];",
        "BitConverter.ToUInt32(data, offset) == WireProtocol.Magic",
        "int innerOffset = offset + WireProtocol.EnvelopeSize;",
        "BitConverter.ToUInt16(data, offset + WireProtocol.OffsetInnerLength) == innerCount",
        "BitConverter.ToUInt16(data, offset + WireProtocol.OffsetReserved) == WireProtocol.ReservedMustBeZero",
        "WireProtocol.IsKnownScope(data[offset + WireProtocol.OffsetScope])",
        "data[innerOffset + WireProtocol.OffsetEnvelopeType] != WireProtocol.MsgWorldEnvelope",
        "else bucket = MalformedTrafficBucket;",
        "messageTraffic[bucket].BytesSent += count;",
        "messageTraffic[bucket].BytesReceived += count;",
        "messageTraffic[bucket].EnvelopeBytesSent += envelopeBytes;",
        "messageTraffic[bucket].EnvelopeBytesReceived += envelopeBytes;",
        "CountMessageTraffic(data, 0, copied, false);",
        "CountMessageTraffic(buffer, offset, count, true);",
        "double.IsNaN(now) || double.IsInfinity(now)",
        "now >= trafficDiagnosticAt && now - trafficDiagnosticAt < 1.0",
        'AppendTraffic(text, "malformed", malformed.BytesReceived, malformed.BytesSent);',
        'AppendTraffic(text, "other", BytesReceived - shownReceived - malformed.BytesReceived,'),
    "EtgMultiplayerSteamBridge.cs": (
        '":sockTypesRxTx=" + steamSocketsTransport.MessageTrafficDiagnostics()',),
    "EtgMultiplayerTransportPolicy.cs": ("public string Name;", "row.Name = name;"),
}


def bandwidth_state(sources):
    """Counter visibility only: no wire efficiency, native delivery, or performance claim."""
    adapter = sources.get("EtgMultiplayerSteamSocketsTransport.cs", "")
    old = ("BytesSent += count;", "BytesReceived += copied;")
    feature_absent = all("MessageTraffic" not in source for source in sources.values())
    if feature_absent and all(marker in adapter for marker in old):
        state = "original_aggregate_only"
    elif all(marker in sources.get(file, "") for file, markers in BANDWIDTH_SHAPES.items() for marker in markers):
        state = "candidate_handled"
    else:
        state = "unrecognized"
    return {"ruleVersion": 1, "state": state, "verificationCeiling": "source_evidence",
            "scope": "Sockets accepted/staged datagram accounting; not authenticated gameplay, physical bytes or compression"}


GOOP_ALLOCATION_SHAPES = (
    "private struct GoopFloatBits", "private struct GoopFingerprintMixer",
    "[System.Runtime.InteropServices.FieldOffset(0)] public float Value;",
    "[System.Runtime.InteropServices.FieldOffset(0)] public uint Bits;",
    "Value = MixBits(Value, new GoopFloatBits { Value = value }.Bits);",
    "GoopFingerprintMixer hash = new GoopFingerprintMixer(result);",
    "MixGoopEffect(ref hash.Value, definition.fireEffect)",
    "MixGoopEffect(ref hash.Value, definition.CheeseModifierEffect)",
    "GoopFingerprintMixer hash = new GoopFingerprintMixer(MixBits(result, effect == null ? 0u : 1u));",
    "hash.Value = MixGoopString(hash.Value, effect.effectIdentifier);",
    "result = hash.Value;", "if (visited.Count >= 64) return 0;",
    "if (count > 64) return false;", "type != typeof(GameActorCheeseEffect)) return false;",
    "GoopDefinitionFingerprint(definition) == identity.Content ? definition : null;",
)


def goop_allocation_state(source):
    if "GoopFingerprintMixer" not in source and all(marker in source for marker in (
            "BitConverter.ToUInt32(BitConverter.GetBytes(value), 0)",
            "Action<float> addFloat", "if (visited.Count >= 64) return 0;")):
        state = "original_allocation_shape"
    elif all(marker in source for marker in GOOP_ALLOCATION_SHAPES) and "Action<float> addFloat" not in source:
        state = "candidate_handled"
    else:
        state = "unrecognized"
    return {"ruleVersion": 1, "state": state, "verificationCeiling": "source_evidence",
            "scope": "Bounded content fingerprint allocation only; not all Goop effects or native frame-time acceptance"}


AUDIO_CAPTURE_SHAPES = {
    "EtgMultiplayerAuthoredAudioCapture.cs": (
        "private const int AuthoredAudioObservationCapacity = 256;",
        "private const int AuthoredAudioNameLimit = 256;",
        '"ProcessEvents"', '"WarpClipToLocalTime"', '"HandleAnimationEvent"',
        'if (calls != 1) throw new InvalidOperationException("Authored audio requires exactly one native PostEvent call");',
        "owner.labels.AddRange(call.labels);",
        "ExceptionBlockType.EndExceptionBlock",
        "AuthoredAudioOrigin origin = plugin == null ? default(AuthoredAudioOrigin) : plugin.CaptureAuthoredAudioOrigin();",
        "uint playingId = AkSoundEngine.PostEvent(eventName, emitter);",
        "return playingId;",
        "if (!authoredAudioCaptureReady || !sessionStarted || IsClient",
        "!object.ReferenceEquals(origin.lease, authoredAudioCaptureLease)",
        "sessionEpoch != origin.epoch || hostFloorCounter != origin.floor || wireSessionId != origin.wire",
        "authoredAudioSequence == ulong.MaxValue",
        "authoredAudioReplaced++;",
        "Array.Clear(authoredAudioObservations, 0, authoredAudioObservations.Length);",
    ),
    "EtgMultiplayerMod.cs": ("InstallAuthoredAudioCaptureHooks(h);", "ClearAuthoredAudioCapture();"),
    "EtgMultiplayerSteamBridge.cs": ("+ AuthoredAudioCaptureDiagnostics()",),
}


def audio_capture_state(sources):
    if not sources.get("EtgMultiplayerAuthoredAudioCapture.cs") and all(
            "AuthoredAudioCapture" not in source for source in sources.values()) and \
            "InstallCannonbalrogEyeHooks(h);" in sources.get("EtgMultiplayerMod.cs", ""):
        state = "original_missing_capture"
    elif all(marker in sources.get(name, "") for name, markers in AUDIO_CAPTURE_SHAPES.items() for marker in markers):
        state = "capture_only_transport_open"
    else:
        state = "unrecognized"
    return {"ruleVersion": 1, "state": state, "verificationCeiling": "source_evidence",
            "scope": "Three authored PostEvent observations only; reliable delivery, owner leases, loop/stop recovery and client playback remain open"}


AUDIO_OWNER_SHAPES = {
    "EtgMultiplayerAuthoredAudioCapture.cs": (
        "public AuthoredAudioEnemyOwner owner;",
        "|| !hosting || !object.ReferenceEquals(Instance, this)",
        "if (!object.ReferenceEquals(Instance, this) || !sessionStarted || IsClient || !hosting",
        "AuthoredAudioEnemyOwner owner = origin.plugin == null ? default(AuthoredAudioEnemyOwner)",
        ": plugin.CaptureAuthoredAudioEnemyOwner(source, site);",
        "if (source == null) return null;",
        "if (actor == null || actor.CompanionOwner != null) return default(AuthoredAudioEnemyOwner);",
        "if (!object.ReferenceEquals(state.actor, actor) || state.floor != hostFloorCounter) continue;",
        "if (owner.state != null || pair.Key < 0 || pair.Key > ushort.MaxValue",
        "guid = state.guid, actor = actor, state = state, lease = state.authoredAudioLease",
        "if (owner.state == null || owner.actor == null || owner.actor.CompanionOwner != null",
        "!object.ReferenceEquals(AuthoredAudioSourceActor(source, site), owner.actor)",
        "current.id == owner.id && current.floor == owner.floor && current.guid == owner.guid",
        "object.ReferenceEquals(current.state, owner.state)",
        "object.ReferenceEquals(current.lease, owner.lease)",
        "pair.Value.authoredAudioLease = new object();",
        "(owner.state != null && !AuthoredAudioEnemyOwnerCurrent(owner, source, site))",
        "emitter = emitter, owner = owner",
        "copy[i].emitter != null && AuthoredAudioEnemyOwnerCurrent(copy[i].owner, copy[i].source, copy[i].site)",
    ),
    "EtgMultiplayerMod.cs": (
        "public object authoredAudioLease = new object();",
        "inst.RenewAuthoredAudioEnemyLease(__instance);\n            inst.OnEnemyEnabled(__instance);",
    ),
}


def audio_owner_state(sources):
    capture = audio_capture_state(sources)["state"]
    if capture == "original_missing_capture":
        state = "original_missing_capture"
    elif capture == "capture_only_transport_open" and \
            "AuthoredAudioEnemyOwner" not in sources.get("EtgMultiplayerAuthoredAudioCapture.cs", ""):
        state = "original_unbound_capture"
    elif capture == "capture_only_transport_open" and all(
            marker in sources.get(name, "") for name, markers in AUDIO_OWNER_SHAPES.items() for marker in markers):
        state = "roster_lease_only_transport_open"
    else:
        state = "unrecognized"
    return {"ruleVersion": 1, "state": state, "verificationCeiling": "source_evidence",
            "scope": "Enemy roster association frozen before native PostEvent, revalidated after return and invalidated on EnemyEnableHook; exact emitter/native playing-instance lifetime and reliable client playback remain open"}


RECOVERY_BASELINE_SHAPES = (
    "if (!sessionStarted || (!installingBaseline && !incomeBaselineInstalled)) return false;",
    "if (IsClient && mySlot <= 0) return false;",
    "if (gm == null || gm.IsFoyer || gm.IsLoadingLevel) return false;",
    "if (IsClient && (pendingStartSeen || followLoadTimer >= 0f || clientLoadingFloor != null)) return false;",
    "if (player == null || player.carriedConsumables == null) return false;",
    'BeginRecoveryBarrier("income-baseline", (ushort)(IsClient ? myFloor : hostFloorCounter));',
    "bool ready = IncomeApplicationReady(true);",
    "if (!ready)\n            {\n                incomePendingNotReady++;\n                return;\n            }",
    "bool branchChanged = !wallet.BranchId.Equals(branch);",
    "if (incomeWalletRestored)",
    "wallet.Reset(participantId, branch);",
    "wallet.AdoptBaseline(commitSeq, cumulative, baselineIdFrom(branch, commitSeq, cumulative));",
    "if (commitSeq != 0UL)",
    "IncomeApplyResult result = IncomeApplicator.Apply(wallet, baseline, ready);",
    "incomeInstalledNamespace = recoveryReadiness.Current;",
)


def recovery_baseline_state(source):
    """Bounded prerequisite ordering only; does not establish native coin install."""
    source = source.replace("\r\n", "\n")
    # This rule checks prerequisites, not which durability adoption operation follows.
    source = source.replace("wallet.AdoptPendingBaseline(", "wallet.AdoptBaseline(")
    start = source.find("private void InstallIncomeBaseline(")
    end = source.find("private void InstallBaselineCoinState(", start)
    body = source[start:end] if 0 <= start < end else ""
    gate = RECOVERY_BASELINE_SHAPES[7]
    old = ("bool ready = IncomeApplicationReady(true);", "if (incomeWalletRestored)",
           "wallet.Reset(participantId, branch);", "if (commitSeq != 0UL)")
    if body and all(marker in body for marker in old) and "if (!ready)" not in body:
        state = "original_partial_install_before_ready"
    elif all(marker in source for marker in RECOVERY_BASELINE_SHAPES) and all(
            marker in body for marker in RECOVERY_BASELINE_SHAPES[5:14]) and (
            body.index(RECOVERY_BASELINE_SHAPES[5]) < body.index(RECOVERY_BASELINE_SHAPES[6])
            < body.index(gate) < body.index(RECOVERY_BASELINE_SHAPES[8])
            < body.index("wallet.Reset(participantId, branch);")):
        state = "prerequisite_gate_only"
    else:
        state = "unrecognized"
    return {"ruleVersion": 2, "state": state, "verificationCeiling": "source_evidence",
            "scope": "Zero/fresh/restored incoming income baseline defers wallet mutation, live coin apply and successful ACK until native prerequisites; not full recovery or durable/native install acceptance"}

RECOVERY_DURABILITY_SHAPES = {
    "EtgMultiplayerCurrency.cs": (
        "wallet.AdoptPendingBaseline(commitSeq, cumulative, baselineIdFrom(branch, commitSeq, cumulative));",
        "wallet.AdoptPendingBaseline(commitSeq, cumulative, incomeBaselineId);",
        "RequestIncomePersist();\n                    SendIncomeAck(commitSeq, AckInMemory);",
        "RequestIncomePersist();\n            SendIncomeAck(commitSeq, AckInMemory);",
        "persistCommitSeq = wallet.InMemoryAppliedCommit;",
        "persistCumulative = wallet.InMemoryAppliedEarned;",
        "if (!incomePersistPending || now < incomePersistAt) return;",
        "WriteIncomeJournal(wallet, persistCommitSeq, persistCumulative);",
        "wallet.MarkPersistFailed();",
        "wallet.MarkPersistCompleted(persistCommitSeq, persistCumulative);",
        "if (IsClient) SendIncomeAck(persistCommitSeq, AckDurable);",
    ),
    "EtgMultiplayerIncome.cs": (
        "public void AdoptPendingBaseline(ulong commitSeq, long cumulativeEarned, Guid baselineId)",
        "InMemoryAppliedCommit = commitSeq;",
        "InMemoryAppliedEarned = cumulativeEarned;",
        "PendingBaselineId = baselineId;",
        "Persist = PersistState.Dirty;",
        "DeltaSincePersist = InMemoryAppliedEarned - DurableAppliedEarned;",
    ),
}


def recovery_durability_state(sources):
    sources = {name: text.replace("\r\n", "\n") for name, text in sources.items()}
    currency = sources.get("EtgMultiplayerCurrency.cs", "")
    wallet = sources.get("EtgMultiplayerIncome.cs", "")
    start = currency.find("private void InstallIncomeBaseline(")
    end = currency.find("private void InstallBaselineCoinState(", start)
    installer = currency[start:end] if 0 <= start < end else ""
    tail = installer[installer.find("bool branchChanged ="):] if "bool branchChanged =" in installer else ""
    start = wallet.find("public void AdoptPendingBaseline(")
    end = wallet.find("\n        }", start)
    pending = wallet[start:end] if 0 <= start < end else ""
    if tail.count("wallet.AdoptBaseline(") == 2 and tail.count("SendIncomeAck(commitSeq, AckDurable);") == 2 \
            and "RequestIncomePersist();" not in tail:
        state = "original_baseline_ack_ahead_of_journal"
    elif all(marker in sources.get(name, "") for name, markers in RECOVERY_DURABILITY_SHAPES.items()
             for marker in markers) and all(marker in pending for marker in RECOVERY_DURABILITY_SHAPES["EtgMultiplayerIncome.cs"]) \
            and tail.count("wallet.AdoptPendingBaseline(") == 2 and tail.count("RequestIncomePersist();") == 2 \
            and tail.count("SendIncomeAck(commitSeq, AckInMemory);") == 2 and "AckDurable" not in tail \
            and "DurableAppliedCommit =" not in pending and "DurableAppliedEarned =" not in pending:
        state = "journal_completion_ack_only"
    else:
        state = "unrecognized"
    return {"ruleVersion": 1, "state": state, "verificationCeiling": "source_evidence",
            "scope": "Network baseline queues income journal before durable promotion; actual filesystem crash durability, player-save coupling and native recovery remain open"}


RECOVERY_COIN_SHAPES = (
    "private bool ApplyLiveCoinBaseline(byte[] packet, int coinOffset, int coinCount)",
    "incomeBaselineInstalled = false;\n            liveCoinsInstalled = false;\n            try",
    "if (!ApplyLiveCoinBaseline(packet, coinOffset, coinCount)) return;",
    "liveCoinsInstalled = true;\n                incomeBaselineInstalled = true;",
    "incomeInstalledNamespace = recoveryReadiness.Current;",
    "finally\n            {",
    "if (!liveCoinsInstalled && recoveryReadiness.GameplayAllowed)",
    'recoveryReadiness.CancelInstall("live-coin-baseline-incomplete");',
    "bool complete = true;",
    "if (floor != (ushort)(IsClient ? myFloor : hostFloorCounter)) continue;",
    "worldCoins.TryGetValue(coinId, out existing);",
    "if (coinTerminals.IsTerminal(coinId))",
    "if (existing != null && existing.phase == CoinPhaseGrounded) DestroyCoinReplica(coinId);",
    "if (existing.phase != CoinPhaseGrounded || existing.pickup != null) continue;",
    "CreateCoinReplica(coin);\n                if (coin.pickup == null) { complete = false; continue; }",
    "return complete;",
    "if (!ReferenceEquals(coin.pickup, null))\n                coinIdByObject.Remove(coin.pickup.GetInstanceID());",
)


def recovery_coin_state(source):
    """Recognize reviewed installation gates; never infer Unity materialization."""
    source = source.replace("\r\n", "\n")
    install = source.partition("private void InstallBaselineCoinState(")[2].partition(
        "private static Guid baselineIdFrom(")[0]
    apply = source.partition("private bool ApplyLiveCoinBaseline(")[2].partition(
        "private byte[] BuildCoinBaseline(")[0]
    if ("private void ApplyLiveCoinBaseline(" in source and
            "if (worldCoins.ContainsKey(coinId)) continue;" in source and
            "ApplyLiveCoinBaseline(packet, coinOffset, coinCount);\n            liveCoinsInstalled = true;" in install):
        state = "original_coin_missing_but_ready"
    elif all(marker in source for marker in RECOVERY_COIN_SHAPES) and install and apply:
        state = "materialization_gates_readiness_only" if (
            install.index("incomeBaselineInstalled = false;") <
            install.index("if (!ApplyLiveCoinBaseline(") < install.index("liveCoinsInstalled = true;") and
            apply.index("if (coinTerminals.IsTerminal(coinId))") < apply.index("keep.Add(coinId);") <
            apply.index("if (existing != null)") and
            install.index("finally") < install.index('recoveryReadiness.CancelInstall(')
        ) else "unrecognized"
    else:
        state = "unrecognized"
    return {"ruleVersion": 1, "state": state, "verificationCeiling": "source_evidence",
            "scope": "Live-coin baseline materialization, retry and Ready revocation only; native pool/render/collision and other recovery providers remain unverified"}


RECOVERY_COIN_IDENTITY_SHAPES = (
    "if (!ValidateLiveCoinBaselineRows(packet, coinOffset, coinCount))\n"
    "            {\n                incomeProtocolErrors++;\n"
    '                RequestIncomeBaseline("conflicting-coin-baseline");\n'
    "                return;\n            }",
    "if (coinCount == 0) return true;",
    "Dictionary<uint, int> firstRows = new Dictionary<uint, int>();",
    "for (int i = 0; i < coinCount; i++)",
    "int at = coinOffset + i * CoinBaselineCoinSize;",
    "uint coinId = BitConverter.ToUInt32(packet, at);",
    "if (!firstRows.TryGetValue(coinId, out first))\n"
    "                {\n                    firstRows.Add(coinId, at);\n"
    "                    continue;\n                }",
    "for (int field = 4; field < CoinBaselineCoinSize - 2; field++)",
    "if (packet[first + field] != packet[at + field]) return false;",
    "return true;",
)


def recovery_coin_identity_state(source):
    """Bounded source classifier; product execution is recorded separately."""
    source = source.replace("\r\n", "\n")
    receiver = source.partition("private void HandleCoinBaseline(byte[] packet)")[2].partition(
        "private static bool ValidateLiveCoinBaselineRows(")[0].partition(
        "private void InstallIncomeBaseline(")[0]
    validator = source.partition(
        "private static bool ValidateLiveCoinBaselineRows(byte[] packet, int coinOffset, int coinCount)"
    )[2].partition("private void InstallIncomeBaseline(")[0]
    install = "InstallIncomeBaseline(commitSeq, cumulative, cutRevision, packet, offset, terminalCount,"
    gate = RECOVERY_COIN_IDENTITY_SHAPES[0]
    state = "unrecognized"
    if receiver and install in receiver and "private void InstallIncomeBaseline(" in source:
        if "ValidateLiveCoinBaselineRows" not in receiver and not validator:
            state = "original_conflicting_coin_rows_accepted"
        elif (gate in receiver and receiver.index(gate) < receiver.index(install)
              and validator and all(marker in validator for marker in RECOVERY_COIN_IDENTITY_SHAPES[1:])
              and validator.index("firstRows.TryGetValue") < validator.index("for (int field = 4;")
              and validator.index("return false;") < validator.rindex("return true;")):
            state = "coin_row_identity_preflight_only"
    return {"ruleVersion": 1, "state": state, "verificationCeiling": "source_evidence",
            "scope": "Conflicting same-ID live-coin rows within one baseline are rejected before installation; cross-packet revision/cut order, native rendering and other providers remain open"}


COIN_TERMINAL_SHAPES = (
    ": coinTerminals.InstallTerminal(coinId, state, revision);\n                    if (!installed) return;",
    "if (coinId == 0u || revision == 0u\n"
    "                || (state != CoinTerminalState.Collected && state != CoinTerminalState.Expired)) return false;",
    "if (record.State != state) return false;\n"
    "                if (record.AuthoritativeTerminal) return record.Revision == revision;",
    "if (!found && AtCapacity)\n            {\n                CapacityHolds++;\n"
    "                BaselineRequests++;\n                return false;\n            }",
    "record.Revision = revision;\n            record.AuthoritativeTerminal = true;",
    "AdvanceRevision(revision);",
    "if (nextRevision != 0u) return true;",
    "if (nextRevision != 0u && revision >= nextRevision)\n"
    "                nextRevision = revision == uint.MaxValue ? 0u : revision + 1u;",
)


def coin_terminal_state(currency, income):
    """Source-level import/counter shape, not all cut/delivery/lifecycle semantics."""
    currency, income = (text.replace("\r\n", "\n") for text in (currency, income))
    install = currency.partition("private void InstallBaselineCoinState(")[2].partition(
        "private static Guid baselineIdFrom(")[0]
    ledger = income.partition("public sealed class CoinTerminalLedger")[2]
    terminal = ledger.partition("public bool InstallTerminal(uint coinId, byte state, uint revision)")[2].partition(
        "private bool CanAllocateRevision()")[0]
    available = ledger.partition("private bool CanAllocateRevision()")[2].partition(
        "private void AdvanceRevision(")[0]
    advance = ledger.partition("private void AdvanceRevision(uint revision)")[2].partition(
        "public bool MarkGrounded(")[0]
    allocate = ledger.partition("public bool MarkTerminal(")[2].partition("public bool InstallTerminal(")[0]
    grounded = ledger.partition("public bool MarkGrounded(")[2].partition("public int CompactBehindCut(")[0]
    import_marker = COIN_TERMINAL_SHAPES[0]
    if coin_capacity_state(currency, income)["state"] == "validated_coin_baseline_reclamation_only":
        import_marker = "coinTerminals.InstallPreparedBaseline(prepared);"
    state = "unrecognized"
    if ("else coinTerminals.MarkTerminal(coinId, state, 0UL);" in install
            and "public bool InstallTerminal(" not in ledger):
        state = "original_terminal_revision_reallocated"
    elif (import_marker in install and terminal and available and advance and allocate and grounded
          and all(marker in terminal for marker in COIN_TERMINAL_SHAPES[1:6])
          and COIN_TERMINAL_SHAPES[6] in available and COIN_TERMINAL_SHAPES[7] in advance
          and allocate.count("if (!CanAllocateRevision()) return false;") == 2
          and "if (!CanAllocateRevision()) return false;" in grounded
          and "AdvanceRevision(revision);" in grounded
          and install.index(import_marker) < install.index("if (!ApplyLiveCoinBaseline(")):
        state = "authoritative_terminal_import_only"
    return {"ruleVersion": 1, "state": state, "verificationCeiling": "source_evidence",
            "scope": "Baseline terminal revision, immutable imported identity and install failure gate only; grant/remove revisions, cut ordering, all host allocation callers, native pooling and full recovery remain open"}


COIN_CAPACITY_SHAPES = {
    "EtgMultiplayerCurrency.cs": (
        ("private void InstallIncomeBaseline(", "private bool TryPrepareBaselineCoinState(",
         "if (!TryPrepareBaselineCoinState(packet, terminalOffset, terminalCount, coinOffset, coinCount,\n"
         "                cutRevision, out prepared))"),
        ("private void InstallIncomeBaseline(", "private bool TryPrepareBaselineCoinState(",
         'if (recoveryReadiness.GameplayAllowed) recoveryReadiness.CancelInstall("coin-baseline-ledger");\n'
         "                SendIncomeAck(wallet.InMemoryAppliedCommit, AckNeedBaseline);\n                return;"),
        ("private bool TryPrepareBaselineCoinState(", "private void InstallBaselineCoinState(",
         "coinSnapshotApplying ? (uint?)coinSnapshotRevisionBoundary : null, out prepared"),
        ("private void InstallBaselineCoinState(", "private static Guid baselineIdFrom(",
         "coinTerminals.InstallPreparedBaseline(prepared);"),
    ),
    "EtgMultiplayerIncome.cs": (
        ("public bool TryPrepareBaseline(", "public void InstallPreparedBaseline(",
         "frontier.HasValue && cutRevision > frontier.Value"),
        ("public bool TryPrepareBaseline(", "public void InstallPreparedBaseline(",
         "if (prior.State != incoming.State || prior.Revision != incoming.Revision) return false;"),
        ("public bool TryPrepareBaseline(", "public void InstallPreparedBaseline(",
         "if (prior.State != incoming.State\n"
         "                        || (prior.AuthoritativeTerminal && prior.Revision != incoming.Revision)) return false;"),
        ("public bool TryPrepareBaseline(", "public void InstallPreparedBaseline(",
         "if (liveIds.Contains(id)) continue;"),
        ("public bool TryPrepareBaseline(", "public void InstallPreparedBaseline(",
         "? frontier.HasValue && record.Revision <= frontier.Value && record.Revision <= cut\n"
         "                    : record.Revision <= cut;"),
        ("public bool TryPrepareBaseline(", "public void InstallPreparedBaseline(",
         "if (candidate.Count > Capacity) return false;"),
        ("public bool TryPrepareBaseline(", "public void InstallPreparedBaseline(",
         "candidate.CutRevision = cut;\n            candidate.AdvanceRevision(cut);\n            prepared = candidate;"),
        ("public int CompactBehindCut(", "public void Clear(",
         "if (cutRevision < CutRevision) return 0;"),
    ),
}


def coin_capacity_state(currency, income):
    sources = dict(zip(COIN_CAPACITY_SHAPES, (currency.replace("\r\n", "\n"), income.replace("\r\n", "\n"))))
    install = sources["EtgMultiplayerCurrency.cs"].partition("private void InstallIncomeBaseline(")[2].partition(
        "private bool TryPrepareBaselineCoinState(")[0]
    coins = sources["EtgMultiplayerCurrency.cs"].partition("private void InstallBaselineCoinState(")[2].partition(
        "private static Guid baselineIdFrom(")[0]
    matches = [marker in sources[name].partition(start)[2].partition(end)[0]
               for name, shapes in COIN_CAPACITY_SHAPES.items() for start, end, marker in shapes]
    state = "unrecognized"
    if ("coinTerminals.InstallTerminal(coinId, state, revision)" in coins
            and "int compacted = coinTerminals.CompactBehindCut(cutRevision);" in coins
            and "TryPrepareBaselineCoinState(" not in sources["EtgMultiplayerCurrency.cs"]):
        state = "original_coin_baseline_compaction_after_admission"
    elif (all(matches) and "wallet.Reset(" in install and "IncomeApplicator.Apply(" in install
          and install.index("if (!TryPrepareBaselineCoinState(") < install.index("wallet.Reset(")
          and install.index("if (!TryPrepareBaselineCoinState(") < install.index("IncomeApplicator.Apply(")
          and "if (!ApplyLiveCoinBaseline(" in coins
          and coins.index("coinTerminals.InstallPreparedBaseline(") < coins.index("if (!ApplyLiveCoinBaseline(")):
        state = "validated_coin_baseline_reclamation_only"
    return {"ruleVersion": 1, "state": state, "verificationCeiling": "source_evidence",
            "scope": "Receiver-side validated cut reclamation before terminal admission, complete-frontier bounded absent grounded retirement, and terminal conflict preflight before wallet only. Host cut production, full live-set transactional admission, cross-namespace lifecycle, native acceptance and full inventory remain open."}


COIN_ADMISSION_SHAPES = (
    "uint revision = BitConverter.ToUInt32(packet, at + 16);",
    "if (!coinTerminals.MarkGrounded(coinId, revision))\n"
    "                {\n                    coinTerminalCapacityHolds++;\n"
    "                    complete = false;\n"
    '                    RequestIncomeBaseline("live-coin-ledger");\n'
    "                    continue;\n                }",
    "if (existing.phase != CoinPhaseGrounded || existing.pickup != null) continue;",
    "coin.revision = revision;",
    "if (!ApplyLiveCoinBaseline(packet, coinOffset, coinCount)) return;",
    "if (!liveCoinsInstalled && recoveryReadiness.GameplayAllowed)\n"
    '                    recoveryReadiness.CancelInstall("live-coin-baseline-incomplete");',
)


def coin_admission_state(currency):
    """Bounded source evidence for live ledger admission, not capacity recovery."""
    currency = currency.replace("\r\n", "\n")
    apply = currency.partition("private bool ApplyLiveCoinBaseline(")[2].partition(
        "private byte[] BuildCoinBaseline()")[0]
    install = currency.partition("private void InstallBaselineCoinState(")[2].partition(
        "private static Guid baselineIdFrom(")[0]
    order = ("if (floor !=", "if (coinTerminals.IsTerminal(coinId))", "keep.Add(coinId);",
             COIN_ADMISSION_SHAPES[0], COIN_ADMISSION_SHAPES[1], "if (existing != null)",
             "worldCoins[coinId] = coin;", "CreateCoinReplica(coin);")
    state = "unrecognized"
    if ("coinTerminals.MarkGrounded(coinId, coin.revision);" in apply
            and "if (!coinTerminals.MarkGrounded(" not in apply):
        state = "original_live_ledger_refusal_ignored"
    elif (all(marker in apply for marker in COIN_ADMISSION_SHAPES[:4])
          and all(marker in install for marker in COIN_ADMISSION_SHAPES[4:])
          and all(marker in apply for marker in order)
          and [apply.index(marker) for marker in order] == sorted(apply.index(marker) for marker in order)
          and "bool complete = true;" in apply and "return complete;" in apply):
        state = "live_ledger_admission_gate_only"
    return {"ruleVersion": 1, "state": state, "verificationCeiling": "source_evidence",
            "scope": "Live baseline refuses ledger rejection before existing-copy reuse or new allocation and keeps readiness pending; full capacity relief, cut ordering, spawn/grant/remove channels and native lifecycle remain open"}


COIN_ORDER_SHAPES = (
    "if (coinId == 0u || revision == 0u || revision <= coinTerminals.CutRevision)\n"
    "            {\n                coinTerminalStaleRejects++;\n                return;\n            }",
    "uint revision = BitConverter.ToUInt32(packet, 11);",
    "if (coinTerminals.TryGet(coinId, out state, out groundedRevision)\n"
    "                && state == CoinTerminalState.Grounded && revision <= groundedRevision)\n"
    "            {\n                coinTerminalStaleRejects++;\n                return;\n            }",
    "if (!coinTerminals.InstallTerminal(coinId, CoinTerminalState.Expired, revision))\n"
    "            {\n                coinTerminalCapacityHolds++;\n"
    "                incomeBaselineInstalled = false;\n                liveCoinsInstalled = false;\n"
    "                if (recoveryReadiness.GameplayAllowed)\n"
    '                    recoveryReadiness.CancelInstall("coin-remove-incomplete");\n'
    '                RequestIncomeBaseline("coin-remove-ledger");\n                return;\n            }',
)


def coin_order_state(currency):
    """Source gate evidence only; transport, grants and host cut scheduling differ."""
    currency = currency.replace("\r\n", "\n")
    spawn = currency.partition("private void HandleCoinSpawn(")[2].partition("private void HandleCoinRemove(")[0]
    remove = currency.partition("private void HandleCoinRemove(")[2].partition("private void CreateCoinReplica(")[0]
    state = "unrecognized"
    if ("coinTerminals.MarkTerminal(coinId, CoinTerminalState.Expired, 0UL);" in remove
            and "CutRevision" not in spawn and "InstallTerminal(" not in remove):
        state = "original_remove_revision_ignored_and_spawn_cut_missing"
    elif (COIN_ORDER_SHAPES[0] in spawn and all(marker in remove for marker in COIN_ORDER_SHAPES)
          and "if (!IsClient || packet.Length != CoinSpawnPacketSize) return;" in spawn
          and "if (!IsClient || packet.Length != CoinRemovePacketSize) return;" in remove
          and "CreateCoinReplica(coin);" in spawn and "DestroyCoinReplica(coinId);" in remove
          and spawn.index(COIN_ORDER_SHAPES[0]) < spawn.index("CreateCoinReplica(coin);")
          and remove.index(COIN_ORDER_SHAPES[1]) < remove.index(COIN_ORDER_SHAPES[0])
          < remove.index(COIN_ORDER_SHAPES[2]) < remove.index(COIN_ORDER_SHAPES[3])
          < remove.index("DestroyCoinReplica(coinId);")):
        state = "incremental_spawn_remove_order_gate_only"
    return {"ruleVersion": 1, "state": state, "verificationCeiling": "source_evidence",
            "scope": "Incremental spawn/remove cut admission, host removal revision and refused-terminal readiness only; baseline snapshot ordering, grants/adopts, host capacity relief, authenticated delivery and native lifecycle remain open"}


COIN_GRANT_SHAPES = {
    "EtgMultiplayerCurrency.cs": (
        ("private void GrantTeamIncome(", "private void RecordAndSendClaimAnswer(",
         "if (!coinTerminals.CanMarkTerminal(coin.coinId))\n"
         "            {\n                coinTerminalCapacityHolds++;\n                return;\n            }"),
        ("private void GrantTeamIncome(", "private void RecordAndSendClaimAnswer(",
         "FinishCoin(coin, collectorSlot, commit.CommitSeq);\n"
         "            commit.TerminalRevision = coin.revision;\n"
         "            byte[] packet = BuildCoinGrant(commit, coin.amount);"),
        ("private void FinishCoin(", "private void ApplyIncomeCommit(",
         "if (!coinTerminals.MarkTerminal(coin.coinId, CoinTerminalState.Collected, commitSeq)) return;\n"
         "            coin.revision = coinTerminals.RevisionOf(coin.coinId);"),
        ("private void ApplyIncomeCommit(", "private void HoldCoinGrant(",
         "bool importTerminal = !hostSide && commit.CoinId != 0u\n"
         "                && commit.TerminalRevision > coinTerminals.CutRevision;"),
        ("private void ApplyIncomeCommit(", "private void HoldCoinGrant(",
         "if (!hostSide && commit.CoinId != 0u && (commit.TerminalRevision == 0u\n"
         "                || (importTerminal && !coinTerminals.CanInstallTerminal(commit.CoinId,\n"
         "                    CoinTerminalState.Collected, commit.TerminalRevision))))\n"
         "            {\n                HoldCoinGrant();\n                return;\n            }"),
        ("private void ApplyIncomeCommit(", "private void HoldCoinGrant(",
         "if (!coinTerminals.InstallTerminal(commit.CoinId, CoinTerminalState.Collected, commit.TerminalRevision))\n"
         "                { HoldCoinGrant(); return; }\n"
         "                if (!alreadyTerminal) StartCoinFlight(commit.CoinId, commit.CollectorSlot);"),
        ("private void HoldCoinGrant(", "private void HandleCoinGrant(",
         "incomeBaselineInstalled = false;\n            liveCoinsInstalled = false;\n"
         '            if (recoveryReadiness.GameplayAllowed) recoveryReadiness.CancelInstall("coin-grant-incomplete");\n'
         '            RequestIncomeBaseline("coin-grant-ledger");'),
        ("private void HandleCoinGrant(", "private byte WalletAckState(",
         "commit.TerminalRevision = BitConverter.ToUInt32(packet, 61);"),
        ("private void HandleCoinLedger(", "private byte[] BuildCoinLedger(",
         "commit.TerminalRevision = BitConverter.ToUInt32(packet, 61);"),
        ("private byte[] BuildCoinLedger(", "private byte[] BuildCoinSpawn(",
         "Array.Copy(BitConverter.GetBytes(commit.TerminalRevision), 0, packet, 61, 4);"),
        ("private byte[] BuildCoinGrant(", "private byte[] BuildCoinAdopt(",
         "Array.Copy(BitConverter.GetBytes(commit.TerminalRevision), 0, packet, 61, 4);"),
    ),
    "EtgMultiplayerIncome.cs": (
        ("public bool CanMarkTerminal(", "public bool CanInstallTerminal(",
         "return coinId != 0u && nextRevision != 0u\n"
         "                && (records.TryGetValue(coinId, out record)\n"
         "                    ? record.State == CoinTerminalState.Grounded : !AtCapacity);"),
        ("public bool CanInstallTerminal(", "public bool InstallTerminal(",
         "if (!records.TryGetValue(coinId, out record)) return !AtCapacity;\n"
         "            if (record.State == CoinTerminalState.Grounded) return revision > record.Revision;\n"
         "            return record.State == state && (!record.AuthoritativeTerminal || record.Revision == revision);"),
    ),
}


def coin_grant_state(sources):
    sources = {name: text.replace("\r\n", "\n") for name, text in sources.items()}
    currency = sources.get("EtgMultiplayerCurrency.cs", "")
    host = currency.partition("private void GrantTeamIncome(")[2].partition("private void RecordAndSendClaimAnswer(")[0]
    apply = currency.partition("private void ApplyIncomeCommit(")[2].partition("private void HandleCoinGrant(")[0]
    matches = [marker in sources.get(name, "").partition(start)[2].partition(end)[0]
               for name, shapes in COIN_GRANT_SHAPES.items() for start, end, marker in shapes]
    state = "unrecognized"
    if ("private const int CoinGrantPacketSize = 61;" in currency
            and "private const int CoinLedgerPacketSize = 61;" in currency
            and "coinTerminals.MarkTerminal(commit.CoinId, CoinTerminalState.Collected, commit.CommitSeq);" in apply):
        state = "original_grant_terminal_revision_absent"
    elif (all(matches) and "private const int CoinGrantPacketSize = 65;" in currency
          and "private const int CoinLedgerPacketSize = 65;" in currency
          and "public const byte Revision = 124;" in sources.get("EtgMultiplayerProtocol.cs", "")
          and "public uint TerminalRevision;" in sources.get("EtgMultiplayerIncome.cs", "").partition(
              "public struct IncomeCommit")[2].partition("public sealed class")[0]
          and "incomeLedger.TryCommit(" in host and "IncomeApplicator.Apply(" in apply
          and host.index("CanMarkTerminal(") < host.index("incomeLedger.TryCommit(")
          and apply.index("CanInstallTerminal(") < apply.index("IncomeApplicator.Apply(")):
        state = "authoritative_grant_revision_admission_only"
    return {"ruleVersion": 1, "state": state, "verificationCeiling": "source_evidence",
            "scope": "Grant/ledger terminal revision and pre-wallet admission only; production cut/capacity relief, authenticated delivery, native flight/wallet lifecycle and full inventory remain open"}


COIN_ADOPT_SHAPES = (
    ("private void HandleCoinAnnounce(", "private bool PruneAnnounceKeys(",
     "SendWorldPacket(BuildCoinAdopt(token, existing.CoinId, existing.Revision), connection.handle);"),
    ("private void HandleCoinAnnounce(", "private bool PruneAnnounceKeys(",
     "existing.SourceEventId == clientSource && existing.Ordinal == clientOrdinal"),
    ("private bool PruneAnnounceKeys(", "private void HandleCoinAdopt(",
     "if (receipt.Floor == hostFloorCounter) continue;"),
    ("private void HandleCoinAdopt(", "private byte[] BuildCoinAnnounce(",
     "if (revision != 0u || announced.adoptedCoinId != 0u) return;"),
    ("private void HandleCoinAdopt(", "private byte[] BuildCoinAnnounce(",
     "announced.adoptedCoinId != coinId || announced.adoptedRevision != revision"),
    ("private void HandleCoinAdopt(", "private byte[] BuildCoinAnnounce(",
     "registeredId == coinId && coinTerminals.TryGet(coinId, out state, out groundedRevision)"),
    ("private void HandleCoinAdopt(", "private byte[] BuildCoinAnnounce(",
     'if (!terminal && !installed)\n            {\n                RequestIncomeBaseline("coin-adopt-pending");\n                return;\n            }'),
    ("private void HandleCoinAdopt(", "private byte[] BuildCoinAnnounce(",
     "else if (announced.pickup != null && installed && !terminal)\n            {\n                announced.pickup.PreventPickup = false;\n                ResetCoinPickupLatch(announced.pickup);\n            }"),
)


def coin_adopt_state(currency):
    currency = currency.replace("\r\n", "\n")
    host = currency.partition("private void HandleCoinAnnounce(")[2].partition("private bool PruneAnnounceKeys(")[0]
    client = currency.partition("private void HandleCoinAdopt(")[2].partition("private byte[] BuildCoinAnnounce(")[0]
    matches = [marker in currency.partition(start)[2].partition(end)[0] for start, end, marker in COIN_ADOPT_SHAPES]
    state = "unrecognized"
    if ("announcedCoins.Remove(token);" in client and "coinTerminals.MarkGrounded(coinId, revision);" in client
            and "coinTerminals.RevisionOf(existingCoinId)" in host):
        state = "original_adopt_destroys_before_replica_and_forgets_receipt"
    elif (all(matches) and "AnnounceReceipt receipt = new AnnounceReceipt" in host
          and "announcedByKey[key] = receipt;" in host and "PickupObject native =" in host
          and host.index("announcedByKey[key] = receipt;") < host.index("PickupObject native =")
          and client.index("if (!terminal && !installed)") < client.rindex("announcedCoins.Remove(token);")
          and "coinTerminals.MarkGrounded(" not in client):
        state = "immutable_floor_receipt_and_confirmed_handoff_only"
    return {"ruleVersion": 1, "state": state, "verificationCeiling": "source_evidence",
            "scope": "Floor-bound immutable announcement receipts and client replica/terminal handoff only; grants, production terminal relief, all-source authority, actual network/Unity and full inventory remain open"}


COIN_SNAPSHOT_SHAPES = {
    "EtgMultiplayerCoinBaselineTransfer.cs": (
        ("private void QueueCoinBaseline(", "private void TickCoinBaselineTransfers(",
         "snapshot = new CoinBaselineWire.Snapshot(payload, ++coinBaselineSequence, hostFloorCounter, frontier)"),
        ("private void TickCoinBaselineTransfers(", "private void HandleCoinBaselineChunk(",
         "TrySendTo(WrapRunPacket(delivery.snapshot.Packet(delivery.cursor)), peer.handle)"),
        ("private void TickCoinBaselineTransfers(", "private void HandleCoinBaselineChunk(",
         "if (result != SendResult.Sent && result != SendResult.BufferConsumed) continue;"),
        ("private void HandleCoinBaselineChunk(", "private void ResetCoinBaselineTransfers(",
         "if (result == CoinBaselineWire.Result.Ignored) return;"),
        ("private void HandleCoinBaselineChunk(", "private void ResetCoinBaselineTransfers(",
         "if (result != CoinBaselineWire.Result.Complete)"),
        ("private void HandleCoinBaselineChunk(", "private void ResetCoinBaselineTransfers(",
         "try { HandleCoinBaseline(payload); }\n            finally { coinSnapshotApplying = false; }"),
    ),
    "EtgMultiplayerCoinBaselineWire.cs": (
        ("internal static bool Validate(", "internal enum Result",
         "packet.Length == Header + Math.Min(Chunk, size - offset)"),
        ("internal Result Accept(", None,
         "if (sequence < newest || (sequence == newest && finished)) return Result.Ignored;"),
        ("internal Result Accept(", None,
         "for (int i = 0; i < 32; i++) valid &= actual[i] == digest[i];"),
        ("internal Result Accept(", None,
         "if (received != chunks.Length) return Result.Pending;"),
    ),
}


def coin_snapshot_state(sources):
    """Recognize the bounded snapshot path only, never certify network execution."""
    sources = {name: text.replace("\r\n", "\n") for name, text in sources.items()}
    currency = sources.get("EtgMultiplayerCurrency.cs", "")
    builder = currency.partition("private byte[] BuildCoinBaseline()")[2].partition(
        "private void SendIncomeBaseline(")[0]
    sender = currency.partition("private void SendIncomeBaseline(")[2].partition(
        "private void HandleCoinSpawn(")[0]
    apply = currency.partition("private bool ApplyLiveCoinBaseline(")[2].partition(
        "private byte[] BuildCoinBaseline()")[0]
    markers = []
    for name, shapes in COIN_SNAPSHOT_SHAPES.items():
        for start, end, marker in shapes:
            body = sources.get(name, "").partition(start)[2]
            if end:
                body = body.partition(end)[0]
            markers.append(marker in body)
    state = "unrecognized"
    if "terminals.RemoveRange(" in builder and "SendRunPacket(BuildCoinBaseline(), peer.handle);" in sender:
        state = "original_truncated_single_packet"
    elif (all(markers) and builder and "RemoveRange(" not in builder and "break;" not in builder
          and "QueueCoinBaseline(peer);" in sender
          and "if (coinSnapshotApplying && pair.Value.revision > coinSnapshotRevisionBoundary) continue;" in apply
          and "TickCoinBaselineTransfers(now);" in currency and "ResetCoinBaselineTransfers();" in currency
          and "if (IsClient) HandleCoinBaselineChunk(data);" in sources.get("EtgMultiplayerMod.cs", "")
          and "return CoinBaselineWire.Validate(data);" in sources.get("EtgMultiplayerMod.cs", "")
          and any("public const byte Revision = " + str(revision) + ";" in sources.get("EtgMultiplayerProtocol.cs", "")
                  for revision in (123, 124))):
        state = "bounded_complete_coin_snapshot_path_only"
    return {"ruleVersion": 1, "state": state, "verificationCeiling": "source_evidence",
            "scope": "Complete bounded coin snapshots, per-peer cursors, assembly digest and post-frontier prune only; production loss/timing, terminal capacity relief, grants/adopts, full inventory and native acceptance remain open"}


FLOOR_READINESS_SHAPES = (
    "return floor != null && floor.epoch == sessionEpoch && floor.generation == myFloor\n"
    "                && lastFollowedFloor == floor.generation && clientLoadingFloor == null\n"
    "                && NativeFloorReady(floor) && LocalLayoutHash() != 0u;",
    "if (lobbyGameplayBeginSeen && !lobbyGameplayBegun\n"
    "                    && ExplicitFloorRecoveryReady()\n"
    "                    && !clientHostResumeRequired && !clientRecoveryRequired)\n"
    "                {\n                    lobbyGameplayBegun = true;\n"
    "                    ReleaseLobbyLoadInput();",
    "if (!ExplicitFloorRecoveryReady())\n",
    "if (!hosting) return mySlot > 0 && sinceLastRx <= 2f\n"
    "                && !clientRecoveryRequired && !clientHostResumeRequired\n"
    "                && !pendingStartSeen && followLoadTimer < 0f && clientLoadingFloor == null\n"
    "                && ExplicitFloorRecoveryReady();",
)


def floor_readiness_state(floors, mod):
    """Shared client gate only; route inventory and native execution stay open."""
    floors, mod = (text.replace("\r\n", "\n") for text in (floors, mod))
    gate = floors.partition("private bool ExplicitFloorRecoveryReady()")[2].partition(
        "private void ReleaseNetworkRestartInput()")[0]
    lobby = floors.partition("private void TickLobbyLoadBarrier()")[2].partition(
        "private void AcceptLobbyGameplayBegin(")[0]
    tick = floors.partition("private void TickExplicitFloor(")[2].partition(
        "private void HandleFloorReady(")[0]
    recovery = mod.partition("private bool RecoveryBaselineReady(RecoveryBaseline baseline)")[2].partition(
        "private void TickRecoveryBarrier()")[0]
    state = "unrecognized"
    if all(marker in body for marker, body in zip(FLOOR_READINESS_SHAPES, (gate, lobby, tick, recovery))):
        state = "shared_client_readiness_gate_only"
    elif (FLOOR_READINESS_SHAPES[0] in gate and FLOOR_READINESS_SHAPES[2] in tick
          and FLOOR_READINESS_SHAPES[3] in recovery
          and "&& NativeFloorReady(currentFloorDescriptor) && lastFollowedFloor == 1" in lobby
          and "ExplicitFloorRecoveryReady" not in lobby):
        state = "original_client_begin_bypasses_full_readiness"
    return {"ruleVersion": 1, "state": state, "verificationCeiling": "source_evidence",
            "scope": "Client first-floor begin, floor-ready sender and recovery provider share namespace/waiter/native/layout readiness; route inventory, native loading, renderer and dual-end timing remain unverified"}


def build(out):
    inputs = json.loads((out / "inputs.json").read_text())
    if not all(r["matches"] for r in inputs["reuseAssemblyHashes"]):
        raise ValueError("Native export assembly identity is stale; regenerate into a new audit-owned export before review.")
    project = Path(inputs["project"])
    baseline = {r["path"]: r["sha256"] for r in inputs["files"]}
    db = connect(out)
    samples = json.loads((out / "sample-selection.json").read_text())
    anchors = {}

    def ev(key, relative, text):
        anchors[key] = anchor(project, baseline, relative, text)

    mod = "src/EtgMultiplayerMod.cs"
    states = implementation_states((project / mod).read_text(encoding="utf-8-sig"))
    intro_sources = {name: (project / "src" / name).read_text(encoding="utf-8-sig")
                     for name in ("EtgMultiplayerMimicIntro.cs", "EtgMultiplayerCannonbalrogEyes.cs",
                                  "EtgMultiplayerBeholsterCharge.cs", "EtgMultiplayerBeholsterChargeWire.cs")
                     if (project / "src" / name).exists()}
    intro_state = mimic_intro_state(intro_sources)
    states["mimicIntro"] = intro_state["state"]
    weapons = "src/EtgMultiplayerWeapons.cs"
    weapon_review = weapon_states((project / weapons).read_text(encoding="utf-8-sig"))
    states.update({"weapon_" + name: state for name, state in weapon_review["states"].items()})
    weapon_tick_review = weapon_tick_state({
        name: (project / "src" / name).read_text(encoding="utf-8-sig") for name in WEAPON_TICK_SHAPES})
    states["weaponTickPresentation"] = weapon_tick_review["state"]
    bandwidth_review = bandwidth_state({
        name: (project / "src" / name).read_text(encoding="utf-8-sig") for name in BANDWIDTH_SHAPES})
    states["transportBandwidth"] = bandwidth_review["state"]
    goop_allocation_review = goop_allocation_state(
        (project / "src/EtgMultiplayerGoop.cs").read_text(encoding="utf-8-sig"))
    states["goopAllocation"] = goop_allocation_review["state"]
    audio_capture_review = audio_capture_state({
        name: (project / "src" / name).read_text(encoding="utf-8-sig")
        for name in AUDIO_CAPTURE_SHAPES if (project / "src" / name).exists()})
    states["authoredAudioCapture"] = audio_capture_review["state"]
    audio_owner_review = audio_owner_state({
        name: (project / "src" / name).read_text(encoding="utf-8-sig")
        for name in AUDIO_CAPTURE_SHAPES if (project / "src" / name).exists()})
    states["authoredAudioEnemyOwner"] = audio_owner_review["state"]
    recovery_baseline_review = recovery_baseline_state(
        (project / "src/EtgMultiplayerCurrency.cs").read_text(encoding="utf-8-sig"))
    states["recoveryIncomePrerequisites"] = recovery_baseline_review["state"]
    recovery_durability_review = recovery_durability_state({
        name: (project / "src" / name).read_text(encoding="utf-8-sig") for name in RECOVERY_DURABILITY_SHAPES})
    states["recoveryIncomeDurability"] = recovery_durability_review["state"]
    recovery_coin_review = recovery_coin_state(
        (project / "src/EtgMultiplayerCurrency.cs").read_text(encoding="utf-8-sig"))
    states["recoveryLiveCoins"] = recovery_coin_review["state"]
    coin_identity_review = recovery_coin_identity_state(
        (project / "src/EtgMultiplayerCurrency.cs").read_text(encoding="utf-8-sig"))
    states["recoveryCoinIdentity"] = coin_identity_review["state"]
    floor_readiness_review = floor_readiness_state(
        (project / "src/EtgMultiplayerFloors.cs").read_text(encoding="utf-8-sig"),
        (project / mod).read_text(encoding="utf-8-sig"))
    states["floorClientReadiness"] = floor_readiness_review["state"]
    coin_terminal_review = coin_terminal_state(
        (project / "src/EtgMultiplayerCurrency.cs").read_text(encoding="utf-8-sig"),
        (project / "src/EtgMultiplayerIncome.cs").read_text(encoding="utf-8-sig"))
    states["recoveryCoinTerminal"] = coin_terminal_review["state"]
    coin_admission_review = coin_admission_state(
        (project / "src/EtgMultiplayerCurrency.cs").read_text(encoding="utf-8-sig"))
    states["recoveryCoinAdmission"] = coin_admission_review["state"]
    coin_order_review = coin_order_state(
        (project / "src/EtgMultiplayerCurrency.cs").read_text(encoding="utf-8-sig"))
    states["recoveryCoinOrder"] = coin_order_review["state"]
    coin_snapshot_review = coin_snapshot_state({
        name: (project / "src" / name).read_text(encoding="utf-8-sig")
        for name in (*COIN_SNAPSHOT_SHAPES, "EtgMultiplayerCurrency.cs",
                     "EtgMultiplayerMod.cs", "EtgMultiplayerProtocol.cs")
        if (project / "src" / name).exists()})
    states["recoveryCoinSnapshot"] = coin_snapshot_review["state"]
    coin_adopt_review = coin_adopt_state((project / "src/EtgMultiplayerCurrency.cs").read_text(encoding="utf-8-sig"))
    states["recoveryCoinAdopt"] = coin_adopt_review["state"]
    coin_grant_review = coin_grant_state({name: (project / "src" / name).read_text(encoding="utf-8-sig")
                                         for name in (*COIN_GRANT_SHAPES, "EtgMultiplayerProtocol.cs")})
    states["recoveryCoinGrant"] = coin_grant_review["state"]
    coin_capacity_review = coin_capacity_state(
        (project / "src/EtgMultiplayerCurrency.cs").read_text(encoding="utf-8-sig"),
        (project / "src/EtgMultiplayerIncome.cs").read_text(encoding="utf-8-sig"))
    states["recoveryCoinCapacity"] = coin_capacity_review["state"]
    if "unrecognized" in states.values():
        raise ValueError("Reviewed implementation shape changed; extend bounded review before promotion: " + canonical(states))
    recovery_fixed = states["recovery"] == "candidate_handled"
    clock_fixed = states["clock"] == "candidate_handled"
    display_fixed = states["enemyDisplay"] == "candidate_handled"
    session = "src/EtgMultiplayerSession.cs"
    goop = "src/EtgMultiplayerGoop.cs"
    for key, file, text in (
        ("body_apply", mod, "spr.SetSprite(collection, frame.spriteId);"),
        ("body_entry", mod, "private void ApplyEnemyBodyFrame("),
        ("enemy_decode", mod, "private void HandleEnemySnap("),
        ("enemy_capture", mod, "BroadcastEnemySnapshotChunk("),
        ("enemy_history", mod, "st.history.Add(s.x, s.y, arrivalTime, s.seq);" if clock_fixed else
         "st.history.Add(s.x, s.y, Time.unscaledTime, s.seq);"),
        ("enemy_freshness", mod, "st.lastPacket = arrivalTime;" if clock_fixed else "st.lastPacket = SampleArrivalTime();"),
        ("arrival", mod, "return Time.unscaledTime - (float)currentDatagramQueueDelay;"),
        ("interpolation", mod, "private static Vector3 InterpEntityHistory("),
        ("enemy_display", mod, "Vector3 target = InterpEnemyHistory(st, interval);" if display_fixed else
         "Vector3 target = InterpEntityHistory(st.history, st.prev, st.net, st.lastPacket, interval);"),
        ("enemy_display_age", mod, "state.history.TrySampleFromAge(Time.unscaledTime - state.lastPacket," if display_fixed else
         "private static Vector3 InterpEntityHistory("),
        ("pump", mod, "pendingDatagramQueueDelay ="),
        ("player_encode", mod, "byte[] inner = BuildPlayerStatePacket("),
        ("player_source_tick", mod, "playerStateSourceTick = (uint)(Time.unscaledTime * 1000f);"),
        ("pose_receive", session, "private void ApplyEnvelopedRemotePose("),
        ("pose_gate", session, "PoseAcceptResult accepted = player.poseGate.Ingest("),
        ("pose_history", session, "player.history.Add(position.x, position.y, renderTime, poseSeq);"),
        ("pose_remove", session, "if (ghosts.TryGetValue(slot, out ghost) && ghost != null) UnityEngine.Object.Destroy(ghost);"),
        ("pose_relay", session, "byte[] packet = WrapPoseForOrigin(forwarded, floor, binding);"),
        ("mimic_event", "decompiled/MimicAwakenBehavior.cs", 'if (frame.eventInfo == "fire")'),
        ("mimic_subscribe", "decompiled/MimicAwakenBehavior.cs", "Delegate.Combine"),
        ("mimic_shoot", "decompiled/MimicAwakenBehavior.cs", "ShootBulletScript();"),
        ("sprite_set", "decompiled/tk2dBaseSprite.cs", "public void SetSprite(tk2dSpriteCollectionData"),
        ("sprite_rebuild", "decompiled/tk2dBaseSprite.cs", "ForceBuild();"),
        ("beam_generation", "src/EtgMultiplayerMimicBeam.cs", "return ((ulong)id << 32) | sequence;"),
        ("beam_mesh", "src/EtgMultiplayerMimicBeam.cs", "sharedMesh"),
        ("beam_duplicate", "src/EtgMultiplayerMimicBeam.cs", "MatchesSlice"),
        ("material_unused", "src/EtgMultiplayerBashelliskDeathMaterials.cs", "private static bool SlotUnused("),
        ("material_null", "src/EtgMultiplayerBashelliskDeathMaterials.cs", "SlotUnused(platform, i)"),
        ("wall_rotation", "src/EtgMultiplayerDemonWallDeathVisual.cs", "sprite.transform.rotation = part.Rotation;"),
        ("wall_scale", "src/EtgMultiplayerDemonWallDeathVisual.cs", "sprite.transform.localScale = part.TransformScale;"),
        ("wall_perp", "src/EtgMultiplayerDemonWallDeathVisual.cs", "sprite.IsPerpendicular = part.Perpendicular;"),
        ("wall_resource", "src/EtgMultiplayerDemonWallDeathVisual.cs", '"DemonWall visual resource unavailable: "'),
        ("wall_dispose", "src/EtgMultiplayerDemonWallDeathVisual.cs", "public void Dispose()"),
        ("meduzi_spawn", "src/EtgMultiplayerMeduziMuzzle.cs", "SpawnVFX"),
        ("meduzi_finalizer", "src/EtgMultiplayerMeduziMuzzle.cs", "Finalizer("),
        ("eyes", "src/EtgMultiplayerCannonbalrogEyes.cs", '"eyeflash"'),
        ("smoke_particles", "src/EtgMultiplayerCannonbalrogSmokeSampler.cs", "GetParticles("),
        ("trail_sample", "src/EtgMultiplayerMineFlayerTrailCapture.cs", "private void SampleMineFlayerTrailCaptures("),
        ("trail_end", "src/EtgMultiplayerMineFlayerTrailCapture.cs", "private void EndMineFlayerTrailCapture("),
        ("statue_variant", "src/EtgMultiplayerStatueEye.cs", "StatueTrailWire.Variant"),
        ("goop_publish", goop, "private static bool GoopPublishAllowed("),
        ("goop_encode", goop, "GoopWire.BuildOps("),
        ("goop_receive", goop, "private void HandleGoopOps("),
        ("goop_apply", goop, "private bool ApplyGoopOp("),
        ("goop_expired", goop, "op.remainingTicks == GoopWire.MissingRemainingTicks"),
        ("goop_duplicate", goop, "if (IsGoopOpApplied(op.opId))"),
        ("goop_effect_probe", goop, "public static void GoopEffectPostfix("),
        ("native_goop_effect", "decompiled/DeadlyDeadlyGoopManager.cs", "public void DoTimelessGoopEffect("),
        ("npc_receive", "src/EtgMultiplayerNpcTradeNetwork.cs", "private void HandleNpcTradeRequest("),
        ("npc_command", "src/EtgMultiplayerNpcTradeNetwork.cs", "private NpcTrade ProcessNpcTradeCommand("),
        ("npc_queue", "src/EtgMultiplayerNpcTradeNetwork.cs", "private bool QueueNpcTradeMessage("),
        ("npc_admit", "src/EtgMultiplayerNpcTradeAdmission.cs", "partial void AdmitAuthorizedNpcAction("),
        ("npc_bind", "src/EtgMultiplayerNpcTradeAdmission.cs", "record.id = ticket.id; ticket.local = NpcTradeLocalPayment.Executing;"),
        ("floor_hook", "src/EtgMultiplayerFloors.cs", "LoadCustomLevelHook("),
        ("floor_describe", "src/EtgMultiplayerFloors.cs", "DescribeNativeDestination("),
        ("floor_tick", "src/EtgMultiplayerFloors.cs", "private void TickExplicitFloor("),
        ("floor_ready", "src/EtgMultiplayerFloors.cs", "private void HandleFloorReady("),
        ("recovery_tick", mod, "private void TickRecoveryBarrier("),
        ("recovery_guard", mod, "!RecoveryNamespaceMatches(recoveryReadiness.Current)" if recovery_fixed else
         "!recoveryReadiness.Current.SameNamespace(new RecoveryBaseline())"),
        ("recovery_guid", mod, "RecoveryBaseline baseline = recoveryReadiness.Current;" if recovery_fixed else
         "BaselineId = Guid.NewGuid()"),
        ("recovery_staging", "src/EtgMultiplayerRecoveryReadiness.cs", "public void BeginStaging("),
        ("recovery_namespace", "src/EtgMultiplayerRecoveryReadiness.cs", "public bool SameNamespace("),
        ("recovery_evaluate", "src/EtgMultiplayerRecoveryReadiness.cs", "public bool Evaluate("),
    ):
        ev(key, file, text)
    for name, state in weapon_review["states"].items():
        rule = WEAPON_SHAPES[name]
        for index, marker in enumerate(rule["new"] if state == "candidate_handled" else rule["old"]):
            ev("weapon_" + name + "_" + str(index), weapons, marker)
    if bandwidth_review["state"] == "candidate_handled":
        for file, markers in BANDWIDTH_SHAPES.items():
            for index, marker in enumerate(markers):
                ev("bandwidth_" + file + "_" + str(index), "src/" + file, marker)
    else:
        ev("bandwidth_aggregate", "src/EtgMultiplayerSteamSocketsTransport.cs", "BytesSent += count;")
    if weapon_tick_review["state"] == "candidate_handled":
        for file, markers in WEAPON_TICK_SHAPES.items():
            for index, marker in enumerate(markers):
                ev("weapon_tick_" + file + "_" + str(index), "src/" + file, marker.splitlines()[0])
    else:
        ev("weapon_tick_original", "src/EtgMultiplayerPlayerPresentation.cs",
           "private bool SetRemoteGunVisible(int slot, bool visible)")
    for index, marker in enumerate(GOOP_ALLOCATION_SHAPES if goop_allocation_review["state"] == "candidate_handled"
                                   else ("Action<float> addFloat",)):
        ev("goop_allocation_" + str(index), goop, marker)
    if audio_capture_review["state"] == "capture_only_transport_open":
        for file, markers in AUDIO_CAPTURE_SHAPES.items():
            for index, marker in enumerate(markers):
                ev("audio_capture_" + file + "_" + str(index), "src/" + file, marker)
    else:
        ev("audio_capture_original", mod, "InstallCannonbalrogEyeHooks(h);")
    if audio_owner_review["state"] == "roster_lease_only_transport_open":
        for file, markers in AUDIO_OWNER_SHAPES.items():
            for index, marker in enumerate(markers):
                ev("audio_owner_" + file + "_" + str(index), "src/" + file, marker.splitlines()[0])
    else:
        ev("audio_owner_original", mod, "public static void EnemyEnableHook(AIActor __instance)")
    for index, marker in enumerate(RECOVERY_BASELINE_SHAPES):
        if "wallet.AdoptBaseline(" in marker and "wallet.AdoptPendingBaseline(" in (
                project / "src/EtgMultiplayerCurrency.cs").read_text(encoding="utf-8-sig"):
            marker = marker.replace("wallet.AdoptBaseline(", "wallet.AdoptPendingBaseline(")
        if index == 7 and recovery_baseline_review["state"] == "original_partial_install_before_ready":
            continue
        ev("recovery_income_" + str(index), "src/EtgMultiplayerCurrency.cs", marker.splitlines()[0])
    for name, markers in RECOVERY_DURABILITY_SHAPES.items():
        for index, marker in enumerate(markers):
            if marker in (project / "src" / name).read_text(encoding="utf-8-sig"):
                ev("recovery_durable_" + name + "_" + str(index), "src/" + name, marker.splitlines()[0])
    for index, marker in enumerate(RECOVERY_COIN_SHAPES):
        if marker in (project / "src/EtgMultiplayerCurrency.cs").read_text(encoding="utf-8-sig"):
            ev("recovery_coin_" + str(index), "src/EtgMultiplayerCurrency.cs", marker.splitlines()[0])
    ev("coin_identity_receiver", "src/EtgMultiplayerCurrency.cs", "private void HandleCoinBaseline(byte[] packet)")
    ev("coin_identity_install", "src/EtgMultiplayerCurrency.cs",
       "InstallIncomeBaseline(commitSeq, cumulative, cutRevision, packet, offset, terminalCount,")
    if coin_identity_review["state"] == "coin_row_identity_preflight_only":
        for index, marker in enumerate(RECOVERY_COIN_IDENTITY_SHAPES):
            ev("coin_identity_" + str(index), "src/EtgMultiplayerCurrency.cs", marker.splitlines()[0])
    for index, marker in enumerate(FLOOR_READINESS_SHAPES):
        relative = mod if index == 3 else "src/EtgMultiplayerFloors.cs"
        if marker in (project / relative).read_text(encoding="utf-8-sig").replace("\r\n", "\n"):
            ev("floor_client_" + str(index), relative, marker.splitlines()[0])
    ev("floor_client_lobby", "src/EtgMultiplayerFloors.cs", "private void TickLobbyLoadBarrier()")
    for index, marker in enumerate(COIN_TERMINAL_SHAPES):
        relative = "src/EtgMultiplayerCurrency.cs" if index == 0 else "src/EtgMultiplayerIncome.cs"
        if marker in (project / relative).read_text(encoding="utf-8-sig").replace("\r\n", "\n"):
            ev("coin_terminal_" + str(index), relative, marker.splitlines()[0])
    ev("coin_terminal_install", "src/EtgMultiplayerCurrency.cs", "private void InstallBaselineCoinState(")
    if coin_admission_review["state"] == "live_ledger_admission_gate_only":
        for index, marker in enumerate(COIN_ADMISSION_SHAPES):
            ev("coin_admission_" + str(index), "src/EtgMultiplayerCurrency.cs", marker)
    else:
        ev("coin_admission_original", "src/EtgMultiplayerCurrency.cs",
           "coinTerminals.MarkGrounded(coinId, coin.revision);")
    ev("coin_order_spawn", "src/EtgMultiplayerCurrency.cs", "private void HandleCoinSpawn(byte[] packet)")
    ev("coin_order_remove", "src/EtgMultiplayerCurrency.cs", "private void HandleCoinRemove(byte[] packet)")
    ev("coin_snapshot_builder", "src/EtgMultiplayerCurrency.cs", "private byte[] BuildCoinBaseline()")
    ev("coin_adopt_handler", "src/EtgMultiplayerCurrency.cs", "private void HandleCoinAdopt(byte[] packet)")
    ev("coin_grant_handler", "src/EtgMultiplayerCurrency.cs", "private void HandleCoinGrant(byte[] packet)")
    ev("coin_capacity_install", "src/EtgMultiplayerCurrency.cs", "private void InstallBaselineCoinState(")
    if coin_capacity_review["state"] == "validated_coin_baseline_reclamation_only":
        for name, shapes in COIN_CAPACITY_SHAPES.items():
            for index, (start, end, marker) in enumerate(shapes):
                ev("coin_capacity_" + name + str(index), "src/" + name, marker)
    if coin_grant_review["state"] == "authoritative_grant_revision_admission_only":
        for name, shapes in COIN_GRANT_SHAPES.items():
            for index, (start, end, marker) in enumerate(shapes):
                ev("coin_grant_" + name + str(index), "src/" + name, marker)
    if coin_adopt_review["state"] == "immutable_floor_receipt_and_confirmed_handoff_only":
        for index, (start, end, marker) in enumerate(COIN_ADOPT_SHAPES):
            ev("coin_adopt_" + str(index), "src/EtgMultiplayerCurrency.cs", marker)
    if coin_snapshot_review["state"] == "bounded_complete_coin_snapshot_path_only":
        for name, shapes in COIN_SNAPSHOT_SHAPES.items():
            for index, (start, end, marker) in enumerate(shapes):
                ev("coin_snapshot_" + name + str(index), "src/" + name, marker)
    if coin_order_review["state"] == "incremental_spawn_remove_order_gate_only":
        for index, marker in enumerate(COIN_ORDER_SHAPES):
            ev("coin_order_" + str(index), "src/EtgMultiplayerCurrency.cs", marker)
        ev("coin_order_remove_cut", "src/EtgMultiplayerCurrency.cs",
           COIN_ORDER_SHAPES[0] + "\n            byte state;\n            uint groundedRevision;")
    else:
        ev("coin_order_original", "src/EtgMultiplayerCurrency.cs",
           "coinTerminals.MarkTerminal(coinId, CoinTerminalState.Expired, 0UL);")
    if intro_state["state"] == "candidate_handled":
        ev("mimic_intro_capture", "src/EtgMultiplayerMimicIntro.cs", "SampleBeholsterCharge(id, owner, true);")
        ev("mimic_intro_admit", "src/EtgMultiplayerMimicIntro.cs", "state.floor != hostFloorCounter")
        ev("mimic_intro_resource", "src/EtgMultiplayerMimicIntro.cs", 'prefab.name != "VFX_Mimic_Intro_Muzzleflash"')
        ev("mimic_intro_hook", "src/EtgMultiplayerCannonbalrogEyes.cs", 'if (name == "intro_shoot")')
        ev("mimic_intro_apply", "src/EtgMultiplayerBeholsterCharge.cs", "kind == BeholsterChargeWire.MimicIntro ? MimicIntroPool(view.actor)")
        ev("mimic_intro_wire", "src/EtgMultiplayerBeholsterChargeWire.cs", "&& sprite.Kind != MimicIntro")

    resource_nodes = {}
    adjacency = defaultdict(list)
    variants = []
    for identity, kind, text in db.execute(
        "SELECT id,kind,data FROM nodes WHERE kind IN ('resource_object','behavior_variant','animation_clip','animation_event') ORDER BY id"
    ):
        row = json.loads(text)
        resource_nodes[identity] = row
        if kind == "behavior_variant" and "MimicAwakenBehavior" in row.get("name", ""):
            variants.append(row)
    for src, dst, text in db.execute("SELECT src,dst,data FROM edges WHERE kind IN ('resource_reference','component_mount','component_owner')"):
        adjacency[src].append((dst, json.loads(text)))

    # Only animator/component links, not arbitrary resource reachability, establish an authored library path.
    longitudinal = []
    for variant in variants:
        queue = deque([(variant["owner"], [])])
        seen = set()
        libraries = []
        while queue:
            node_id, path = queue.popleft()
            if node_id in seen or len(path) > 5:
                continue
            seen.add(node_id)
            row = resource_nodes.get(node_id, {})
            cls = (row.get("script") or {}).get("class")
            if cls == "tk2dSpriteAnimation":
                libraries.append((node_id, path))
                continue
            for target, edge in sorted(adjacency[node_id], key=lambda x: x[1]["id"]):
                if not animator_edge_allowed(edge):
                    continue
                target_row = resource_nodes.get(target, {})
                target_class = (target_row.get("script") or {}).get("class")
                if target_row.get("unityType") == "GameObject" or target_class in (
                    "tk2dSpriteAnimator", "tk2dSpriteAnimation", "AIAnimator"
                ):
                    queue.append((target, path + [edge]))
        for lib, path in libraries:
            clips = [r for r in resource_nodes.values() if r.get("owner") == lib and r["kind"] == "animation_clip"]
            clip_ids = {r["id"] for r in clips}
            events = [r for r in resource_nodes.values() if r.get("owner") in clip_ids and r["kind"] == "animation_event"]
            longitudinal.append({"behavior": variant, "library": resource_nodes[lib],
                "resourcePath": path, "clips": clips, "events": events,
                "fireEvents": [r["id"] for r in events if r["event"].get("eventInfo") == "fire"],
                "bulletSelector": variant.get("value", {}).get("BulletScript", {}).get("scriptTypeName"),
                "nativeHandler": ["mimic_subscribe", "mimic_event", "mimic_shoot"],
                "modBoundary": ["enemy_capture", "enemy_decode", "body_entry", "body_apply"],
                "verdict": "Authored animator relation plus source event/SetSprite boundary; active clip, callback subscription and bullet selector must coincide at runtime.",
                "notProven": ["Every authored event executes", "A null bullet selector produces a shot", "All body-frame cosmetic events have a separate channel"]})
    write_json(out / "longitudinal.json", {"chains": longitudinal,
        "selection": "All authored MimicAwakenBehavior variants, typed mount/ChildAnimator/library references depth <= 5; VFX references excluded; no name-based object joins.",
        "emptyResultIsFailure": not bool(longitudinal)})
    if not longitudinal:
        raise ValueError("No real longitudinal resource path resolved")

    def sample(cls):
        if cls == "MimicAwakenBehavior":
            return longitudinal[0]["behavior"]
        return samples["byClass"][cls][0]["node"]

    specifications = [
        ("player-pose", "player_equipment", "PlayerController",
         "Local owned player presentation, weapon footer and body frame",
         {"native_trigger": ["player_source_tick"], "host_capture": ["player_encode"],
          "snapshot_or_event": ["player_encode"], "encode_channel": ["player_encode", "pose_relay"],
          "receive_route": ["pose_receive"], "validate_assemble": ["pose_gate"],
          "client_apply": ["pose_history"], "terminate_cleanup": ["pose_remove"]},
         "allow_local_owned_input_and_presentation_host_validates_identity",
         "Source-derived pose time is not a gameplay authority proof; item, synergy and companion effects remain separate candidates.",
         "Send three source samples into one receive frame; preserve their render intervals; reject stale binding; removing peer destroys ghost."),
        ("mimic-frame-event", "enemies_bosses", "MimicAwakenBehavior",
         "Configured awakening animation callback versus sprite-only body replay",
         {"native_trigger": ["mimic_subscribe", "mimic_event", "mimic_shoot"],
          "host_capture": ["enemy_capture"], "snapshot_or_event": ["enemy_capture"],
          "encode_channel": ["enemy_capture"], "receive_route": ["enemy_decode"],
          "client_apply": ["body_entry", "body_apply"], "visible_result": ["sprite_set"]},
         "host_gameplay_client_presentation",
         "SetSprite does not dispatch native animator callbacks; no general cosmetic-event coverage proof. A sampled variant has null bullet selector.",
         "Select an authored clip/event and active behavior; count host bullets and cosmetic events separately; client must not initialize BulletScriptSource."),
        ("goop-op", "combat_effects", "GoopDefinition",
         "Eternal Fire definition to journal replay and native effect authority boundary",
         {"native_trigger": ["native_goop_effect"], "host_capture": ["goop_publish"],
          "snapshot_or_event": ["goop_encode"], "encode_channel": ["goop_encode"],
          "receive_route": ["goop_receive"], "validate_assemble": ["goop_expired", "goop_duplicate"],
          "client_apply": ["goop_apply"], "terminate_cleanup": ["goop_expired"]},
         "host_gameplay_client_effect_execution_requires_global_guard_review",
         "Selected definition has damagesPlayers=0; do not generalize to harmful goop. Postfix publication gates do not prevent native mutation.",
         "Test harmless and harmful definitions, transform plus expiry, duplicate op and missing table; record health/effect/terrain changes by authority role."),
        ("wall-death-geometry", "presentation", "DemonWallController",
         "Detached death sprite geometry order and independent material resolution",
         {"client_apply": ["wall_rotation", "wall_scale", "wall_perp"],
          "validate_assemble": ["wall_resource"], "visible_result": ["sprite_rebuild"],
          "terminate_cleanup": ["wall_dispose"]},
         "allow_client_presentation",
         "Geometry-order source candidate exists; full resource resolution and native visual result remain unverified.",
         "Capture each native part's resource and transformed corners, validate resolution before apply, terminal twice, no residual mesh/material."),
        ("npc-gun-payment", "world_transactions", "GunberMuncherController",
         "Gun muncher reservation, authenticated command and nominated native payment",
         {"native_trigger": ["npc_admit"], "snapshot_or_event": ["npc_command"],
          "fragment_queue_retry": ["npc_queue"], "receive_route": ["npc_receive"],
          "validate_assemble": ["npc_command"], "client_apply": ["npc_bind"]},
         "host_reservation_nominated_participant_native_debit_not_pure_cosmetic",
         "Scope is gun muncher/witch; raw FSM action dispatch and all services/reward settlement are not established.",
         "Duplicate reservation/payment/result across disconnect; exact equipment removed once and reward minted once under authoritative immutable result."),
        ("floor-descriptor", "floors_routes", "GameManager",
         "Authored ordinary/custom destination list to native load hooks and readiness",
         {"native_trigger": ["floor_hook"], "host_capture": ["floor_describe"],
          "snapshot_or_event": ["floor_describe"], "receive_route": ["floor_ready"],
          "validate_assemble": ["floor_ready"], "client_apply": ["floor_tick"]},
         "host_destination_client_authorized_loading",
         "Authored secret/past destinations do not prove prerequisites, unique object or loading success.",
         "One ordinary, one custom and one past route with frozen prerequisites; stale epoch rejected, correct scene/index/layout and no client save substitution."),
        ("recovery-namespace", "session_lifecycle", "GameManager",
         "Recovery staging namespace, repeated Update and provider installation",
         {"native_trigger": ["recovery_tick"], "snapshot_or_event": ["recovery_guid"],
          "validate_assemble": ["recovery_guard", "recovery_namespace"],
          "client_apply": ["recovery_staging", "recovery_evaluate"]},
         "host_baseline_authority_client_installs_authorized_state",
         "Valid namespace differs from default baseline; repeated staging/new ID is a static risk, not proof of native lag or lost rewards.",
         "Offline freeze current gate and providers; two unchanged ticks, reconnect, floor change and reentry; count baseline IDs, installs and cancellations."),
        ("enemy-clock", "transport_timing", "MimicAwakenBehavior",
         "Enemy sampling, datagram queue, apply-clock history and display interpolation",
         {"host_capture": ["enemy_capture"], "snapshot_or_event": ["enemy_capture"],
          "encode_channel": ["enemy_capture"], "fragment_queue_retry": ["pump"],
          "receive_route": ["enemy_decode"], "client_apply": ["enemy_history", "enemy_freshness"],
          "visible_result": ["interpolation", "enemy_display", "enemy_display_age"]},
         "host_state_client_interpolation",
         "Queue-corrected freshness coexists with apply-clock history. Minimum-interval compensation exists; source cadence under backlog is unproven.",
         "Trace sourceTick/send/arrival/dequeue/apply/display on one monotonic clock; inject backlog and cross-channel saturation; compare pose and enemy paths."),
    ]
    reviews = []
    for name, category, cls, title, stages, strategy, gap, probe in specifications:
        if name == "recovery-namespace" and recovery_fixed:
            gap = "Namespace-guarded staging and stable descriptor reuse are present; actual provider lifecycle requires product regression, not source promotion."
        if name == "recovery-namespace":
            stages["validate_assemble"] += [key for key in anchors if key.startswith("coin_identity_")]
            stages["validate_assemble"] += ["recovery_income_" + str(i) for i in range(8)
                                           if "recovery_income_" + str(i) in anchors]
            stages["client_apply"] += ["recovery_income_" + str(i) for i in range(8, 15)]
            stages["client_apply"] += [key for key in anchors if key.startswith("recovery_durable_")]
            stages["client_apply"] += [key for key in anchors if key.startswith("recovery_coin_")]
            if recovery_baseline_review["state"] == "prerequisite_gate_only":
                gap += " Zero/fresh/restored income baselines now gate mutation on native prerequisites."
            else:
                gap += " Zero/restored income baselines bypass prerequisites; fresh nonzero baselines may reset the wallet before readiness."
            gap += " Scope is handshake/income/live-coins only; native coin installation, durable ACK and other recovery domains remain unverified."
            gap += (" Coin materialization now gates readiness and revokes a previously Ready install on failure."
                    if recovery_coin_review["state"] == "materialization_gates_readiness_only" else
                    " Coin creation misses can publish Ready and existing null replicas prevent later retry.")
            gap += (" Conflicting same-ID rows now reject the whole baseline before installation."
                    if coin_identity_review["state"] == "coin_row_identity_preflight_only" else
                    " Conflicting same-ID rows within one baseline can be silently skipped.")
            probe += " Defer zero/fresh/restored income with unavailable native prerequisites, retry once ready, then duplicate without recredit; independently test coin resource failure and durable ACK."
        if name == "enemy-clock" and clock_fixed:
            gap = "Enemy history and freshness use queue-corrected arrival; minimum interval and player renderTime remain independent. Native latency and stutter remain unmeasured."
            if display_fixed:
                gap += " Enemy display ages the compensated velocity from actual receiver age; fallback remains for incomplete or discontinuous history."
        subject = sample(cls)
        evidence_keys = sorted({key for values in stages.values() for key in values})
        row = {"id": "review:" + name, "subject": subject["id"], "name": title, "categories": [category],
            "inputVersion": subject.get("version") or subject.get("evidence", {}).get("version"),
            "resourceVariant": subject, "associationStatus": "partially_linked",
            "verificationLevel": "source_evidence", "authority": {"executionStrategy": strategy,
                "requiredPolicy": "host_gameplay_client_presentation", "risk": gap},
            "trigger": {"state": "source_and_authored_configuration", "evidenceKeys": stages.get("native_trigger", [])},
            "state": {"nature": "persistent_state_and_events_reviewed_separately",
                "condition": "Resource fields are static initial configuration; live instance/lease and side effects need probes."},
            "chain": {stage: {"status": "source_link_only" if stage in stages else "not_established",
                "evidenceKeys": stages.get(stage, []),
                "reason": "No dynamic promotion; per-stage anchors identify boundaries, not a branch-sensitive execution proof."}
                for stage in STAGES},
            "lifecycle": {condition: {"status": "source_cleanup_only" if condition == "terminate" and "terminate_cleanup" in stages
                         else "dynamic_or_contract_check_required", "testCase": name + ":" + condition} for condition in LIFECYCLE},
            "ownership": {"data": strategy, "resource": "native_authoring_and_explicit_replica_owner",
                          "cleanup": stages.get("terminate_cleanup", "not_established")},
            "visibleResult": "Source applies configured state; actual visible/native result unverified.",
            "sideEffects": gap, "gaps": [gap] + [stage for stage in STAGES if stage not in stages],
            "evidence": {key: anchors[key] for key in evidence_keys},
            "tests": [], "evidenceStrength": "human_review_of_current_source_and_resolved_resource",
            "risk": "authority_or_lifecycle_review", "counterexample": gap,
            "minimumValidation": {"scope": subject["id"], "probe": probe,
                "authorization": "plan_only_no_game_launch", "freeze": "source,DLL,installed,protocol,fixture,route must match"},
            "unresolved": {"subject": subject["id"], "query": "unresolved.jsonl by subject plus related native dynamic edges"},
            "reviewMethod": "Purposive high-authority/high-reuse sample, not random or exhaustive semantic proof."}
        row["sampleKind"] = "suspected_missing" if name == "mimic-frame-event" else "positive_partial_source_chain"
        reviews.append(row)
    nulls = [r for r in resource_nodes.values() if r["kind"] == "resource_object" and
             r.get("script") and r["script"]["status"] == "null"]
    if not nulls:
        raise ValueError("Frozen missing-script counterexample absent")
    unknown = json.loads(canonical(reviews[1]))
    unknown.update({"id": "review:null-script", "subject": nulls[0]["id"],
        "name": "Null script pointer, authored object exists but behavior class is not established",
        "resourceVariant": nulls[0], "inputVersion": nulls[0]["evidence"]["version"],
        "associationStatus": "unconfirmed", "verificationLevel": "unverified",
        "sampleKind": "indeterminate", "evidence": {"resource": nulls[0]["evidence"]},
        "chain": {s: {"status": "not_established", "reason": "Null script pointer; do not guess class from object name."} for s in STAGES},
        "gaps": ["No managed script class; null may be intentionally unused rather than damaged."],
        "minimumValidation": {"scope": nulls[0]["id"], "probe": "Inspect owning prefab load and live component retention with matching game version only after authorization.",
                              "authorization": "plan_only_no_game_launch"}})
    unknown["authority"]["executionStrategy"] = "unknown"
    unknown["categories"] = ["unclassified"]
    unknown["categoryBasis"] = "null_script_no_managed_class"
    unknown["state"] = {"nature": "unclassified_serialized_configuration",
                        "condition": "Only authored object presence is established; event/state semantics are unknown."}
    unknown["visibleResult"] = "Not established from a null script pointer."
    unknown["ownership"] = {"data": "unknown", "resource": "authored_object", "cleanup": "unknown"}
    unknown["evidenceStrength"] = "resolved_object_null_script"
    unknown["trigger"] = {"state": "unresolved_null_script"}
    unknown["sideEffects"] = "Cannot infer authority or gameplay from absent script type."
    unknown["counterexample"] = "Null script pointers can be intentional dormant configuration."
    reviews.append(unknown)

    findings = []

    def finding(identity, seed, status, title, keys, risk, condition, probe, counterexample):
        findings.append({"id": identity, "regressionSeed": seed, "seedStatus": status, "title": title,
            "verificationLevel": "source_evidence", "evidence": {k: anchors[k] for k in keys},
            "associationStatus": "partially_linked", "executionStrategy": "preserve_host_authority",
            "risk": risk, "condition": condition, "counterexample": counterexample,
            "minimumValidation": probe, "notNativeAcceptance": True,
            "scope": "Current frozen source only; historical raw runs have independent identities."})

    finding("F01-animation-authority", 1, "conditional", "Animator events mix cosmetic and gameplay effects",
        ["mimic_event", "mimic_subscribe", "mimic_shoot", "body_apply", "sprite_set"],
        "high", "Active callback plus fire event and nonempty script selector; no universal callback replay.",
        specifications[1][-1], "Null selector in a real configured variant does not prove that variant fires.")
    finding("F10-mimic-intro-vfx", 10, intro_state["state"], "Three authored Mimic intro VFX variants have a controlled channel",
        (["mimic_intro_capture", "mimic_intro_admit", "mimic_intro_resource", "mimic_intro_hook",
          "mimic_intro_apply", "mimic_intro_wire"] if intro_state["state"] == "candidate_handled" else ["body_apply"]),
        "medium" if intro_state["state"] == "candidate_handled" else "high",
        intro_state["scope"],
        "Run capture/codec/replay/draw/terminal, ten fault cases per owner GUID, high-risk multi-sprite rejection, and incompatible revisions.",
        "Body SetSprite alone drops intro VFX. This candidate does not close audio or red/black/rat/wall/pedestal effects.")
    for index, (name, state) in enumerate(weapon_review["states"].items(), 11):
        finding("F%02d-weapon-%s" % (index, name), index, state, "Weapon common path: " + name,
            [key for key in anchors if key.startswith("weapon_" + name + "_")],
            "medium" if state == "candidate_handled" else "high", weapon_review["scope"],
            "Execute frozen sender/descriptor/footer/catalog/draw/dispose regressions, including conflicts, namespace transitions, native construction errors and resource exceptions.",
            "Common-path source recognition and boundary-container regressions cannot close individual visible gun or item behavior.")
    finding("F15-transport-bandwidth", 15, bandwidth_review["state"], "Transport traffic attribution",
        [key for key in anchors if key.startswith("bandwidth_")],
        "medium", bandwidth_review["scope"],
        "Execute actual TrySend/Receive plus offset envelopes, malformed/unknown, SDK failures, stale owners, cached diagnostics and partition sums.",
        "Counter visibility alone neither measures UDP bandwidth nor authorizes batching, compression, baseline deltas or a protocol revision.")
    finding("F16-weapon-presentation-gate", 16, weapon_tick_review["state"], "Weapon draw-to-presentation visibility gate",
        [key for key in anchors if key.startswith("weapon_tick_")],
        "medium" if weapon_tick_review["state"] == "candidate_handled" else "high", weapon_tick_review["scope"],
        "Execute actual TickPresentation/ApplyPresentation after sprite, placement and construction failures; revoke each namespace/body/owner lease; exercise expiry, hysteresis, downed and recovery.",
        "A successful draw alone does not prevent a later visibility setter from resurrecting a failed or revoked weapon.")
    finding("F17-goop-fingerprint-allocation", 17, goop_allocation_review["state"], "Goop content fingerprint allocation",
        [key for key in anchors if key.startswith("goop_allocation_")], "medium",
        goop_allocation_review["scope"],
        "Measure actual hash, registration and resolved lookup paths; compare original/candidate content hashes and table bytes, including cycles, 64-node capacity, signed zero and NaN payloads.",
        "Managed allocation improvement is not native CPU acceptance; preserve mutable-content revalidation, capacity rejection and unknown-effect refusal.")
    finding("F18-authored-audio-capture", 18, audio_capture_review["state"], "Authored audio capture, transport still open",
        [key for key in anchors if key.startswith("audio_capture_")], "high", audio_capture_review["scope"],
        "Execute real Harmony installation/transpiler and native boundary calls; verify three exact native IL signatures, return values, exception propagation, namespace reentry, capacity and cleanup.",
        "A lossy observation ring is not a reliable event outbox, active playback baseline, owner lease or proof of any item being synchronized.")
    finding("F19-authored-audio-enemy-owner", 19, audio_owner_review["state"], "Authored audio enemy roster lease",
        [key for key in anchors if key.startswith("audio_owner_")], "high", audio_owner_review["scope"],
        "Execute all three native-site wrappers and actual EnemyEnableHook; revoke roster/actor/source/lease during native PostEvent and after retention; preserve unmapped sources as pending.",
        "A current roster lease is not proof of native playing-instance continuity, custom emitter mapping, reliable delivery or any individual animation audio item being synchronized.")
    finding("F20-recovery-income-prerequisites", 20, recovery_baseline_review["state"], "Income baseline prerequisite ordering",
        [key for key in anchors if key.startswith("recovery_income_")], "high", recovery_baseline_review["scope"],
        "Execute actual installer for zero/fresh/restored baselines across ten absent/loading prerequisites, retry and duplicate; verify old watermark/balance and no coin apply or ACK while blocked.",
        "Restored-wallet no-recredit and stale/conflicting ACK exceptions remain; fixture coin-apply and native containers do not prove native resources, persistence or unregistered recovery domains.")
    finding("F21-recovery-income-durability", 21, recovery_durability_review["state"], "Income baseline durable ACK ordering",
        [key for key in anchors if key.startswith("recovery_durable_")], "high", recovery_durability_review["scope"],
        "Execute actual baseline installer and journal queue for zero/fresh/restored/same-branch, write failure/backoff/retry, duplicate and newest-watermark coalescing.",
          "Snapshot AdoptBaseline retains its original semantics; native file flush/crash consistency and player-save coupling require isolated runtime probes.")
    finding("F22-recovery-live-coins", 22, recovery_coin_review["state"], "Live coin baseline completion and retry",
        [key for key in anchors if key.startswith("recovery_coin_")], "high", recovery_coin_review["scope"],
        "Execute actual installer/coin creation/registry for missing assets, null spawn, missing component, partial success, destroyed replicas, terminal dominance and Ready revocation.",
        "Empty, other-floor and collecting-phase entries are explicit exceptions; actual Unity pooling, collision and visual fidelity require isolated native probes.")
    finding("F23-recovery-coin-identity", 23, coin_identity_review["state"], "Live coin baseline row identity",
        [key for key in anchors if key.startswith("coin_identity_")], "high", coin_identity_review["scope"],
        "Execute actual receiver for conflicting resource/amount/position/revision/source/ordinal/floor in fresh and Ready states; verify no partial mutation, throttled request and valid retry.",
        "Identical duplicates and reserved padding are accepted; distinct IDs remain distinct. Packet revision ordering, terminal cut rollover and native saturation are not covered by row identity.")
    finding("F24-floor-client-readiness", 24, floor_readiness_review["state"], "Client first-floor readiness",
        [key for key in anchors if key.startswith("floor_client_")], "high", floor_readiness_review["scope"],
        "Execute actual client barrier and floor tick for early/lost/duplicate begin, missing layout, active waiter, stale namespace, native input owner, recovery, new-run reset and bounded timeout.",
        "Transport authentication and native services are separate boundaries; source gate presence cannot prove all floor routes or isolated dual-end acceptance.")
    finding("F25-recovery-coin-terminal", 25, coin_terminal_review["state"], "Authoritative coin terminal revision",
        [key for key in anchors if key.startswith("coin_terminal_")], "high", coin_terminal_review["scope"],
        "Execute actual baseline receiver/materialization for fresh and provisional terminals, late live rows, exact cut, immutable imports, capacity refusal, invalid state, zero and maximum revision.",
        "Live baseline members below cut remain live; ledger exhaustion refusal alone does not prove all caller recovery paths. Native pooling and all cross-channel cut order remain open.")
    finding("F26-recovery-coin-admission", 26, coin_admission_review["state"], "Live coin ledger admission",
        [key for key in anchors if key.startswith("coin_admission_")], "high", coin_admission_review["scope"],
        "Execute actual receiver with full ledger in fresh and Ready states, absent/retained/destroyed/unmaterialized copies, partial batch, duplicate retry and explicit capacity relief.",
        "Known grounded members, terminal winners and foreign-floor rows need no new slot. Fixture capacity relief does not prove production cut scheduling; native pooling and delivery remain separate boundaries.")
    finding("F27-recovery-coin-order", 27, coin_order_review["state"], "Incremental coin revision ordering",
        [key for key in anchors if key.startswith("coin_order_")], "high", coin_order_review["scope"],
        "Execute actual spawn/remove/baseline handlers with removed-before-spawn, compacted cuts, exact/conflicting duplicates, full-ledger refusal, Ready cancellation, explicit repair and maximum revision.",
        "Explicit baseline survivors below cut are not incremental spawns. Transport envelope, grants, adopts, production cut advance and native lifecycle remain separate obligations.")
    finding("F28-recovery-coin-snapshot", 28, coin_snapshot_review["state"], "Bounded complete coin snapshots",
        [key for key in anchors if key.startswith("coin_snapshot_")], "high", coin_snapshot_review["scope"],
        "Execute full-capacity builder, enveloped per-peer cursors, reverse/duplicate/conflicting assembly, digest, namespace rollover and installed replica paths.",
        "A raw logical snapshot is not a datagram. UDP loss and real Steam backpressure require isolated acceptance; no full mechanism closure.")
    finding("F29-recovery-coin-adopt", 29, coin_adopt_review["state"], "Immutable announcement handoff",
        [key for key in anchors if key.startswith("coin_adopt_")], "high", coin_adopt_review["scope"],
        "Execute actual Announce/Adopt/Spawn/baseline/Finish handlers with reversed delivery, terminal retry, conflicting token content, missing replica, registered-native exception and bounded receipt retention.",
        "A retry receipt is not a second mint. Terminal deletion does not retire a current-floor request identity. Unity pooling, actual delivery and capacity-relief policy still need independent acceptance.")
    finding("F30-recovery-coin-grant", 30, coin_grant_review["state"], "Authoritative grant terminal revision",
        [key for key in anchors if key.startswith("coin_grant_")], "high", coin_grant_review["scope"],
        "Execute host terminal admission before mint, both packet builders/receivers, wallet and terminal import, exact duplicate flight suppression, refused Ready/pending states, full ledger and revision exhaustion.",
        "Pure watermark commits carry no terminal. Covered cuts must not recreate terminal objects. Wire revision 124 is incompatible with 123; host cut production and actual network/Unity acceptance remain separate.")
    finding("F31-recovery-coin-capacity", 31, coin_capacity_review["state"], "Validated coin baseline reclamation",
        [key for key in anchors if key.startswith("coin_capacity_")], "high", coin_capacity_review["scope"],
        "Execute full-ledger terminal/live replacement, cut/frontier exceptions, duplicate terminal conflicts, maximum cut, lost snapshot and native allocation retry through actual chunk receiver and wallet.",
        "Receiver reclamation does not create host cuts. A complete frontier alone cannot retire absent grounded records; late incremental packets still require a proven cut. No full recovery or inventory closure.")
    finding("F02-beam-generations", 2, "candidate_handled", "Overlapping mimic beam fragment generations exist",
        ["beam_generation", "beam_duplicate", "beam_mesh"], "medium",
        "Current key contains enemy id and sequence, not one pending generation per enemy.",
        "Reorder/interleave two generations, drop tail, conflict duplicate, sequence wrap; measure newest complete mesh age and visible continuity.",
        "Continued sends or static generation fix alone cannot prove uninterrupted native display; Beholster has a separate native path.")
    finding("F03-material-empty-slot", 3, "candidate_handled", "Unused null material slots are explicitly conditional",
        ["material_unused", "material_null"], "medium",
        "Both null slots only allowed when no spriteDefinition references the slot.",
        "Unused-null succeeds; referenced-null rejects; cloned/override/shared materials retain correct lease through detached death children.",
        "Do not equate a harmless unused slot with missing used material; no runtime acceptance.")
    finding("F04-wall-order", 4, "candidate_handled", "Rotation and scale precede perpendicular mesh rebuild",
        ["wall_rotation", "wall_scale", "wall_perp", "sprite_rebuild", "wall_resource"], "medium",
        "Setter rebuild reads transform; separate resource-resolution exception remains a distinct gate.",
        "Compare transformed corners after each apply and resolve every part; keep the failed full mutation artifact separate from baseline success.",
        "Order correction cannot close DemonWall captured resource not represented or unavailable-resource failures.")
    finding("F05-attached-effects", 5, "conditional", "Muzzle, eyes, smoke, trail and statue variants are separate mechanisms",
        ["meduzi_spawn", "meduzi_finalizer", "eyes", "smoke_particles", "trail_sample", "trail_end", "statue_variant"],
        "high", "Specific capture paths exist; smoke samples full particles, statue uses a distinct wire variant.",
        "Track actual instance/lease, native post-update sample and terminal; compare smoke positions externally displaced with same seed/age.",
        "Body animation and intro eye VFX are not proof of combat trail/eye or particle position coverage.")
    finding("F06-gameplay-transaction", 6, "unconfirmed", "Publication guards are not complete authority proof",
        ["goop_publish", "goop_effect_probe", "native_goop_effect", "goop_apply", "npc_receive", "npc_command", "npc_bind"],
        "high", "Global health/effect guards and nominated payment/result transaction must be reviewed together.",
        specifications[2][-1] + " " + specifications[4][-1],
        "Eternal Fire sample has damagesPlayers=0; host-authenticated reservation is present, so neither is a proven duplicate-damage/debit bug.")
    finding("F07-recovery-reentry", 7, "candidate_handled" if recovery_fixed else "still_present_static_risk",
        "Recovery tick uses bound namespace and one staging transition" if recovery_fixed else
        "Recovery tick compares live namespace with default baseline",
        ["recovery_tick", "recovery_guard", "recovery_guid", "recovery_namespace", "recovery_staging", "recovery_evaluate"],
        "high", "Only LoadingFloor stages the current descriptor; namespace guard includes binding and epoch." if recovery_fixed else
        "A valid non-default namespace satisfies the restaging disjunct on each eligible tick.",
        specifications[6][-1], "Provider registration deduplicates domains; repeated staging does not alone establish repeated gameplay effects.")
    finding("F08-clock-budget", 8, "candidate_handled" if clock_fixed else "conditional",
        "Enemy arrival history is separate from player render clock" if clock_fixed else
        "Enemy apply clock differs from queue-corrected freshness and player render clock",
        ["enemy_history", "enemy_freshness", "arrival", "pump", "pose_gate", "pose_history", "interpolation",
         "enemy_display", "enemy_display_age"],
        "high", "Enemy history and freshness share arrivalTime; apply diagnostic and player renderTime stay separate. Enemy wire has no source tick." if clock_fixed else
        "Backlogged enemy samples enter history at current frame time; interval compensation does not demonstrate actual source spacing.",
        specifications[7][-1], "Player active envelope path already uses renderTime; the rejected bare-pose fallback is not its active history.")
    finding("F09-performance-evidence", 9, "unconfirmed", "Native stutter causality remains unmeasured",
        ["pump", "beam_mesh", "smoke_particles", "interpolation"], "high",
        "Static allocations/rebuilds/queue work indicate probe sites, not a measured GC pause or native cause.",
        "Frozen dual endpoints and route: per-stage timings, allocation bytes, queue age, expired/drop reasons, mesh upload count and frame-time percentiles; same-frame correlation is not causation.",
        "A prior failed combat run cannot compare performance against later unbuilt source; deltaTime is not this Update work duration.")
    write_rows(out / "reviewed-coverage.jsonl", reviews)
    write_rows(out / "findings.jsonl", findings)
    write_json(out / "review-evidence.json", {"anchors": anchors, "implementationStates": states, "sourceFreeze": sorted(
        {r["sha256"] for r in anchors.values()}), "categoriesReviewed": list(CATEGORIES),
        "reviewCount": len(reviews), "findings": len(findings), "longitudinalPaths": len(longitudinal),
        "verificationCeiling": "source_evidence", "runtimeExecuted": False})
    sites = review_sites(anchors)
    reviewed_edges = []
    stage_types = dict(zip(STAGES, ("trigger", "capture", "snapshot", "encode", "queue_retry", "route",
                                   "validate_assemble", "apply", "present", "cleanup")))
    for review in reviews:
        for stage, data in review["chain"].items():
            for key in data.get("evidenceKeys", []):
                reviewed_edges.append({"from": review["subject"], "to": sites[key]["id"],
                    "kind": stage_types[stage], "confidence": "reviewed_conditional_boundary_not_runtime_call",
                    "evidence": {"review": review["id"], "anchorAlias": key, "source": anchors[key],
                                 "resource": review["resourceVariant"].get("evidence"),
                                 "condition": review["gaps"][0]}})
    write_rows(out / "review-inventory.jsonl", sorted(
        {site["id"]: site for site in sites.values()}.values(), key=lambda r: r["id"]))
    write_rows(out / "review-relations.jsonl", sorted(reviewed_edges, key=canonical))
    db.close()
    print(canonical({"reviews": len(reviews), "findings": len(findings), "anchors": len(anchors),
                     "longitudinalPaths": len(longitudinal)}))


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--out", type=Path, required=True)
    build(parser.parse_args().out.resolve())
