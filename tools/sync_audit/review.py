"""Version-checked, explicitly bounded human reviews over structured audit data."""
import argparse
from collections import Counter, defaultdict, deque
import json
from pathlib import Path
import re

from audit import canonical, digest, stable_id, write_json, write_rows
from coverage import CATEGORIES, LIFECYCLE, STAGES
from graph import connect


def animator_edge_allowed(edge):
    return edge["kind"] in ("component_owner", "component_mount") or (
        edge["kind"] == "resource_reference" and edge.get("evidence", {}).get("property") in
        ("$.library", "$.ChildAnimator"))


# Logical text is for shape checks only. Physical evidence keeps the actual
# fragment's baseline hash and line coordinates; unrelated prefixed files
# such as GoopWire and Currency helpers are not part of these partials.
REVIEW_PARTS = {
    "src/EtgMultiplayerWeapons.cs": (
        "WeaponDescriptorWire", "WeaponRemoteOperation", "WeaponRemoteVisual",
        "WeaponNativeVfx", "WeaponReloadScene", "WeaponLifeOrb"),
    "src/EtgMultiplayerGoop.cs": (
        "GoopDefinitionsSync", "GoopCaptureHooks", "GoopLiveJournal",
        "GoopReplayApply", "GoopRecovery"),
    "src/EtgMultiplayerCurrency.cs": (
        "CurrencyClaims", "CurrencyWorldView", "CurrencyAnnounceRuntime",
        "CurrencyBaseline", "CurrencyDurability", "CurrencyPacketAdapters"),
}


def review_parts(project, baseline, relative):
    paths = [project / relative]
    siblings = [project / "src" / ("EtgMultiplayer" + part + ".cs")
                for part in REVIEW_PARTS.get(relative, ())]
    if any(path.exists() or str(path) in baseline for path in siblings):
        paths.extend(siblings)
    for path in paths:
        if not path.is_file() or path.is_symlink() or digest(path) != baseline.get(str(path)):
            raise ValueError("Review input changed or absent from baseline: " + str(path))
        yield path, path.read_text(encoding="utf-8-sig")


def review_source(project, baseline, relative):
    if relative not in REVIEW_PARTS:
        return (project / relative).read_text(encoding="utf-8-sig")
    return "\n".join(source for _, source in review_parts(project, baseline, relative))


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
    width = text.count("\n") + 1
    first = text.split("\n", 1)[0]
    found = [i + 1 for i, line in enumerate(lines) if first in line
             and text in "\n".join(lines[i:i + width])]
    if not found:
        if relative in REVIEW_PARTS:
            for part, source in review_parts(project, baseline, relative):
                if part != path and text in source:
                    return anchor(project, baseline, part.relative_to(project).as_posix(), text)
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
                "kind == BeholsterChargeWire.MimicIntro ? MimicIntroPool(view.actor)"),
            "EtgMultiplayerBeholsterChargeWire.cs": ("MimicIntro = 6", "&& sprite.Kind != MimicIntro"),
        }
        state = "candidate_handled" if all(marker in sources.get(name, "") for name, parts in markers.items()
                                          for marker in parts) else "unrecognized"
        if not ("TrackMimicIntroOwners();" in visual or ("TrackChargeCandidates();" in visual
                and "TrackMimicIntroOwner(id, actor);" in capture)):
            state = "unrecognized"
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
        "AuthoredAudioEnemyOwnerCurrent(copy[i].owner, copy[i].source, copy[i].site)",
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


AUDIO_EMITTER_SHAPES = {
    "EtgMultiplayerAuthoredAudioCapture.cs": (
        ("public static uint PostAuthoredAudio(", "private static AuthoredAudioEmitterOwner CaptureAuthoredAudioEmitterOwner(",
         "AuthoredAudioEmitterOwner emitterOwner = owner.state == null ? default(AuthoredAudioEmitterOwner)\n"
         "                : CaptureAuthoredAudioEmitterOwner(emitter);"),
        ("private static AuthoredAudioEmitterOwner CaptureAuthoredAudioEmitterOwner(", "private static bool AuthoredAudioEmitterOwnerCurrent(",
         "if (emitter == null || !emitter.activeInHierarchy) return default(AuthoredAudioEmitterOwner);"),
        ("private static AuthoredAudioEmitterOwner CaptureAuthoredAudioEmitterOwner(", "private static bool AuthoredAudioEmitterOwnerCurrent(",
         "if (tracker == null) tracker = emitter.AddComponent<AuthoredAudioEmitterLease>();"),
        ("private static AuthoredAudioEmitterOwner CaptureAuthoredAudioEmitterOwner(", "private static bool AuthoredAudioEmitterOwnerCurrent(",
         "object lease = tracker == null ? null : tracker.CurrentLease;"),
        ("private static AuthoredAudioEmitterOwner CaptureAuthoredAudioEmitterOwner(", "private static bool AuthoredAudioEmitterOwnerCurrent(",
         "catch (Exception) { return default(AuthoredAudioEmitterOwner); }"),
        ("private static bool AuthoredAudioEmitterOwnerCurrent(", "private static AIActor AuthoredAudioSourceActor(",
         "emitter != null && owner.tracker != null && owner.lease != null"),
        ("private static bool AuthoredAudioEmitterOwnerCurrent(", "private static AIActor AuthoredAudioSourceActor(",
         "object.ReferenceEquals(owner.emitter, emitter)"),
        ("private static bool AuthoredAudioEmitterOwnerCurrent(", "private static AIActor AuthoredAudioSourceActor(",
         "object.ReferenceEquals(owner.tracker.gameObject, emitter)"),
        ("private static bool AuthoredAudioEmitterOwnerCurrent(", "private static AIActor AuthoredAudioSourceActor(",
         "object.ReferenceEquals(owner.tracker.CurrentLease, owner.lease)"),
        ("private void ObserveAuthoredAudio(", "private AuthoredAudioObservation[] CopyAuthoredAudioObservations(",
         "(emitterOwner.lease != null && !AuthoredAudioEmitterOwnerCurrent(emitterOwner, emitter))"),
        ("private void ObserveAuthoredAudio(", "private AuthoredAudioObservation[] CopyAuthoredAudioObservations(",
         "emitterOwner = emitterOwner"),
        ("private AuthoredAudioObservation[] CopyAuthoredAudioEnemyObservations(", "private void ClearAuthoredAudioCapture(",
         "AuthoredAudioEmitterOwnerCurrent(copy[i].emitterOwner, copy[i].emitter)"),
    ),
    "EtgMultiplayerAuthoredAudioEmitterLease.cs": (
        ("internal object CurrentLease", "private void OnEnable(", "isActiveAndEnabled ? lease : null"),
        ("private void OnEnable()", "private void OnDisable()", "lease = new object();"),
        ("private void OnDisable()", "private void OnDestroy()", "lease = new object();"),
        ("private void OnDestroy()", "private void OnTransformParentChanged()", "lease = new object();"),
        ("private void OnTransformParentChanged()", "\n    }", "lease = new object();"),
    ),
}


def audio_emitter_state(sources):
    sources = {name: text.replace("\r\n", "\n") for name, text in sources.items()}
    owner = audio_owner_state(sources)["state"]
    capture = sources.get("EtgMultiplayerAuthoredAudioCapture.cs", "")
    state = "unrecognized"
    if (owner == "roster_lease_only_transport_open"
            and "AuthoredAudioEmitterOwner" not in capture
            and not sources.get("EtgMultiplayerAuthoredAudioEmitterLease.cs")):
        state = "original_roster_without_emitter_lease"
    elif owner == "roster_lease_only_transport_open" and all(
            marker in sources.get(name, "").partition(start)[2].partition(end)[0]
            for name, shapes in AUDIO_EMITTER_SHAPES.items() for start, end, marker in shapes):
        post = capture.partition("public static uint PostAuthoredAudio(")[2].partition(
            "private static AuthoredAudioEmitterOwner CaptureAuthoredAudioEmitterOwner(")[0]
        if (post.index("CaptureAuthoredAudioEmitterOwner(emitter)")
                < post.index("uint playingId = AkSoundEngine.PostEvent(eventName, emitter);")
                < post.index("origin.plugin.ObserveAuthoredAudio(")):
            state = "emitter_lifetime_lease_only_transport_open"
    return {"ruleVersion": 1, "state": state, "verificationCeiling": "source_evidence",
            "scope": "Exact emitter component and lifetime token frozen before native PostEvent and checked on return and retained-copy admission; enable/disable/destroy/reparent revoke history. Native playback instance, remote emitter mapping, reliable transport and recovery remain open."}


AUDIO_QUARANTINE_SHAPES = (
    ("public static uint PostAuthoredAudio(", "private static bool IsQuarantinedAuthoredAudioSource(",
     "if (plugin != null && plugin.IsClient && IsQuarantinedAuthoredAudioSource(source))\n                return 0;"),
    ("private static bool IsQuarantinedAuthoredAudioSource(", "private static AuthoredAudioEmitterOwner CaptureAuthoredAudioEmitterOwner(",
     "Component component = source as Component;"),
    ("private static bool IsQuarantinedAuthoredAudioSource(", "private static AuthoredAudioEmitterOwner CaptureAuthoredAudioEmitterOwner(",
     "if (component == null) return false;"),
    ("private static bool IsQuarantinedAuthoredAudioSource(", "private static AuthoredAudioEmitterOwner CaptureAuthoredAudioEmitterOwner(",
     "for (Transform owner = component.transform; owner != null; owner = owner.parent)"),
    ("private static bool IsQuarantinedAuthoredAudioSource(", "private static AuthoredAudioEmitterOwner CaptureAuthoredAudioEmitterOwner(",
     "if (owner.GetComponent<NativeEnemyQuarantine>() != null) return true;"),
    ("private static bool IsQuarantinedAuthoredAudioSource(", "private static AuthoredAudioEmitterOwner CaptureAuthoredAudioEmitterOwner(",
     "return false;"),
)


def audio_quarantine_state(source):
    source = source.replace("\r\n", "\n")
    post = source.partition("public static uint PostAuthoredAudio(")[2]
    state = "unrecognized"
    native = "uint playingId = AkSoundEngine.PostEvent(eventName, emitter);"
    if native in post and "IsQuarantinedAuthoredAudioSource" not in source:
        state = "original_quarantined_source_posts_native_audio"
    elif all(marker in source.partition(start)[2].partition(end)[0]
             for start, end, marker in AUDIO_QUARANTINE_SHAPES):
        post = post.partition("private static bool IsQuarantinedAuthoredAudioSource(")[0]
        if native in post and post.index("return 0;") < post.index(native):
            state = "client_quarantine_source_suppression_only"
    return {"ruleVersion": 1, "state": state, "verificationCeiling": "source_evidence",
            "scope": "Client-only authored audio suppression uses the current source ancestry quarantine marker before Wwise entry; host/offline/unmarked sources and outer callbacks remain native. No reliable audio transport, remote playback recovery or per-resource closure."}


AUDIO_LISTENER_SHAPES = (
    ("private static MethodInfo AuthoredAudioSite(", "private void InstallAuthoredAudioCaptureHooks(",
     'if (site == 4) return AccessTools.Method(typeof(AudioAnimatorListener), "HandleAnimationEvent",\n                new Type[] { typeof(tk2dSpriteAnimator), typeof(tk2dSpriteAnimationClip), typeof(int) });'),
    ("private void InstallAuthoredAudioCaptureHooks(", "public static IEnumerable<CodeInstruction> AuthoredAudioSiteTranspiler(",
     "for (byte site = 1; site <= 4; site++)"),
    ("public static IEnumerable<CodeInstruction> AuthoredAudioSiteTranspiler(", "private AuthoredAudioOrigin CaptureAuthoredAudioOrigin(",
     "for (byte candidate = 1; candidate <= 4; candidate++)"),
    ("public static IEnumerable<CodeInstruction> AuthoredAudioSiteTranspiler(", "private AuthoredAudioOrigin CaptureAuthoredAudioOrigin(",
     "CodeInstruction owner = new CodeInstruction(OpCodes.Ldarg_0);"),
    ("public static IEnumerable<CodeInstruction> AuthoredAudioSiteTranspiler(", "private AuthoredAudioOrigin CaptureAuthoredAudioOrigin(",
     "body.Insert(i + 1, new CodeInstruction(OpCodes.Ldc_I4, (int)site));"),
    ("private static AIActor AuthoredAudioSourceActor(", "private AuthoredAudioEnemyOwner CaptureAuthoredAudioEnemyOwner(",
     "if (site == 4)\n            {\n                AudioAnimatorListener listener = source as AudioAnimatorListener;\n                return listener != null ? listener.aiActor : null;\n            }"),
    ("private void ObserveAuthoredAudio(", "private AuthoredAudioObservation[] CopyAuthoredAudioObservations(",
     "site < 1 || site > 4"),
    ("private void ObserveAuthoredAudio(", "private AuthoredAudioObservation[] CopyAuthoredAudioObservations(",
     "(site < 3 ? !(source is tk2dSpriteAnimator)\n                    : site == 3 ? !(source is AIActor) : !(source is AudioAnimatorListener))"),
)


def audio_listener_state(source):
    source = source.replace("\r\n", "\n")
    state = "unrecognized"
    install = source.partition("private void InstallAuthoredAudioCaptureHooks(")[2].partition(
        "public static IEnumerable<CodeInstruction> AuthoredAudioSiteTranspiler(")[0]
    if ("AudioAnimatorListener" not in source and "site <= 3" in install
            and audio_quarantine_state(source)["state"] == "client_quarantine_source_suppression_only"):
        state = "original_listener_bypasses_authored_audio_boundary"
    elif (all(marker in source.partition(start)[2].partition(end)[0]
              for start, end, marker in AUDIO_LISTENER_SHAPES)
          and install.count("for (byte site = 1; site <= 4; site++)") == 2
          and audio_quarantine_state(source)["state"] == "client_quarantine_source_suppression_only"):
        state = "listener_callback_audio_boundary_only_transport_open"
    return {"ruleVersion": 1, "state": state, "verificationCeiling": "source_evidence",
            "scope": "Fourth native PostEvent boundary covers AudioAnimatorListener Start and subscribed tag callback without replaying callbacks. Listener source owns quarantine and enemy lease; reliable transport, remote playback and resource closure remain open."}


AUDIO_ORDER_SHAPES = (
    ("public static uint PostAuthoredAudio(", "private static bool IsQuarantinedAuthoredAudioSource(",
     "ulong sequence = origin.plugin == null || plugin.authoredAudioSequence == ulong.MaxValue"),
    ("public static uint PostAuthoredAudio(", "private static bool IsQuarantinedAuthoredAudioSource(",
     "? 0UL : ++plugin.authoredAudioSequence;"),
    ("public static uint PostAuthoredAudio(", "private static bool IsQuarantinedAuthoredAudioSource(",
     "if (origin.plugin != null) origin.plugin.authoredAudioPostsInFlight++;"),
    ("public static uint PostAuthoredAudio(", "private static bool IsQuarantinedAuthoredAudioSource(",
     "owner, emitterOwner, sequence);"),
    ("public static uint PostAuthoredAudio(", "private static bool IsQuarantinedAuthoredAudioSource(",
     "finally\n            {\n                if (origin.plugin != null) origin.plugin.authoredAudioPostsInFlight--;"),
    ("private void ObserveAuthoredAudio(", "private AuthoredAudioObservation[] CopyAuthoredAudioObservations(",
     "|| sequence == 0)"),
    ("private void ObserveAuthoredAudio(", "private AuthoredAudioObservation[] CopyAuthoredAudioObservations(",
     "if (sequence < authoredAudioObservations[authoredAudioObservationHead].sequence) return;"),
    ("private void ObserveAuthoredAudio(", "private AuthoredAudioObservation[] CopyAuthoredAudioObservations(",
     "authoredAudioObservationCount--;"),
    ("private void ObserveAuthoredAudio(", "private AuthoredAudioObservation[] CopyAuthoredAudioObservations(",
     "while (position > 0)"),
    ("private void ObserveAuthoredAudio(", "private AuthoredAudioObservation[] CopyAuthoredAudioObservations(",
     "if (authoredAudioObservations[previous].sequence < sequence) break;"),
    ("private void ObserveAuthoredAudio(", "private AuthoredAudioObservation[] CopyAuthoredAudioObservations(",
     "= authoredAudioObservations[previous];"),
    ("private void ObserveAuthoredAudio(", "private AuthoredAudioObservation[] CopyAuthoredAudioObservations(",
     "position--;"),
    ("private void ObserveAuthoredAudio(", "private AuthoredAudioObservation[] CopyAuthoredAudioObservations(",
     "new AuthoredAudioObservation { sequence = sequence,"),
    ("private AuthoredAudioObservation[] CopyAuthoredAudioObservations(",
     "private AuthoredAudioObservation[] CopyAuthoredAudioEnemyObservations(",
     "if (authoredAudioPostsInFlight != 0) return new AuthoredAudioObservation[0];"),
)


def audio_order_state(source):
    source = source.replace("\r\n", "\n")
    post = source.partition("public static uint PostAuthoredAudio(")[2].partition(
        "private static bool IsQuarantinedAuthoredAudioSource(")[0]
    observe = source.partition("private void ObserveAuthoredAudio(")[2].partition(
        "private AuthoredAudioObservation[] CopyAuthoredAudioObservations(")[0]
    clear = source.partition("private void ClearAuthoredAudioCapture(")[2].partition(
        "private string AuthoredAudioCaptureDiagnostics(")[0]
    state = "unrecognized"
    if ("sequence = ++authoredAudioSequence" in observe and "ulong sequence =" not in post
            and audio_listener_state(source)["state"] == "listener_callback_audio_boundary_only_transport_open"):
        state = "original_native_return_order"
    elif (all(marker in source.partition(start)[2].partition(end)[0]
              for start, end, marker in AUDIO_ORDER_SHAPES)
          and "authoredAudioPostsInFlight" not in clear and "authoredAudioSequence" not in clear
          and post.index("ulong sequence =") < post.index("uint playingId = AkSoundEngine.PostEvent(")
          and post.index("try\n") < post.index("uint playingId = AkSoundEngine.PostEvent(") < post.index("finally")
          and audio_listener_state(source)["state"] == "listener_callback_audio_boundary_only_transport_open"):
        state = "invocation_ordered_observations_only_transport_open"
    return {"ruleVersion": 1, "state": state, "verificationCeiling": "source_evidence",
            "scope": "Native invocation reservation, bounded ordered retention and reentrant-copy barrier only. Sequence gaps are allowed; the lossy diagnostic ring is not reliable delivery, playback recovery or native acceptance."}


AUDIO_JOURNAL_SHAPES = (
    ("capture", "public static uint PostAuthoredAudio(", "private static bool IsQuarantinedAuthoredAudioSource(",
     "if (journal != null && owner.state != null && emitterOwner.lease != null)\n                journal.Reserve(sequence);"),
    ("capture", "public static uint PostAuthoredAudio(", "private static bool IsQuarantinedAuthoredAudioSource(",
     "if (journal != null) journal.Cancel(sequence);"),
    ("capture", "private void ObserveAuthoredAudio(", "private AuthoredAudioObservation[] CopyAuthoredAudioObservations(",
     "if (owner.state != null && emitterOwner.lease != null)\n                authoredAudioJournal.Complete(sequence, observation);"),
    ("capture", "private void ClearAuthoredAudioCapture(", "private string AuthoredAudioCaptureDiagnostics(",
     "authoredAudioJournal.Invalidate();\n            authoredAudioJournal = new AuthoredAudioJournal<AuthoredAudioObservation>();"),
    ("journal", "internal sealed class AuthoredAudioJournal<T>", "public bool Reserve(",
     "public const int Capacity = 1024;"),
    ("journal", "public bool Reserve(", "public bool Complete(", "if (invalidated) return false;"),
    ("journal", "public bool Reserve(", "public bool Complete(",
     "SequenceExhausted = true;\n                NeedsBaseline = true;\n                return false;"),
    ("journal", "public bool Reserve(", "public bool Complete(", "if (sequence <= lastReserved) return false;"),
    ("journal", "public bool Reserve(", "public bool Complete(",
     "if (count == Capacity)\n            {\n                if (!NeedsBaseline) FirstMissingSequence = sequence;\n                NeedsBaseline = true;\n                CapacityRefusals++;\n                return false;"),
    ("journal", "public bool Reserve(", "public bool Complete(",
     "entries[index] = new Entry { Sequence = sequence, State = 1 };"),
    ("journal", "public bool Complete(", "public bool Cancel(",
     "if (invalidated || !positions.TryGetValue(sequence, out index) || entries[index].State != 1)"),
    ("journal", "public bool Complete(", "public bool Cancel(",
     "entries[index].Value = value;\n            entries[index].State = 2;"),
    ("journal", "public bool Cancel(", "public bool TryPeek(",
     "if (invalidated || !positions.TryGetValue(sequence, out index) || entries[index].State != 1)"),
    ("journal", "public bool TryPeek(", "public bool Acknowledge(",
     "if (invalidated || count == 0 || entries[head].State != 2) return false;"),
    ("journal", "public bool Acknowledge(", "private void RemoveHead(",
     "if (invalidated || count == 0 || entries[head].State != 2\n                || entries[head].Sequence != sequence) return false;"),
    ("journal", "private void RemoveHead(", "private void TrimCancelled(",
     "positions.Remove(entries[head].Sequence);\n            entries[head] = default(Entry);"),
    ("journal", "private void TrimCancelled(", "public void Invalidate(",
     "while (count > 0 && entries[head].State == 3) RemoveHead();"),
    ("journal", "public void Invalidate(", "\n    }\n}",
     "invalidated = true;\n            Array.Clear(entries, 0, entries.Length);\n            positions.Clear();\n            count = head = 0;"),
)


def audio_journal_state(capture, journal):
    sources = {"capture": capture.replace("\r\n", "\n"), "journal": journal.replace("\r\n", "\n")}
    capture = sources["capture"]
    post = capture.partition("public static uint PostAuthoredAudio(")[2].partition(
        "private static bool IsQuarantinedAuthoredAudioSource(")[0]
    observe = capture.partition("private void ObserveAuthoredAudio(")[2].partition(
        "private AuthoredAudioObservation[] CopyAuthoredAudioObservations(")[0]
    state = "unrecognized"
    ordered = audio_order_state(capture)["state"] == "invocation_ordered_observations_only_transport_open"
    if ordered and not journal and "authoredAudioJournal" not in capture:
        state = "original_lossy_observation_ring_only"
    elif (ordered and all(marker in sources[file].partition(start)[2].partition(end)[0]
                         for file, start, end, marker in AUDIO_JOURNAL_SHAPES)
          and post.index("journal.Reserve(sequence);") < post.index("uint playingId = AkSoundEngine.PostEvent(")
          and post.index("finally") < post.index("journal.Cancel(sequence);")
          and observe.index("authoredAudioJournal.Complete(sequence, observation);")
          < observe.index("if (authoredAudioObservationCount == AuthoredAudioObservationCapacity)")):
        state = "bounded_capture_handoff_only_transport_open"
    return {"ruleVersion": 1, "state": state, "verificationCeiling": "source_evidence",
            "scope": "Reserved bounded capture journal with immutable head-only local handoff, explicit saturation gap and namespace invalidation. No peer outbox, remote ACK, emitter mapping, playback baseline or per-resource acceptance is established."}


AUDIO_TRANSPORT_FILES = {
    "capture": "EtgMultiplayerAuthoredAudioCapture.cs", "journal": "EtgMultiplayerAuthoredAudioJournal.cs",
    "delivery": "EtgMultiplayerAuthoredAudioDelivery.cs", "transport": "EtgMultiplayerAuthoredAudioTransport.cs",
    "mod": "EtgMultiplayerMod.cs", "world": "EtgMultiplayerWorld.cs",
    "protocol": "EtgMultiplayerProtocol.cs", "policy": "EtgMultiplayerTransportPolicy.cs",
}
AUDIO_TRANSPORT_SHAPES = (
    ("transport", "private bool EnsureAuthoredAudioDeliveryScope(", "private void TickAuthoredAudioTransport(",
     "authoredAudioDeliveryWire != wireSessionId || authoredAudioDeliveryEpoch != sessionEpoch"),
    ("transport", "private bool EnsureAuthoredAudioDeliveryScope(", "private void TickAuthoredAudioTransport(",
     "!object.ReferenceEquals(authoredAudioDeliveryCaptureLease, authoredAudioCaptureLease)"),
    ("transport", "private void TickAuthoredAudioTransport(", "private bool TryMakeAuthoredAudioDelivery(",
     "if (authoredAudioPostsInFlight == 0)"),
    ("transport", "private void TickAuthoredAudioTransport(", "private bool TryMakeAuthoredAudioDelivery(",
     "for (int i = 0; i < 32; i++)"),
    ("transport", "private void TickAuthoredAudioTransport(", "private bool TryMakeAuthoredAudioDelivery(",
     "if (!authoredAudioJournal.TryPeek(out sequence, out observation)) break;"),
    ("transport", "private void TickAuthoredAudioTransport(", "private bool TryMakeAuthoredAudioDelivery(",
     "!AuthoredAudioEnemyOwnerCurrent(observation.owner, observation.source, observation.site)"),
    ("transport", "private void TickAuthoredAudioTransport(", "private bool TryMakeAuthoredAudioDelivery(",
     "!AuthoredAudioEmitterOwnerCurrent(observation.emitterOwner, observation.emitter)"),
    ("transport", "private void TickAuthoredAudioTransport(", "private bool TryMakeAuthoredAudioDelivery(",
     "if (!peer.sender.CanEnqueue) room = false;"),
    ("transport", "private void TickAuthoredAudioTransport(", "private bool TryMakeAuthoredAudioDelivery(",
     "if (!room) break;"),
    ("transport", "private void TickAuthoredAudioTransport(", "private bool TryMakeAuthoredAudioDelivery(",
     "packets.Add(AuthoredAudioDeliveryWire.Encode(frame, ProtocolRevision));"),
    ("transport", "private void TickAuthoredAudioTransport(", "private bool TryMakeAuthoredAudioDelivery(",
     "for (int i = 0; i < 8; i++)"),
    ("transport", "private void TickAuthoredAudioTransport(", "private bool TryMakeAuthoredAudioDelivery(",
     "peer.sender.Sent(sequence, now, result == SendResult.Sent);"),
    ("transport", "private void HandleAuthoredAudioDelivery(", "private void HandleAuthoredAudioDeliveryAck(",
     "if (authoredAudioInbox.Receive(packet, ProtocolRevision, out ack))"),
    ("transport", "private void HandleAuthoredAudioDeliveryAck(", "\n    }\n}",
     "!object.ReferenceEquals(current, connection)"),
    ("delivery", "internal sealed class AuthoredAudioDeliverySender", "internal AuthoredAudioDeliverySender(",
     "internal const int Capacity = 64;"),
    ("delivery", "internal bool Enqueue(", "internal bool TrySend(",
     "pending.Add(nextSequence++, new Pending { Packet = (byte[])packet.Clone() });"),
    ("delivery", "internal bool TrySend(", "private static bool Due(",
     "if (!AuthoredAudioDeliveryWire.Finite(now)) return false;"),
    ("delivery", "private static bool Due(", "internal void Sent(", "now - p.LastAttempt >= RetrySeconds"),
    ("delivery", "internal bool Acknowledge(", "internal sealed class AuthoredAudioDeliveryInbox",
     "if (stream != Stream) return false;"),
    ("delivery", "internal bool Acknowledge(", "internal sealed class AuthoredAudioDeliveryInbox",
     "if (!open.Sent) return false;"),
    ("delivery", "internal bool Acknowledge(", "internal sealed class AuthoredAudioDeliveryInbox",
     "if (!opened || !pending.TryGetValue(sequence, out p) || !p.Sent) return false;"),
    ("delivery", "internal bool Receive(", "internal void Clear(", "if (f.Stream < stream) return false;"),
    ("delivery", "internal bool Receive(", "internal void Clear(",
     "if (!AuthoredAudioDeliveryWire.Equal(existing, packet)) { NeedsBaseline = true; return false; }"),
    ("delivery", "internal bool Receive(", "internal void Clear(",
     "if (f.Sequence != nextSequence || packets.Count >= Capacity) return false;"),
    ("delivery", "internal bool Receive(", "internal void Clear(",
     "packets.Add(f.Sequence, (byte[])packet.Clone()); nextSequence++;"),
    ("mod", "private void Update(", "private void SetDebugGodMode(", "TickAuthoredAudioTransport();"),
    ("mod", "private void ClearEnemies(", "private void HandleWorldPacket(", "ClearAuthoredAudioTransport();"),
    ("mod", "private void HandleWorldPacket(", "private static bool IsCompletePacket(",
     "HandleAuthoredAudioDelivery(data);"),
    ("mod", "private static bool IsCompletePacket(", "private int CountAssigned(",
     "return AuthoredAudioDeliveryWire.Validate(data, ProtocolRevision);"),
    ("world", "private static bool IsWorldPayload(", "private static bool IsRunPayload(",
     "|| type == AuthoredAudioDeliveryWire.Message || type == AuthoredAudioDeliveryWire.AckMessage"),
    ("world", "private void HandleClientWorldPacket(", "private byte[] BuildEnemyDefinition(",
     "HandleAuthoredAudioDeliveryAck(packet, connection);"),
)


def audio_transport_shapes(sources):
    current = bool(re.search(r"Revision\s*=\s*(127|128|129|130|131)\s*;", sources.get("protocol", "")))
    commit = "if (!peer.sender.Enqueue(packets[p]))" if current else "if (!senders[p].Enqueue(packets[p]))"
    return AUDIO_TRANSPORT_SHAPES + (
        ("transport", "private void TickAuthoredAudioTransport(", "private bool TryMakeAuthoredAudioDelivery(", commit),)


def audio_transport_state(sources):
    sources = {key: value.replace("\r\n", "\n") for key, value in sources.items()}
    state = "unrecognized"
    journal = audio_journal_state(sources.get("capture", ""), sources.get("journal", ""))["state"]
    if (journal == "bounded_capture_handoff_only_transport_open" and not sources.get("delivery")
            and not sources.get("transport")):
        state = "original_journal_without_peer_delivery"
    elif (journal == "bounded_capture_handoff_only_transport_open"
          and all(marker in sources.get(file, "").partition(start)[2].partition(end)[0]
                  for file, start, end, marker in audio_transport_shapes(sources))):
        tick = sources["transport"].partition("private void TickAuthoredAudioTransport(")[2].partition(
            "private bool TryMakeAuthoredAudioDelivery(")[0]
        host = sources["world"].partition("private void HandleClientWorldPacket(")[2].partition(
            "private byte[] BuildEnemyDefinition(")[0]
        commit = audio_transport_shapes(sources)[-1][-1]
        if (tick.index("if (!room) break;") < tick.index("packets.Add(") < tick.index(commit)
                < tick.rindex("authoredAudioJournal.Acknowledge(sequence);")
                and host.index("peers.TryGetValue(") < host.index("HandleAuthoredAudioDeliveryAck(packet, connection);")
                < host.index("connection.recoveryRequired")
                and re.search(r"Revision\s*=\s*(126|127|128|129|130|131)\s*;", sources.get("protocol", ""))
                and "Row(0xBF, ChannelId.Event, DeliveryKind.Reliable" in sources.get("policy", "")
                and "Row(0xC0, ChannelId.Control, DeliveryKind.Reliable" in sources.get("policy", "")):
            state = "bounded_peer_storage_only_playback_open"
    return {"ruleVersion": 2, "state": state, "verificationCeiling": "source_evidence",
            "scope": "Journal-to-peer bounded reliable storage transport and world entry only. Storage ACKs do not prove Wwise playback. Remote emitter mapping, inbox consumption, live playback baseline, per-resource verification and native dual-client acceptance remain open."}


AUDIO_PLAYBACK_FILES = dict(AUDIO_TRANSPORT_FILES, playback="EtgMultiplayerAuthoredAudioPlayback.cs")
AUDIO_PLAYBACK_SHAPES = (
    ("delivery", "internal bool CanEnqueue", "internal ulong NextSequence",
     "foreach (ulong first in pending.Keys) return nextSequence - first < (ulong)Capacity;"),
    ("delivery", "internal sealed class AuthoredAudioDeliveryInbox", "internal bool Receive(",
     "SortedDictionary<ulong, byte[]> retired = new SortedDictionary<ulong, byte[]>();"),
    ("delivery", "internal bool Receive(", "internal bool TryPeek(",
     "packets.TryGetValue(f.Sequence, out existing) || retired.TryGetValue(f.Sequence, out existing)"),
    ("delivery", "internal bool TryPeek(", "internal bool Retire(", "packet = (byte[])value.Clone();"),
    ("delivery", "internal bool Retire(", "internal void Clear(", "if (expectedStream != stream) return false;"),
    ("delivery", "internal bool Retire(", "internal void Clear(", "if (first == 0 || first != sequence) return false;"),
    ("delivery", "internal bool Retire(", "internal void Clear(", "retired.Add(first, packets[first]);"),
    ("delivery", "internal bool Retire(", "internal void Clear(",
     "if (retired.Count > AuthoredAudioDeliverySender.Capacity)"),
    ("transport", "private void ClearAuthoredAudioTransport(", "private bool EnsureAuthoredAudioDeliveryScope(",
     "ClearAuthoredAudioPlayback();"),
    ("transport", "private void TickAuthoredAudioTransport(", "private bool TryMakeAuthoredAudioDelivery(",
     "if (IsClient) { TickAuthoredAudioPlayback(); return; }"),
    ("transport", "private void HandleAuthoredAudioDelivery(", "private void HandleAuthoredAudioDeliveryAck(",
     "if (oldStream != authoredAudioInbox.Stream) ClearAuthoredAudioPlayback();"),
    ("playback", "public partial class EtgMultiplayerPlugin", "private sealed class AuthoredAudioPlaybackEmitter",
     "AuthoredAudioPlaybackEmitterLimit = 128, AuthoredAudioPlaybackBudget = 32;"),
    ("playback", "private void ClearAuthoredAudioPlayback(", "private void DrainAuthoredAudioPlaybackCleanup(",
     "authoredAudioPlaybackLease = new object();"),
    ("playback", "private void DrainAuthoredAudioPlaybackCleanup(", "private bool AuthoredAudioPlaybackCurrent(",
     "if (authoredAudioPlaybackBusy || authoredAudioPlaybackCleaning) return;"),
    ("playback", "private void DrainAuthoredAudioPlaybackCleanup(", "private bool AuthoredAudioPlaybackCurrent(",
     "foreach (AuthoredAudioPlaybackEmitter emitter in authoredAudioPlaybackCleanup.ToArray())"),
    ("playback", "private void DrainAuthoredAudioPlaybackCleanup(", "private bool AuthoredAudioPlaybackCurrent(",
     "if (emitter.registered && emitter.postAttempted && !emitter.stopped)"),
    ("playback", "private void DrainAuthoredAudioPlaybackCleanup(", "private bool AuthoredAudioPlaybackCurrent(",
     "AkSoundEngine.StopAll(emitter.gameObject);"),
    ("playback", "private void DrainAuthoredAudioPlaybackCleanup(", "private bool AuthoredAudioPlaybackCurrent(",
     "if (AkSoundEngine.UnregisterGameObj(emitter.gameObject) != AKRESULT.AK_Success)"),
    ("playback", "private void DrainAuthoredAudioPlaybackCleanup(", "private bool AuthoredAudioPlaybackCurrent(",
     "UnityEngine.Object.Destroy(emitter.gameObject);"),
    ("playback", "private bool AuthoredAudioPlaybackCurrent(", "private void TickAuthoredAudioPlayback(",
     "object.ReferenceEquals(lease, authoredAudioPlaybackLease)"),
    ("playback", "private bool AuthoredAudioPlaybackCurrent(", "private void TickAuthoredAudioPlayback(",
     "authoredAudioInbox.Stream == stream"),
    ("playback", "private void TickAuthoredAudioPlayback(", "private void QueueAuthoredAudioPlaybackCleanup(",
     "if (authoredAudioPlaybackBusy || authoredAudioPlaybackCleaning) return;"),
    ("playback", "private void TickAuthoredAudioPlayback(", "private void QueueAuthoredAudioPlaybackCleanup(",
     "for (int i = 0; i < AuthoredAudioPlaybackBudget; i++)"),
    ("playback", "private void TickAuthoredAudioPlayback(", "private void QueueAuthoredAudioPlaybackCleanup(",
     "authoredAudioPlaybackEmitters.Count + authoredAudioPlaybackCleanup.Count"),
    ("playback", "private void TickAuthoredAudioPlayback(", "private void QueueAuthoredAudioPlaybackCleanup(",
     ">= AuthoredAudioPlaybackEmitterLimit) break;"),
    ("playback", "private void TickAuthoredAudioPlayback(", "private void QueueAuthoredAudioPlaybackCleanup(",
     "emitter.registrationAttempted = true;"),
    ("playback", "private void TickAuthoredAudioPlayback(", "private void QueueAuthoredAudioPlaybackCleanup(",
     "AkSoundEngine.RegisterGameObj(emitter.gameObject) == AKRESULT.AK_Success"),
    ("playback", "private void TickAuthoredAudioPlayback(", "private void QueueAuthoredAudioPlaybackCleanup(",
     "if (!emitter.registered)"),
    ("playback", "private void TickAuthoredAudioPlayback(", "private void QueueAuthoredAudioPlaybackCleanup(",
     "emitter.ownerLease != frame.OwnerLease"),
    ("playback", "private void TickAuthoredAudioPlayback(", "private void QueueAuthoredAudioPlaybackCleanup(",
     "emitter.ownerId != frame.OwnerId || emitter.guid != frame.Guid"),
    ("playback", "private void TickAuthoredAudioPlayback(", "private void QueueAuthoredAudioPlaybackCleanup(",
     "AkSoundEngine.SetObjectPosition(emitter.gameObject, frame.X, frame.Y, frame.Y,"),
    ("playback", "private void TickAuthoredAudioPlayback(", "private void QueueAuthoredAudioPlaybackCleanup(",
     "0f, 0f, 1f, 0f, 1f, 0f) != AKRESULT.AK_Success) break;"),
    ("playback", "private void TickAuthoredAudioPlayback(", "private void QueueAuthoredAudioPlaybackCleanup(",
     "if (!authoredAudioInbox.Retire(stream, frame.Sequence)) break;"),
    ("playback", "private void TickAuthoredAudioPlayback(", "private void QueueAuthoredAudioPlaybackCleanup(",
     "emitter.postAttempted = true;"),
    ("playback", "private void TickAuthoredAudioPlayback(", "private void QueueAuthoredAudioPlaybackCleanup(",
     "AkSoundEngine.PostEvent(frame.Name, emitter.gameObject);"),
    ("playback", "private void TickAuthoredAudioPlayback(", "private void QueueAuthoredAudioPlaybackCleanup(",
     "if (!AuthoredAudioPlaybackCurrent(lease, stream)) break;"),
    ("playback", "private void TickAuthoredAudioPlayback(", "private void QueueAuthoredAudioPlaybackCleanup(",
     "authoredAudioPlaybackBusy = false;\n                DrainAuthoredAudioPlaybackCleanup();"),
)
AUDIO_PLAYBACK_SCOPE_SHAPES = (
    ("transport", "private void ClearAuthoredAudioTransport(", "private bool EnsureAuthoredAudioDeliveryScope(",
     "authoredAudioDeliveryLease = new object();"),
    ("transport", "private bool EnsureAuthoredAudioDeliveryScope(", "private void TickAuthoredAudioTransport(",
     "!object.ReferenceEquals(Instance, this)"),
    ("transport", "private void HandleAuthoredAudioDelivery(", "private void HandleAuthoredAudioDeliveryAck(",
     "object scope = authoredAudioDeliveryLease;"),
    ("transport", "private void HandleAuthoredAudioDelivery(", "private void HandleAuthoredAudioDeliveryAck(",
     "object.ReferenceEquals(scope, authoredAudioDeliveryLease)"),
    ("transport", "private void HandleAuthoredAudioDelivery(", "private void HandleAuthoredAudioDeliveryAck(",
     "acceptedStream == authoredAudioInbox.Stream"),
    ("transport", "private void HandleAuthoredAudioDelivery(", "private void HandleAuthoredAudioDeliveryAck(",
     "if (EnsureAuthoredAudioDeliveryScope() && IsClient"),
)


def audio_playback_state(sources):
    sources = {key: value.replace("\r\n", "\n") for key, value in sources.items()}
    state = "unrecognized"
    transport = audio_transport_state(sources)["state"]
    if transport == "bounded_peer_storage_only_playback_open":
        if not sources.get("playback") and "TickAuthoredAudioPlayback();" not in sources.get("transport", ""):
            state = "original_peer_storage_without_playback"
        elif all(marker in sources.get(file, "").partition(start)[2].partition(end)[0]
                 for file, start, end, marker in AUDIO_PLAYBACK_SHAPES):
            tick = sources["playback"].partition("private void TickAuthoredAudioPlayback(")[2].partition(
                "private void QueueAuthoredAudioPlaybackCleanup(")[0]
            cleanup = sources["playback"].partition("private void DrainAuthoredAudioPlaybackCleanup(")[2].partition(
                "private bool AuthoredAudioPlaybackCurrent(")[0]
            guard = "if (!AuthoredAudioPlaybackCurrent(lease, stream)) break;"
            ordered = (tick.index("AkSoundEngine.RegisterGameObj(") < tick.index(guard)
                       < tick.index("AkSoundEngine.SetObjectPosition(") < tick.index(guard, tick.index("AkSoundEngine.SetObjectPosition("))
                       < tick.find("authoredAudioInbox.Retire(", tick.index("AkSoundEngine.SetObjectPosition("))
                       < tick.index("emitter.postAttempted = true;")
                       < tick.index("AkSoundEngine.PostEvent(") < tick.rindex(guard)
                       and cleanup.index("AkSoundEngine.StopAll(") < cleanup.index("AkSoundEngine.UnregisterGameObj(")
                       < cleanup.index("UnityEngine.Object.Destroy("))
            scoped = all(marker in sources.get(file, "").partition(start)[2].partition(end)[0]
                         for file, start, end, marker in AUDIO_PLAYBACK_SCOPE_SHAPES)
            if ordered and scoped:
                receive = sources["transport"].partition("private void HandleAuthoredAudioDelivery(")[2].partition(
                    "private void HandleAuthoredAudioDeliveryAck(")[0]
                if (receive.index("object scope =") < receive.index("authoredAudioInbox.Receive(")
                        < receive.index("ClearAuthoredAudioPlayback();") < receive.index("if (EnsureAuthoredAudioDeliveryScope()")
                        < receive.index("object.ReferenceEquals(scope,") < receive.index("TrySendWorldPacketToPeer(")):
                    state = "bounded_playback_native_acceptance_open"
            elif (ordered and "authoredAudioDeliveryLease" not in sources.get("transport", "")
                  and "if (!sessionStarted || (!IsClient && !hosting)" in sources.get("transport", "")):
                state = "playback_without_reentrant_scope_fences"
    return {"ruleVersion": 2, "state": state, "verificationCeiling": "source_evidence",
            "scope": "Bounded client inbox consumption, retired retry identity, isolated emitter registration, position snapshot, indeterminate-post retirement and scoped cleanup only. Moving emitters, owner lifetime, offsets/orientation/RTPC, live playing baseline, per-resource verification and native dual-client acceptance remain open."}


AUDIO_LIFECYCLE_SHAPES = (
    ("delivery", "internal static class AuthoredAudioDeliveryWire", "internal struct Frame",
     "Position = 3, End = 4"),
    ("delivery", "internal static bool IsDelivery(", "internal static byte[] Encode(",
     "return kind == Event || kind == Position || kind == End;"),
    ("transport", "private struct AuthoredAudioEmitterKey", "private sealed class AuthoredAudioLeaseIdentity",
     "object.ReferenceEquals(owner, other.owner) && object.ReferenceEquals(emitter, other.emitter)"),
    ("transport", "private void TickAuthoredAudioTransport(", "private void TickAuthoredAudioHostDelivery(",
     "if (authoredAudioHostDeliveryBusy) return;"),
    ("transport", "private void TickAuthoredAudioTransport(", "private void TickAuthoredAudioHostDelivery(",
     "finally { authoredAudioHostDeliveryBusy = false; }"),
    ("transport", "private void TickAuthoredAudioHostDelivery(", "private void TickAuthoredAudioEmitterLifecycle(",
     "TickAuthoredAudioEmitterLifecycle(peer);"),
    ("transport", "private void TickAuthoredAudioHostDelivery(", "private void TickAuthoredAudioEmitterLifecycle(",
     "if (!peer.emitters.ContainsKey(frame.EmitterLease)\n                            && peer.emitters.Count >= AuthoredAudioPlaybackEmitterLimit) room = false;"),
    ("transport", "private void TickAuthoredAudioHostDelivery(", "private void TickAuthoredAudioEmitterLifecycle(",
     "if (!peer.emitters.ContainsKey(frame.EmitterLease)) peer.lifecycle.Enqueue(frame.EmitterLease);"),
    ("transport", "private void TickAuthoredAudioHostDelivery(", "private void TickAuthoredAudioEmitterLifecycle(",
     "!object.ReferenceEquals(scope, authoredAudioDeliveryLease)) return;"),
    ("transport", "private void TickAuthoredAudioHostDelivery(", "private void TickAuthoredAudioEmitterLifecycle(",
     "!object.ReferenceEquals(current, peer.connection)) break;"),
    ("transport", "private void TickAuthoredAudioEmitterLifecycle(", "private bool TryMakeAuthoredAudioDelivery(",
     "int budget = Math.Min(32, peer.lifecycle.Count);"),
    ("transport", "private void TickAuthoredAudioEmitterLifecycle(", "private bool TryMakeAuthoredAudioDelivery(",
     "if (!peer.sender.CanEnqueue) break;"),
    ("transport", "private void TickAuthoredAudioEmitterLifecycle(", "private bool TryMakeAuthoredAudioDelivery(",
     "bool ended = !AuthoredAudioEnemyOwnerCurrent(tracked.owner, tracked.owner.actor, 3)\n                    || !AuthoredAudioEmitterOwnerCurrent(tracked.emitter, tracked.emitter.emitter);"),
    ("transport", "private void TickAuthoredAudioEmitterLifecycle(", "private bool TryMakeAuthoredAudioDelivery(",
     "Vector3 position = tracked.emitter.emitter.transform.position;"),
    ("transport", "private void TickAuthoredAudioEmitterLifecycle(", "private bool TryMakeAuthoredAudioDelivery(",
     "changed = frame.X != position.x || frame.Y != position.y || frame.Z != position.z;"),
    ("transport", "private void TickAuthoredAudioEmitterLifecycle(", "private bool TryMakeAuthoredAudioDelivery(",
     "frame.Kind = ended ? AuthoredAudioDeliveryWire.End : AuthoredAudioDeliveryWire.Position;"),
    ("transport", "private void TickAuthoredAudioEmitterLifecycle(", "private bool TryMakeAuthoredAudioDelivery(",
     "if (!peer.sender.Enqueue(AuthoredAudioDeliveryWire.Encode(frame, ProtocolRevision)))"),
    ("transport", "private void TickAuthoredAudioEmitterLifecycle(", "private bool TryMakeAuthoredAudioDelivery(",
     "if (ended) peer.emitters.Remove(id);\n                else peer.lifecycle.Enqueue(id);"),
    ("transport", "private bool TryMakeAuthoredAudioDelivery(", "private void PruneAuthoredAudioLeaseIdentities(",
     "owner = observation.owner.lease, emitter = observation.emitterOwner.lease"),
    ("playback", "private void TickAuthoredAudioPlayback(", "private void QueueAuthoredAudioPlaybackCleanup(",
     "if (frame.Kind != AuthoredAudioDeliveryWire.Event)"),
    ("playback", "private void TickAuthoredAudioPlayback(", "private void QueueAuthoredAudioPlaybackCleanup(",
     "if (frame.Kind == AuthoredAudioDeliveryWire.End)\n                    {\n                        if (!authoredAudioInbox.Retire(stream, frame.Sequence)) break;\n                        QueueAuthoredAudioPlaybackCleanup(frame.EmitterLease, emitter);\n                        continue;\n                    }"),
    ("playback", "private void TickAuthoredAudioPlayback(", "private void QueueAuthoredAudioPlaybackCleanup(",
     "if (frame.Kind == AuthoredAudioDeliveryWire.Position) continue;"),
)


def audio_lifecycle_state(sources):
    sources = {key: value.replace("\r\n", "\n") for key, value in sources.items()}
    state = "unrecognized"
    if audio_playback_state(sources)["state"] == "bounded_playback_native_acceptance_open":
        if (re.search(r"Revision\s*=\s*126\s*;", sources.get("protocol", ""))
                and "TickAuthoredAudioEmitterLifecycle" not in sources.get("transport", "")):
            state = "original_event_position_without_lifecycle"
        elif (re.search(r"Revision\s*=\s*(127|128|129|130|131)\s*;", sources.get("protocol", ""))
              and all(marker in sources.get(file, "").partition(start)[2].partition(end)[0]
                      for file, start, end, marker in AUDIO_LIFECYCLE_SHAPES)):
            host = sources["transport"].partition("private void TickAuthoredAudioHostDelivery(")[2].partition(
                "private void TickAuthoredAudioEmitterLifecycle(")[0]
            tick = sources["playback"].partition("private void TickAuthoredAudioPlayback(")[2].partition(
                "private void QueueAuthoredAudioPlaybackCleanup(")[0]
            if (host.index("TickAuthoredAudioEmitterLifecycle(peer);") < host.index("authoredAudioJournal.TryPeek(")
                    and tick.index("if (frame.Kind != AuthoredAudioDeliveryWire.Event)")
                    < tick.index("new AuthoredAudioPlaybackEmitter")
                    and tick.index("emitter.ownerLease != frame.OwnerLease")
                    < tick.index("if (frame.Kind == AuthoredAudioDeliveryWire.End)")
                    < tick.index("AkSoundEngine.SetObjectPosition(")
                    < tick.index("if (frame.Kind == AuthoredAudioDeliveryWire.Position) continue;")
                    < tick.index("AkSoundEngine.PostEvent(")):
                state = "bounded_emitter_lifecycle_native_acceptance_open"
    return {"ruleVersion": 1, "state": state, "verificationCeiling": "source_evidence",
            "scope": "Ordered position and terminal frames, owner/emitter lease pairing, bounded per-peer tracking and client cleanup only. Offsets/orientation/RTPC, one-shot/loop/stop semantics, live playing baseline, overflow/reconnect recovery, per-resource verification and native dual-client acceptance remain open."}


AUDIO_LIFECYCLE_ORDER_BARRIER = (
    "if (authoredAudioPostsInFlight != 0 || authoredAudioJournal.Count != 0)\n"
    "                    { peer.lifecycle.Enqueue(id); continue; }"
)


def audio_lifecycle_order_state(sources):
    sources = {key: value.replace("\r\n", "\n") for key, value in sources.items()}
    state = "unrecognized"
    if audio_lifecycle_state(sources)["state"] == "bounded_emitter_lifecycle_native_acceptance_open":
        body = sources["transport"].partition("private void TickAuthoredAudioEmitterLifecycle(")[2].partition(
            "private bool TryMakeAuthoredAudioDelivery(")[0]
        if "authoredAudioPostsInFlight" not in body and "authoredAudioJournal.Count" not in body:
            state = "original_lifecycle_can_overtake_pending_events"
        else:
            moving = body.partition("if (!ended)\n                {")[2].partition(
                "if (changed)")[0]
            if (AUDIO_LIFECYCLE_ORDER_BARRIER in moving
                    and body.count(AUDIO_LIFECYCLE_ORDER_BARRIER) == 1
                    and moving.index(AUDIO_LIFECYCLE_ORDER_BARRIER) < moving.index(
                        "Vector3 position = tracked.emitter.emitter.transform.position;")):
                state = "pending_event_position_barrier_native_acceptance_open"
    return {"ruleVersion": 1, "state": state, "verificationCeiling": "source_evidence",
            "scope": "Global pending-journal and in-flight native-post barriers defer and requeue only nonterminal position scans, preserving terminal capacity release. Native command-time pose, acoustic fidelity, live-playing recovery and per-resource native acceptance remain open."}


RELIABLE_IDENTITY_SHAPES = (
    ("public sealed class ReliableTransactionReceiver", "public void SetBase(",
     "Dictionary<ulong, Slot> decided = new Dictionary<ulong, Slot>();"),
    ("public TransactionReceiveResult Receive(", "public bool TryDequeueReady(",
     "decided.TryGetValue(seq, out decidedSlot) && decidedSlot.Key.IsValid"),
    ("public TransactionReceiveResult Receive(", "public bool TryDequeueReady(",
     "!decidedSlot.Key.Equals(key) || decidedSlot.PayloadHash != payloadHash"),
    ("public TransactionReceiveResult Receive(", "public bool TryDequeueReady(",
     'result.Reason = "same-terminal-seq-different-request";'),
    ("public TransactionReceiveResult Receive(", "public bool TryDequeueReady(",
     "result.State = decidedSlot.State;"),
    ("public TransactionReceiveResult Receive(", "public bool TryDequeueReady(",
     'result.Reason = "covered-request-identity-unavailable";'),
    ("public TransactionReceiveResult Receive(", "public bool TryDequeueReady(",
     "!existing.Key.Equals(key) || existing.PayloadHash != payloadHash"),
    ("public TransactionReceiveResult Receive(", "public bool TryDequeueReady(",
     'result.Reason = "same-seq-different-request";'),
    ("public bool AbandonMissingHead(", "public long MissingHeadAbandons",
     "decided[seq] = new Slot { State = TxnState.Aborted };"),
    ("private bool UpdateSlot(", "private void Advance(",
     "decided[seq] = slot;"),
)


def reliable_identity_state(source):
    source = source.replace("\r\n", "\n")
    receive = source.partition("public TransactionReceiveResult Receive(")[2].partition(
        "public bool TryDequeueReady(")[0]
    state = "unrecognized"
    if ("Dictionary<ulong, byte> decided" in source
            and "decided.TryGetValue(seq, out decidedState)" in receive
            and "existing.PayloadHash != payloadHash" in receive
            and "existing.Key.Equals(key)" not in receive):
        state = "original_sequence_only_terminal_identity"
    elif (all(marker in source.partition(start)[2].partition(end)[0]
              for start, end, marker in RELIABLE_IDENTITY_SHAPES)
          and "slots.TryGetValue(seq, out existing)" in receive
          and "byKey.TryGetValue(key, out known)" in receive
          and receive.index("slots.TryGetValue(seq, out existing)") <
              receive.index("byKey.TryGetValue(key, out known)")):
        state = "retained_request_identity_only"
    return {"ruleVersion": 1, "state": state, "verificationCeiling": "source_evidence",
            "scope": "Occupied and retained terminal sequences bind the complete transaction key and supplied payload hash. Unbound abandoned holes require baseline. Caller hash completeness, native effects and end-to-end recovery remain independent requirements."}


BLANK_PAYLOAD_SHAPES = (
    "for (int i = 6; i < 24 && i < packet.Length; i++) hash = (hash ^ packet[i]) * 16777619u;",
    "if (packet.Length >= BlankDatagramSize)",
    "if ((packet[6] & BlankFlagRelay) != 0) hash = (hash ^ packet[5]) * 16777619u;",
    "for (int i = BlankCapabilityRevisionOffset; i <= BlankCapabilityCountOffset; i++)",
    "int count = Math.Min((int)packet[BlankCapabilityCountOffset],",
    "(BlankDatagramSize - BlankCapabilityIdsOffset) / 4);",
    "for (int i = BlankCapabilityIdsOffset; i < BlankCapabilityIdsOffset + count * 4; i++)",
    "return hash == 0u ? 1u : hash;",
)


def blank_payload_state(source):
    source = source.replace("\r\n", "\n")
    body = source.partition("private static uint BlankPayloadHash(byte[] packet)")[2].partition(
        "private sealed class BlankRelay")[0]
    state = "unrecognized"
    if (BLANK_PAYLOAD_SHAPES[0] in body and BLANK_PAYLOAD_SHAPES[-1] in body
            and "BlankCapability" not in body and "BlankFlagRelay" not in body):
        state = "original_blank_capability_hash_omission"
    elif all(marker in body for marker in BLANK_PAYLOAD_SHAPES):
        state = "blank_semantic_payload_hash_only"
    return {"ruleVersion": 1, "state": state, "verificationCeiling": "source_evidence",
            "scope": "Blank request hashes cover effect fields and declared capability revision/count/IDs; relays also bind origin slot. Authenticated request slot, transaction key, framing, padding and unused IDs are exceptions. Hash collision resistance, native capability authority and queue admission remain separate requirements."}


RELIABLE_LIFECYCLE_SHAPES = (
    ("public TransactionReceiveResult Receive(", "public bool TryDequeueReady(",
     "bool canAdmit = true)"),
    ("public TransactionReceiveResult Receive(", "public bool TryDequeueReady(",
     "if (seq == ulong.MaxValue || seq - terminalPrefix >= (ulong)GapWindow)"),
    ("public TransactionReceiveResult Receive(", "public bool TryDequeueReady(",
     "if (!canAdmit || slots.Count >= MaxTracked)"),
    ("public TransactionReceiveResult Receive(", "public bool TryDequeueReady(",
     'result.Reason = canAdmit ? "tracked-capacity" : "caller-capacity";'),
    ("public bool AbandonMissingHead(", "public long MissingHeadAbandons",
     "if (seq == ulong.MaxValue) return false;"),
    ("private bool UpdateSlot(", "private void Advance(",
     "if (TxnState.IsTerminal(previous) || previous == state\n"
     "                || (previous == TxnState.Indeterminate && state == TxnState.Executing)) return false;"),
)


def reliable_lifecycle_state(source):
    source = source.replace("\r\n", "\n")
    receive = source.partition("public TransactionReceiveResult Receive(")[2].partition(
        "public bool TryDequeueReady(")[0]
    update = source.partition("private bool UpdateSlot(")[2].partition("private void Advance(")[0]
    abandon = source.partition("public bool AbandonMissingHead(")[2].partition("public long MissingHeadAbandons")[0]
    state = "unrecognized"
    if ("if (seq >= terminalPrefix + (ulong)GapWindow)" in receive
            and "byte previous = slot.State;\n            slot.State = state;" in update
            and "canAdmit" not in receive and "if (seq == ulong.MaxValue)" not in abandon):
        state = "original_unbounded_terminal_rewrite"
    elif (all(marker in source.partition(start)[2].partition(end)[0]
              for start, end, marker in RELIABLE_LIFECYCLE_SHAPES)
          and all(marker in receive for marker in (
              "if (seq < terminalPrefix)", "byKey.TryGetValue(key, out known)", "slots[seq] = slot;"))
          and "slot.State = state;" in update and "terminalPrefix = seq + 1UL;" in abandon
          and receive.index("if (seq < terminalPrefix)") < receive.index(RELIABLE_LIFECYCLE_SHAPES[1][2])
          < receive.index(RELIABLE_LIFECYCLE_SHAPES[2][2]) < receive.index("slots[seq] = slot;")
          and receive.index("byKey.TryGetValue(key, out known)") < receive.index(RELIABLE_LIFECYCLE_SHAPES[2][2])
          and update.index(RELIABLE_LIFECYCLE_SHAPES[5][2]) < update.index("slot.State = state;")
          and abandon.index(RELIABLE_LIFECYCLE_SHAPES[4][2]) < abandon.index("terminalPrefix = seq + 1UL;")):
        state = "bounded_immutable_lifecycle_only"
    return {"ruleVersion": 1, "state": state, "verificationCeiling": "source_evidence",
            "scope": "Caller capacity refuses without admission after identity lookup. Unsigned windows avoid addition overflow and refuse an unrepresentable successor. Queued terminals cannot be rewritten; indeterminate work needs explicit settlement, not reexecution. Caller rollover, native effects and full recovery remain separate."}


BLANK_ADMISSION_SHAPES = (
    ("private void HandleBlankUsed(", "private Peer FindPeerBySlot(",
     "|| !IsFinite(timeAtMaxRadius) || timeAtMaxRadius < 0f || timeAtMaxRadius > 10f)"),
    ("private void HandleBlankUsed(", "private Peer FindPeerBySlot(",
     "BlankPayloadHash(packet), Time.unscaledTime,\n"
     "                pendingBlankReplays.Count < PendingBlankCapacity && ledger.TrackedCount < BlankRequestsPerConnection);"),
    ("private void HandleBlankUsed(", "private Peer FindPeerBySlot(",
     "if (decision.Outcome == ReceiveOutcome.Busy)"),
    ("private void HandleBlankRelay(", "private void BroadcastBlankRelay(",
     "|| !IsFinite(timeAtMaxRadius) || timeAtMaxRadius < 0f || timeAtMaxRadius > 10f)"),
    ("private void HandleBlankRelay(", "private void BroadcastBlankRelay(",
     "bool ownEcho = packet[5] == mySlot && mySlot != 0;"),
    ("private void HandleBlankRelay(", "private void BroadcastBlankRelay(",
     "bool canAdmit = ownEcho || pendingBlankReplays.Count < PendingBlankCapacity;"),
    ("private void HandleBlankRelay(", "private void BroadcastBlankRelay(",
     "if (relayLedger.IsFresh && canAdmit) relayLedger.SetBase((ulong)sequence);"),
    ("private void HandleBlankRelay(", "private void BroadcastBlankRelay(",
     "BlankPayloadHash(packet), Time.unscaledTime, canAdmit);"),
    ("private void HandleBlankRelay(", "private void BroadcastBlankRelay(",
     "if (relayDecision.Outcome == ReceiveOutcome.Busy)"),
    ("private void HandleBlankRelay(", "private void BroadcastBlankRelay(",
     "if (ownEcho)\n            {\n                relayLedger.Commit((ulong)sequence, BlankPayloadHash(packet));"),
)


def blank_admission_state(source):
    source = source.replace("\r\n", "\n")
    host = source.partition("private void HandleBlankUsed(")[2].partition("private Peer FindPeerBySlot(")[0]
    relay = source.partition("private void HandleBlankRelay(")[2].partition("private void BroadcastBlankRelay(")[0]
    state = "unrecognized"
    if ("|| pendingBlankReplays.Count >= PendingBlankCapacity" in host
            and "relayLedger.Abort((ulong)sequence, BlankPayloadHash(packet));" in relay
            and "!IsFinite(timeAtMaxRadius)" not in host + relay):
        state = "original_admit_before_queue_refusal"
    elif (all(marker in source.partition(start)[2].partition(end)[0]
              for start, end, marker in BLANK_ADMISSION_SHAPES)
          and all(marker in host for marker in ("ledger.Receive(", "pendingBlankReplays.Add(pending);"))
          and all(marker in relay for marker in ("relayLedger.Receive(", "pendingBlankReplays.Add(pending);"))
          and "relayLedger.Abort(" not in relay
          and host.index(BLANK_ADMISSION_SHAPES[0][2]) < host.index("ledger.Receive(")
          < host.index(BLANK_ADMISSION_SHAPES[1][2]) < host.index(BLANK_ADMISSION_SHAPES[2][2])
          < host.index("pendingBlankReplays.Add(pending);")
          and relay.index(BLANK_ADMISSION_SHAPES[3][2]) < relay.index(BLANK_ADMISSION_SHAPES[5][2])
          < relay.index(BLANK_ADMISSION_SHAPES[6][2]) < relay.index("relayLedger.Receive(")
          < relay.index(BLANK_ADMISSION_SHAPES[7][2]) < relay.index(BLANK_ADMISSION_SHAPES[8][2])
          < relay.index(BLANK_ADMISSION_SHAPES[9][2]) < relay.index("pendingBlankReplays.Add(pending);")):
        state = "retry_safe_blank_admission_only"
    return {"ruleVersion": 1, "state": state, "verificationCeiling": "source_evidence",
            "scope": "Blank host and relay capacity is offered to the receiver before admission; refused fresh relays do not bind a base. Own echoes need no replay slot. Both paths reject nonfinite durations before admission. Native effects, transport retry exhaustion, capability authority and complete lifecycle remain separate."}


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


RECOVERY_COMMIT_SHAPES = {
    "entry": ("EtgMultiplayerRecoveryJournal.cs", "private void RestoreClientJournal(", "\n        }\n", (
        "RestoreClientJournalTransaction(journal);",)),
    "prepare": ("EtgMultiplayerRecoveryCommit.cs", "private void PrepareClientJournalCommit(",
        "private void StageClientRecoveryDrops(", (
            "ValidateClientRecoveryAssets(snapshot);",
            "restore.contributions = PrepareNpcContributionRecords(snapshot.npcContributions);",
            "restore.trades = PrepareLocalNpcTrades(snapshot.npcTransactions);",
            "restore.walletAfter = CopyRecoveryWallet(restore.walletBefore);",
            "restore.walletAfter.AdoptBaseline(snapshot.incomeCommit, snapshot.incomeCumulative, Guid.NewGuid());",
            "ReconcileIncomeJournal(restore.walletAfter);",
            "RequireRecoveryManagedInputs(restore);")),
    "transaction": ("EtgMultiplayerRecoveryCommit.cs", "private void RestoreClientJournalTransaction(",
        "\n        }\n", (
            'RequireRecovery(!clientJournalRestoreActive, "Client journal restoration is already in progress.");',
            "PrepareClientJournalCommit(restore);",
            "restore.started = true;",
            "clientJournalRestores.Add(player, restore);",
            "if (!clientRecoveryInventoryPrepared) ApplyRecoveryInventory(player, restore.snapshot.inventory);",
            "StageClientRecoveryDrops(restore);",
            "player.WarpToPoint(restore.snapshot.position, false, true);",
            "RequireRecoveryManagedInputs(restore);\n                InstallNpcContributionRecords(restore.contributions);",
            "InstallLocalNpcTrades(restore.trades);",
            "completedPickupGrants.Clear();",
            "pendingDrops.Clear();",
            "InstallRecoveryWallet(restore.wallet, restore.walletAfter);",
            "restore.completed = true;",
            "restore.failed = true;",
            "CleanupClientRecoveryStage(restore);")),
    "receipt": ("EtgMultiplayerRecoveryCommit.cs", "private bool ClientJournalRestoreCommitted(",
        "private void RequireRecoveryManagedInputs(", (
            "ReferenceEquals(restore.journal, journal) && restore.completed && !restore.failed",
            "&& ClientJournalRestoreCurrent(restore);")),
    "tick": ("EtgMultiplayerReconnect.cs", "private void TickClientRecovery(",
        "private static byte[] BuildRecoveryHandshake(", (
            "RestoreClientJournal(pendingClientJournal);",
            "RequireRecovery(ClientJournalRestoreCommitted(pendingClientJournal),",
            "clientRecoveryApplied = true;",
            "if (!ClientJournalRestoreCommitted(pendingClientJournal))",
            "SendTo(BuildRecoveryHandshake(1, mySlot, sessionEpoch, myFloor, connectionProcessId), manualPeer);")),
}
RECOVERY_COMMIT_FILES = tuple(sorted(
    {row[0] for row in RECOVERY_COMMIT_SHAPES.values()} | {"EtgMultiplayerProtocol.cs"}))

RECOVERY_HANDSHAKE_SHAPES = {
    "handshake_wire": ("EtgMultiplayerReconnect.cs", "private const int RecoveryHandshakeNonceOffset",
        "private const string RecoveryInput", (
            "= 108;",
            "private const int RecoveryHandshakeSize = RecoveryHandshakeNonceOffset + 16;")),
    "handshake_owner": ("EtgMultiplayerReconnect.cs", "private bool RecoveryHandshakeOwnerReady(",
        "private bool ClientRecoveryHandshakeCurrent(", (
            "if (Instance != this || !recoveryRuntimeEnabled || !IsClient || !sessionStarted",
            "|| clientJournalRestoreActive || mySlot == 0 || wireSessionId == Guid.Empty",
            "|| participantId == Guid.Empty || localOriginBinding == 0",
            "|| sessionEpoch == 0 || !GameManager.HasInstance || currentFloorDescriptor == null",
            "|| clientLoadingFloor != null || lastFollowedFloor != myFloor) return false;",
            "if (manager.IsFoyer || manager.IsLoadingLevel || manager.Dungeon == null",
            "|| manager.Dungeon.data == null || player == null || player.inventory == null",
            "|| player.carriedConsumables == null || player.healthHaver == null) return false;",
            "if (!coopLives.TryGetValue(mySlot, out life) || life == null || life.identity != participantId)",
            "return clientHostResumeRequired",
            "? !clientRecoveryRequired && clientHostResumeApplied && clientHostResumePrepared",
            "&& clientHostCheckpoint != null && clientHostCheckpoint.id != Guid.Empty",
            ": clientRecoveryRequired && clientRecoveryApplied && pendingClientJournal != null",
            "&& ClientJournalRestoreCommitted(pendingClientJournal);")),
    "handshake_current": ("EtgMultiplayerReconnect.cs",
        "private bool ClientRecoveryHandshakeCurrent(", "private void SendClientRecoveryHandshake(", (
            "if (pending == null || !RecoveryHandshakeOwnerReady()",
            "|| !ReferenceEquals(GameManager.Instance, pending.manager) || pending.player == null",
            "|| !ReferenceEquals(GameManager.Instance.PrimaryPlayer, pending.player)",
            "|| !ReferenceEquals(pending.player.inventory, pending.inventory)",
            "|| !ReferenceEquals(pending.player.carriedConsumables, pending.consumables)",
            "|| !ReferenceEquals(pending.player.healthHaver, pending.health)",
            "|| !ReferenceEquals(GameManager.Instance.Dungeon, pending.dungeon)",
            "|| !ReferenceEquals(GameManager.Instance.Dungeon.data, pending.data)",
            "|| !ReferenceEquals(currentFloorDescriptor, pending.descriptor)",
            "|| wireSessionId != pending.wire || runId != pending.run || participantId != pending.participant",
            "|| sessionEpoch != pending.epoch || localOriginBinding != pending.binding",
            "|| mySlot != pending.slot || myFloor != pending.floor || ParticipantForSlot(0) != pending.host",
            "|| !manualPeer.Equals(pending.connection) || clientHostResumeRequired != pending.hostResume",
            "|| !ReferenceEquals(pendingClientJournal, pending.journal)",
            "|| !ReferenceEquals(clientHostCheckpoint, pending.checkpoint)",
            "|| clientHostTransfer != pending.transfer) return false;",
            "if (pending.checkpoint != null && (pending.checkpoint.id != pending.checkpointId",
            "|| pending.checkpoint.epoch != pending.checkpointEpoch",
            "|| pending.checkpoint.layout != pending.checkpointLayout)) return false;",
            "return peers.TryGetValue(pending.connection, out current) && ReferenceEquals(current, pending.transport)",
            "&& current != null && current.handle.Equals(pending.connection) && current.assignedSlot == 0",
            "&& !current.transportRecoveryPending && current.connectionGeneration == pending.transportGeneration",
            "&& current.originBinding == pending.transportBinding && current.participantId == pending.transportParticipant",
            "&& remotePlayers.TryGetValue(0, out current) && ReferenceEquals(current, pending.identity)",
            "&& current != null && current.handle.Equals(pending.connection) && current.assignedSlot == 0",
            "&& current.connectionGeneration == pending.identityGeneration",
            "&& current.originBinding == pending.identityBinding && current.participantId == pending.host",
            "&& RemoteIdentityAdmitted(0, pending.identityBinding, current);")),
    "handshake_send": ("EtgMultiplayerReconnect.cs", "private void SendClientRecoveryHandshake(",
        "private bool ClientRecoveryHandshakeMatches(", (
            "if (clientRecoveryCompletionActive) return;",
            "if (!RecoveryHandshakeOwnerReady())",
            "clientRecoveryHandshake = null;",
            "if (!ClientRecoveryHandshakeCurrent(clientRecoveryHandshake))",
            "if (!peers.TryGetValue(manualPeer, out transport) || transport == null",
            "|| !remotePlayers.TryGetValue(0, out identity) || identity == null) return;",
            "nonce = Guid.NewGuid(), wire = wireSessionId, run = runId, participant = participantId,",
            "host = ParticipantForSlot(0), epoch = sessionEpoch, binding = localOriginBinding,",
            "slot = mySlot, floor = myFloor, connection = manualPeer, transport = transport, identity = identity,",
            "transportParticipant = transport.participantId, transportBinding = transport.originBinding,",
            "transportGeneration = transport.connectionGeneration, identityBinding = identity.originBinding,",
            "identityGeneration = identity.connectionGeneration, manager = manager, player = player,",
            "inventory = player.inventory, consumables = player.carriedConsumables, health = player.healthHaver,",
            "dungeon = manager.Dungeon, data = manager.Dungeon.data, descriptor = currentFloorDescriptor,",
            "hostResume = clientHostResumeRequired, journal = pendingClientJournal,",
            "checkpoint = clientHostCheckpoint, transfer = clientHostTransfer,",
            "checkpointId = clientHostCheckpoint == null ? Guid.Empty : clientHostCheckpoint.id,",
            "checkpointEpoch = clientHostCheckpoint == null ? 0u : clientHostCheckpoint.epoch,",
            "checkpointLayout = clientHostCheckpoint == null ? 0u : clientHostCheckpoint.layout",
            "if (pending.host == Guid.Empty || !ClientRecoveryHandshakeCurrent(pending)) return;",
            "clientRecoveryHandshake = pending;",
            "byte[] packet = BuildRecoveryHandshake(1, mySlot, sessionEpoch, myFloor, connectionProcessId);",
            "Array.Copy(clientRecoveryHandshake.nonce.ToByteArray(), 0, packet, RecoveryHandshakeNonceOffset, 16);",
            "SendTo(packet, manualPeer);")),
    "handshake_match": ("EtgMultiplayerReconnect.cs", "private bool ClientRecoveryHandshakeMatches(",
        "private bool ClientRecoveryBlocked", (
            "return source.Equals(manualPeer) && ClientRecoveryHandshakeCurrent(clientRecoveryHandshake)",
            "&& ReadParticipantId(packet, RecoveryHandshakeNonceOffset) == clientRecoveryHandshake.nonce;")),
}


def recovery_commit_shapes(sources):
    shapes = dict(RECOVERY_COMMIT_SHAPES)
    reconnect = sources.get("EtgMultiplayerReconnect.cs", "")
    protocol = sources.get("EtgMultiplayerProtocol.cs", "")
    if ("private void SendClientRecoveryHandshake(" in reconnect
            or "RecoveryHandshakeNonceOffset" in reconnect
            or re.search(r"public const byte Revision\s*=\s*131\s*;", protocol)):
        name, start, end, markers = shapes["tick"]
        shapes["tick"] = (name, start, end, (*markers[:-1], "SendClientRecoveryHandshake();"))
        shapes.update(RECOVERY_HANDSHAKE_SHAPES)
    return shapes


def recovery_commit_shape(sources):
    for name, start, end, markers in recovery_commit_shapes(sources).values():
        block = sources.get(name, "").replace("\r\n", "\n").partition(start)[2].partition(end)[0]
        position = 0
        for marker in markers:
            position = block.find(marker, position)
            if position < 0:
                return False
            position += len(marker)
    return True


RECOVERY_JOURNAL_INCOME_SHAPES = (
    "var consumables = player.carriedConsumables;",
    "int currency = consumables.Currency;",
    "WalletApplication wallet = LocalWallet();",
    "Guid branch = wallet.BranchId, wire = wireSessionId, run = runId;",
    "ulong commit = wallet.InMemoryAppliedCommit;",
    "long cumulative = wallet.InMemoryAppliedEarned;",
    "uint revision = wallet.WalletRevision;",
    "journal.inventory = CaptureRecoveryInventory(player);",
    "journal.incomeBranch = branch;",
    "journal.incomeCommit = commit;",
    "journal.incomeCumulative = cumulative;",
    "RequireRecovery(ReferenceEquals(Instance, this) && IsClient && sessionStarted",
    "&& GameManager.Instance != null && ReferenceEquals(GameManager.Instance.PrimaryPlayer, player)",
    "&& ReferenceEquals(player.carriedConsumables, consumables)",
    "&& ReferenceEquals(LocalWallet(), wallet)",
    "&& wireSessionId == wire && runId == run",
    "&& participantId == journal.identity && ParticipantForSlot(0) == journal.host",
    "&& mySlot == journal.slot && sessionEpoch == journal.epoch && myFloor == journal.floor",
    "&& wallet.BranchId == branch && wallet.WalletRevision == revision",
    "&& wallet.InMemoryAppliedCommit == commit && wallet.InMemoryAppliedEarned == cumulative",
    "&& journal.inventory.currency == currency && consumables.Currency == currency,",
    '"Recovery wallet changed during snapshot capture.");',
)
RECOVERY_JOURNAL_INCOME_FILES = (
    "EtgMultiplayerRecoveryJournal.cs", "EtgMultiplayerRecoveryState.cs",
    "EtgMultiplayerCurrency.cs", "EtgMultiplayerIncome.cs",
    "EtgMultiplayerRecoveryCommit.cs", "EtgMultiplayerReconnect.cs", "EtgMultiplayerProtocol.cs",
)


def recovery_journal_income_state(sources):
    sources = {name: text.replace("\r\n", "\n") for name, text in sources.items()}
    journal = sources.get("EtgMultiplayerRecoveryJournal.cs", "")
    state_source = sources.get("EtgMultiplayerRecoveryState.cs", "")
    capture = journal.partition("private ClientRecoveryJournal CaptureClientJournal()")[2].partition(
        "private static void ValidateClientRecoveryAssets(")[0]
    restore = journal.partition("private void RestoreClientJournal(")[2]
    unpack = state_source.partition("private static byte[] UnpackRecoveryFile(")[2].partition(
        "private static void WriteRecoveryFile(")[0]
    state = "unrecognized"
    if capture and "private const ushort ClientJournalFormat = 10;" in state_source \
            and "journal.incomeCommit = wallet.DurableAppliedCommit;" in capture \
            and "journal.incomeCumulative = wallet.DurableAppliedEarned;" in capture:
        state = "original_snapshot_balance_ahead_of_income_cut"
    elif all(marker in capture for marker in RECOVERY_JOURNAL_INCOME_SHAPES) \
            and "private const ushort ClientJournalFormat = 11;" in state_source \
            and "private const ushort RecoveryFormat = 10;" in state_source \
            and "BitConverter.ToUInt16(encoded, 4) != (kind == RecoveryKindNpcHost ? NpcHostJournalFormat\n" \
                "                    : kind == 2 ? ClientJournalFormat : RecoveryFormat)" in unpack \
            and recovery_durability_state(sources)["state"] == "journal_completion_ack_only":
        ordered = [
            capture.index("int currency = consumables.Currency;"),
            capture.index("ulong commit = wallet.InMemoryAppliedCommit;"),
            capture.index("journal.inventory = CaptureRecoveryInventory(player);"),
            capture.index("journal.incomeCommit = commit;"),
            capture.index("RequireRecovery(ReferenceEquals(Instance, this)"),
            capture.index("return journal;"),
        ] if "return journal;" in capture else []
        restore_order = [restore.find(marker) for marker in (
            "ApplyRecoveryInventory(player, journal.inventory);",
            "restored.AdoptBaseline(journal.incomeCommit, journal.incomeCumulative, Guid.NewGuid());",
            "ReconcileIncomeJournal();")]
        restore_current = recovery_commit_shape(sources) if "RestoreClientJournalTransaction(journal);" in restore \
            else min(restore_order) >= 0 and restore_order == sorted(restore_order)
        if len(ordered) == 6 and ordered == sorted(ordered) and restore_current and "DurableApplied" not in capture:
            state = "snapshot_applied_income_cut_native_acceptance_open"
    return {"ruleVersion": 1, "state": state, "verificationCeiling": "source_evidence",
            "scope": "Client snapshot pairs native balance with applied income and rejects mixed capture; "
                     "client format 11 rejects ambiguous old cuts. Native equipment atomicity, filesystem "
                     "crash consistency, complete item coverage and isolated native acceptance remain open."}


RECOVERY_INVENTORY_FAILURE_SHAPES = {
    "mount_item": ("EtgMultiplayerRecoveryState.cs", "private bool MountRecoveryItem(",
        "private Gun MountRecoveryGun(", (
            "RequireRecovery(RecoveryItemMounted(prepared, player),",
            'throw new InvalidDataException("A saved item was not fully restored.", error);')),
    "mount_gun": ("EtgMultiplayerRecoveryState.cs", "private Gun MountRecoveryGun(",
        "private void DeserializeRecoveryItem(", (
            "gun.MidGameDeserialize(new List<object>(item.state.extra));",
            'throw new InvalidDataException("A saved gun was not fully restored.", error);')),
    "deserialize": ("EtgMultiplayerRecoveryState.cs", "private void DeserializeRecoveryItem(",
        "private void ApplyRecoveryInventory(", (
            'RequireRecovery(pickup != null, "A saved item is missing before deserialization.");',
            'throw new InvalidDataException("A saved item could not be deserialized.", error);')),
    "apply": ("EtgMultiplayerRecoveryState.cs", "private void ApplyRecoveryInventory(",
        "private static byte[] PackRecoveryFile(", (
            'RequireRecovery(!applyingRecovery, "Recovery inventory restore is already active.");',
            "if (recoveryInventoryQuarantine[i] == null) recoveryInventoryQuarantine.RemoveAt(i);",
            "RequireRecovery(!recoveryInventoryQuarantine.Contains(player) && recoveryInventoryQuarantine.Count < 8,",
            "recoveryInventoryQuarantine.Add(player);",
            "RequireRecovery(player.inventory.AllGuns.Count == inventory.guns.Count",
            "RequireRecovery(Instance == this && GameManager.HasInstance",
            "&& ReferenceEquals(GameManager.Instance.PrimaryPlayer, player)",
            "&& wireSessionId == inventoryWire && runId == inventoryRun && participantId == inventoryParticipant",
            "&& sessionEpoch == inventoryEpoch && mySlot == inventorySlot && IsClient == inventoryClient",
            "&& (IsClient ? myFloor : hostFloorCounter) == inventoryFloor,",
            "RequireRecovery(player.inventory.AllGuns.Count == restoredGuns.Length",
            "RequireRecovery(restored != null && player.inventory.AllGuns.Contains(restored),",
            "RequireRecovery(RecoveryItemMounted(restored, player),",
            "completed = true;\n                recoveryInventoryQuarantine.Remove(player);",
            "if (!completed)\n                        foreach (PickupObject[] createdItems in new[] { createdPassives, createdActives })",
            "if (created != null && !RecoveryItemMounted(created, player))",
            "applyingRecovery = oldRecovery;")),
    "client": ("EtgMultiplayerRecoveryJournal.cs", "private void RestoreClientJournal(", "\n        }\n", (
        "ApplyRecoveryInventory(player, journal.inventory);", "RestoreLocalNpcTrades(journal.npcTransactions);")),
    "preload": ("EtgMultiplayerReconnect.cs", "private bool PrepareRecoveryForFloorLoad(",
        "private void TickClientRecovery(", (
            "ApplyRecoveryInventory(player, journal.inventory);", "clientRecoveryInventoryPrepared = true;")),
    "client_tick": ("EtgMultiplayerReconnect.cs", "private void TickClientRecovery(",
        "private static byte[] BuildRecoveryHandshake(", (
            "RestoreClientJournal(pendingClientJournal);", "clientRecoveryApplied = true;")),
    "host": ("EtgMultiplayerHostContinuation.cs", "private void RestoreCheckpointPlayer(",
        "private void TickHostContinuation(", (
            "ApplyRecoveryInventory(player, saved.inventory);", "RestoreNpcCheckpoint(saved);")),
    "host_tick": ("EtgMultiplayerHostContinuation.cs", "private void TickHostContinuation(",
        "private void TickHostRestoreTransfers(", (
            "RestoreCheckpointPlayer(checkpoint.players[0]);", "hostContinuationPrepared = true;")),
}
RECOVERY_INVENTORY_FAILURE_FILES = tuple(sorted(
    {row[0] for row in RECOVERY_INVENTORY_FAILURE_SHAPES.values()} | set(RECOVERY_COMMIT_FILES)))


def recovery_inventory_failure_shapes(sources):
    shapes = dict(RECOVERY_INVENTORY_FAILURE_SHAPES)
    if "RestoreClientJournalTransaction(journal);" in sources.get("EtgMultiplayerRecoveryJournal.cs", ""):
        del shapes["client"]
        shapes.update({"commit_" + key: value for key, value in recovery_commit_shapes(sources).items()})
    return shapes


def recovery_inventory_failure_state(sources):
    sources = {name: text.replace("\r\n", "\n") for name, text in sources.items()}
    shapes = recovery_inventory_failure_shapes(sources)
    blocks = {}
    for key, (name, start, end, _) in shapes.items():
        block = sources.get(name, "").partition(start)[2]
        blocks[key] = block.partition(end)[0] if end else block
    state = "unrecognized"
    if "return mounted;" in blocks["mount_item"] and "return mounted ? gun : null;" in blocks["mount_gun"] \
            and "RestoreFallbackGun(player);" in blocks["apply"] \
            and "recoveryInventoryQuarantine.Add(player);" not in blocks["apply"]:
        state = "original_partial_inventory_can_commit"
    elif all(marker in blocks[key] for key, row in shapes.items()
             for marker in row[3]) and "RestoreFallbackGun(player);" not in blocks["apply"]:
        apply_order = [blocks["apply"].find(marker) for marker in (
            "recoveryInventoryQuarantine.Add(player);", "createdPassives[i] = CreateRecoveryItem(",
            "player.inventory.DestroyAllGuns();", "RequireRecovery(Instance == this",
            "completed = true;", "recoveryInventoryQuarantine.Remove(player);", "if (!completed)")]
        callers_ordered = all(blocks[key].index(row[3][0]) < blocks[key].index(row[3][1])
                              for key, row in shapes.items()
                              if key in ("client", "preload", "client_tick", "host", "host_tick"))
        commit_ordered = "client" in shapes or recovery_commit_shape(sources)
        if min(apply_order) >= 0 and apply_order == sorted(apply_order) and callers_ordered and commit_ordered:
            state = "partial_inventory_refused_actor_quarantined_native_acceptance_open"
    return {"ruleVersion": 1, "state": state, "verificationCeiling": "source_evidence",
            "scope": "Native equipment failures propagate before recovery receipts and completion flags; "
                     "bounded exact-actor quarantine prevents blind retry and empty inventories remain exact. "
                     "Native side-effect rollback, post-inventory failures, complete item coverage, fresh-player "
                     "recovery orchestration and isolated native acceptance remain open."}


GOOP_PLAYER_STEP_SHAPES = {
    "install": ("private void InstallGoopHooks(", "private static bool GoopEffectAllowed(", (
        'new Type[] { typeof(GameActor) });',
        'prefix: new HarmonyMethod(GetType().GetMethod("GoopProcessActorPrefix"))',
        'transpiler: new HarmonyMethod(GetType().GetMethod("GoopPlayerStepTranspiler"))')),
    "victim": ("public static bool GoopProcessActorPrefix(", "public static bool GoopPlayerStepAllowed(", (
        "if (GoopEffectAllowed(Instance, actor)) return true;", "__result = false;", "return false;")),
    "allowed": ("public static bool GoopPlayerStepAllowed(", "public static IEnumerable<CodeInstruction> GoopPlayerStepTranspiler(", (
        "EtgMultiplayerPlugin plugin = Instance;",
        "return plugin == null || !plugin.sessionStarted\n"
        "                || (plugin.hosting && !plugin.goopNativeInstalling && !plugin.applyingNetworkGoop);")),
    "rewrite": ("public static IEnumerable<CodeInstruction> GoopPlayerStepTranspiler(", "public static void GoopIgniteCellPostfix(", (
        'GetNestedType("GoopPositionData", BindingFlags.NonPublic)',
        'AccessTools.Field(cell, "remainingLifespan")',
        "!Equals(__originalMethod, process) || lifetime == null || lifetime.IsStatic",
        "lifetime.FieldType != typeof(float)", "instruction.blocks.Count != 0",
        "body.Add(new CodeInstruction(instruction));",
        "instruction.opcode == OpCodes.Stfld && Equals(instruction.operand, lifetime)",
        "if (stores != 1)", "store.opcode != OpCodes.Stfld || !Equals(store.operand, lifetime)",
        'AccessTools.Method(typeof(EtgMultiplayerPlugin), "GoopPlayerStepAllowed")',
        "gate.labels.AddRange(store.labels);", "store.labels.Clear();", "store.labels.Add(write);",
        "after.labels.Add(done);",
        "body.InsertRange(i, new[] { gate, new CodeInstruction(OpCodes.Brtrue, write),\n"
        "                    new CodeInstruction(OpCodes.Pop), new CodeInstruction(OpCodes.Pop),\n"
        "                    new CodeInstruction(OpCodes.Br, done) });",
        "body.Insert(i + 6, after);", "return body;")),
}


def goop_player_step_state(source):
    source = source.replace("\r\n", "\n")
    blocks = {key: source.partition(start)[2].partition(end)[0]
              for key, (start, end, _) in GOOP_PLAYER_STEP_SHAPES.items()}
    state = "unrecognized"
    if "GoopPlayerStepTranspiler" not in source and "GoopPlayerStepAllowed" not in source \
            and 'GetMethod("GoopProcessActorPrefix")' in blocks["install"] \
            and "if (GoopEffectAllowed(Instance, actor)) return true;" in blocks["victim"]:
        state = "original_local_victim_can_age_goop_cells"
    elif all(marker in blocks[key] for key, (_, _, markers) in GOOP_PLAYER_STEP_SHAPES.items()
             for marker in markers):
        body = blocks["rewrite"]
        positions = [body.index(marker) for marker in (
            "body.Add(new CodeInstruction(instruction));", "if (stores != 1)",
            "gate.labels.AddRange(store.labels);", "store.labels.Clear();",
            "store.labels.Add(write);", "body.InsertRange(", "body.Insert(i + 6, after);", "return body;")]
        if positions == sorted(positions):
            state = "player_step_lifetime_host_only_native_acceptance_open"
    return {"ruleVersion": 1, "state": state, "verificationCeiling": "source_evidence",
            "scope": "The one native ProcessGameActor lifetime store checks current host authority, "
                     "excluding installation/replay, without skipping victim-local contact/effect calls. "
                     "Client-authored shapes/transforms, autonomous goop dynamics, authoritative victim "
                     "causes, per-resource and isolated native acceptance remain open."}


RECEIVE_ADMISSION_SHAPES = {
    "limits": ("private const int MaxDatagramsPerFrame", "private void DropDeferredPacketsFrom", (
        "ReceiveHardSeconds = 0.003f;", "DeferredQueueCapacity = 1024;",
        "DeferredQueueByteCapacity = 2 * 1024 * 1024;", "private bool receivePreferDeferred;")),
    "policy": ("private static bool IsBudgetExemptDatagram(", "private bool SteamInboundStillAuthorized", (
        "EtgMultiplayerTransportPolicy.TryGet(type, out receivePolicy)",
        "receivePolicy.Channel == ChannelId.Control")),
    "pump": ("private void PumpReceive()", "private void HandleWorldPacket", (
        "while (processed < MaxDatagramsPerFrame && attempts < MaxDatagramsPerFrame)",
        "int nativeMaximum = nativeReady ? activeTransport.MaxDatagramBytes : 0;",
        "nativeMaximum > 0 && nativeMaximum <= DeferredQueueByteCapacity",
        "deferredDatagrams.Count < DeferredQueueCapacity",
        "deferredQueueBytes <= DeferredQueueByteCapacity - nativeMaximum;",
        "(receivePreferDeferred || !nativeReady || !nativeRoom)",
        "receivePreferDeferred = false;", "if (!nativeReady || !nativeRoom)",
        "receivePreferDeferred = true;", "ReceiveResult receivedResult = activeTransport.Receive(out received);",
        "nativeRemaining -= (int)Math.Min((long)nativeRemaining, Math.Max(0L, consumed));",
        "if (!SteamInboundStillAuthorized(bufferedFrom, buffered)) continue;",
        "ProfileSeconds(bufferedStart - bufferedReceived)",
        "if ((pastSoft || deferredDatagrams.Count > 0) && !IsBudgetExemptDatagram(data))",
        'NoteUntoleratedDrop(overflowPeer, droppedType, "receive-backlog-overflow");')),
}


def receive_admission_state(source):
    source = source.replace("\r\n", "\n")
    blocks = {key: source.partition(start)[2].partition(end)[0]
              for key, (start, end, _) in RECEIVE_ADMISSION_SHAPES.items()}
    pump = blocks["pump"]
    state = "unrecognized"
    if "ReceiveResult receivedResult = activeTransport.Receive(out received);" in pump:
        if "receivePreferDeferred" not in pump and "while (deferredDatagrams.Count > 0" in pump:
            state = "original_deferred_first_can_starve_receive"
        elif "nativeMaximum" not in pump and "receivePreferDeferred = true;" in pump:
            state = "fair_receive_capacity_loss_open"
        elif all(marker in blocks[key] for key, (_, _, markers) in RECEIVE_ADMISSION_SHAPES.items()
                 for marker in markers):
            order = [pump.index(marker) for marker in (
                "int nativeMaximum =", "bool nativeRoom =", "receivePreferDeferred = false;",
                "if (!nativeReady || !nativeRoom)", "receivePreferDeferred = true;",
                "ReceiveResult receivedResult = activeTransport.Receive(out received);")]
            if order == sorted(order):
                state = "fair_receive_capacity_reserved_native_acceptance_open"
    return {"ruleVersion": 1, "state": state, "verificationCeiling": "source_evidence",
            "scope": "Bounded fresh/deferred rotation with whole-datagram capacity reserved before adapter "
                     "consumption. Control priority, ordinary FIFO, current authorization and arrival age "
                     "remain explicit. Per-peer fairness, real native timing/network/application semantics "
                     "and the complete clock-and-budget group remain open."}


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


COIN_HOST_CUT_SHAPES = {
    "EtgMultiplayerCoinBaselineTransfer.cs": (
        ("private bool TryAdvanceHostCoinCut(", "private void QueueCoinBaseline(",
         "if (!hosting || !sessionStarted || hostFloorCounter < 1 || !coinTerminals.AtCapacity"),
        ("private bool TryAdvanceHostCoinCut(", "private void QueueCoinBaseline(",
         "coinBaselineSequence == ulong.MaxValue || worldCoins.Count > 1024"),
        ("private bool TryAdvanceHostCoinCut(", "private void QueueCoinBaseline(",
         "coin.coinId != pair.Key || coin.revision != record.Revision"),
        ("private bool TryAdvanceHostCoinCut(", "private void QueueCoinBaseline(",
         "coin.phase != CoinPhaseGrounded || coin.floor != hostFloorCounter"),
        ("private bool TryAdvanceHostCoinCut(", "private void QueueCoinBaseline(",
         "float.IsNaN(coin.position.y) || float.IsInfinity(coin.position.y)"),
        ("private bool TryAdvanceHostCoinCut(", "private void QueueCoinBaseline(",
         "grounded != worldCoins.Count || frontier <= coinTerminals.CutRevision"),
        ("private bool TryAdvanceHostCoinCut(", "private void QueueCoinBaseline(",
         "Array.Copy(BitConverter.GetBytes(frontier), 0, payload, 38, 4);"),
        ("private bool TryAdvanceHostCoinCut(", "private void QueueCoinBaseline(",
         "coinBaselineDeliveries.Clear();"),
        ("private bool TryAdvanceHostCoinCut(", "private void QueueCoinBaseline(",
         "for (int slot = 1; slot <= 3; slot++)"),
        ("private bool TryAdvanceHostCoinCut(", "private void QueueCoinBaseline(",
         "coinTerminals.CompactBehindCut(frontier);"),
        ("private void QueueCoinBaseline(", "private void TickCoinBaselineTransfers(",
         "TryAdvanceHostCoinCut();"),
    ),
    "EtgMultiplayerCurrency.cs": (
        ("private void RegisterHostWorldCoin(", "public static bool CurrencyPickupPrefix(",
         "worldCoins.Count >= 1024 || nextCoinId == 0u"),
        ("private void RegisterHostWorldCoin(", "public static bool CurrencyPickupPrefix(",
         "TryAdvanceHostCoinCut();"),
        ("private void RegisterHostWorldCoin(", "public static bool CurrencyPickupPrefix(",
         "nextCoinId++;\n            world.sourceEventId = incomeLedger.NextSourceEvent();"),
        ("private void HandleCoinAnnounce(", "private bool PruneAnnounceKeys(",
         "worldCoins.Count >= 1024 || nextCoinId == 0u"),
        ("private void HandleCoinAnnounce(", "private bool PruneAnnounceKeys(",
         "TryAdvanceHostCoinCut();"),
        ("private void HandleCoinAnnounce(", "private bool PruneAnnounceKeys(",
         "nextCoinId++;\n            world.sourceEventId = incomeLedger.NextSourceEvent();"),
        ("private void HostAnnounceCoinRemoval(", "private long metaClaimResendsSent",
         "resend.packet = packet;"),
        ("private void HostAnnounceCoinRemoval(", "private long metaClaimResendsSent",
         "if (revision == 0u) return;"),
        ("private void TickCurrency(", "private void ClearWorldCoins(",
         "BroadcastWorldPacket(resend.packet);"),
    ),
}


def coin_host_cut_state(sources):
    sources = {name: text.replace("\r\n", "\n") for name, text in sources.items()}
    transfer = sources.get("EtgMultiplayerCoinBaselineTransfer.cs", "")
    currency = sources.get("EtgMultiplayerCurrency.cs", "")
    matches = [marker in sources.get(name, "").partition(start)[2].partition(end)[0]
               for name, shapes in COIN_HOST_CUT_SHAPES.items() for start, end, marker in shapes]
    cut = transfer.partition("private bool TryAdvanceHostCoinCut(")[2].partition(
        "private void QueueCoinBaseline(")[0]
    queue = transfer.partition("private void QueueCoinBaseline(")[2].partition(
        "private void TickCoinBaselineTransfers(")[0]
    state = "unrecognized"
    if ("TryAdvanceHostCoinCut" not in transfer and "private void QueueCoinBaseline(" in transfer
            and "BuildCoinRemove(pair.Key, coinTerminals.RevisionOf(pair.Key), 1)" in currency):
        state = "original_host_capacity_without_cut"
    elif (all(matches) and "new CoinBaselineWire.Snapshot(" in cut
          and cut.index("new CoinBaselineWire.Snapshot(") < cut.index("coinTerminals.CompactBehindCut(")
          and "coinBaselineDeliveries.TryGetValue(" in queue
          and queue.index("TryAdvanceHostCoinCut();") < queue.index("coinBaselineDeliveries.TryGetValue(")):
        admissions = [currency.partition(start)[2].partition(end)[0] for start, end in (
            ("private void RegisterHostWorldCoin(", "public static bool CurrencyPickupPrefix("),
            ("private void HandleCoinAnnounce(", "private bool PruneAnnounceKeys("))]
        if all("if (!coinTerminals.MarkGrounded(" in body and
               body.index("TryAdvanceHostCoinCut();") < body.index("if (!coinTerminals.MarkGrounded(")
               < body.index("nextCoinId++;") for body in admissions):
            state = "complete_host_cut_and_immutable_remove_retry_only"
    return {"ruleVersion": 1, "state": state, "verificationCeiling": "source_evidence",
            "scope": "Host full-ledger cut with complete grounded identity validation, immutable peer snapshots, monotonic allocation and removal retries only. Native pickup refusal, expiry/floor settlement, real delivery, pooling and full mechanism inventory remain open."}


COIN_PICKUP_SHAPES = (
    "if (plugin == null || !plugin.sessionStarted || __instance == null) return true;",
    "if (__instance.IsMetaCurrency) return true;",
    "player == null || gm == null || gm.IsFoyer || gm.IsLoadingLevel",
    "plugin.pendingStartSeen || plugin.followLoadTimer >= 0f",
    "plugin.ObserveWorldCoin(__instance);",
    "if (!plugin.coinIdByObject.TryGetValue(__instance.GetInstanceID(), out coinId))\n"
    "                {\n                    plugin.ResetCoinPickupLatch(__instance);\n"
    "                    return false;\n                }",
    "!ReferenceEquals(coin.pickup, __instance) || coin.phase != CoinPhaseGrounded",
    "coin.floor != (plugin.IsClient ? plugin.myFloor : plugin.hostFloorCounter)",
    "if (player != gm.PrimaryPlayer)\n            {\n"
    "                plugin.ResetCoinPickupLatch(__instance);\n                return false;\n            }",
    "plugin.BeginLocalCoinClaim(coin, player);",
    "plugin.GrantTeamIncome(coin, 0, 0u, default(PeerHandle));",
    "if (!plugin.coinTerminals.IsTerminal(coinId) && coin.pickup != null)\n"
    "                    plugin.ResetCoinPickupLatch(coin.pickup);",
)


def coin_pickup_state(currency):
    currency = currency.replace("\r\n", "\n")
    body = currency.partition("public static bool CurrencyPickupPrefix(")[2].partition(
        "public static void CurrencyPickupPostfix(")[0]
    original = "if (!plugin.coinIdByObject.TryGetValue(__instance.GetInstanceID(), out coinId)) return true;"
    state = "unrecognized"
    if original in body:
        state = "original_unregistered_native_credit_bypass"
    elif all(marker in body for marker in COIN_PICKUP_SHAPES):
        order = [body.index(marker) for marker in COIN_PICKUP_SHAPES]
        if order == sorted(order) and "return true;" not in body[body.index("GameManager gm ="):]:
            state = "registered_team_pickup_and_retry_only"
    return {"ruleVersion": 1, "state": state, "verificationCeiling": "source_evidence",
            "scope": "Ordinary session coin pickup requires observed registration and exact current-floor grounded identity, host team commit or client claim, with latch retry on refusal. Meta and no-session native exceptions retained. Expiry/floor terminal refusal, all source authority, native collision/pooling and full inventory remain open."}


COIN_EXPIRY_SHAPES = {
    "EtgMultiplayerCurrency.cs": (
        ("private void TickCurrency(", "private void RetireCoinView(", "TryExpireWorldCoin(coin, true);"),
        ("private void TickCurrency(", "private void RetireCoinView(",
         "if (flight.coin.pickup == null) { RetireCoinView(flight.coin); coinFlights.RemoveAt(i); continue; }"),
        ("private void TickCurrency(", "private void RetireCoinView(",
         "if (!coinIdByObject.TryGetValue(flight.coin.pickup.GetInstanceID(), out viewOwner)\n"
         "                    || viewOwner != flight.coin.coinId)\n"
         "                {\n                    RetireCoinView(flight.coin);\n"
         "                    coinFlights.RemoveAt(i);\n                    continue;\n                }"),
        ("private void RetireCoinView(", "private bool TryExpireWorldCoin(", "&& owner == coin.coinId)"),
        ("private void RetireCoinView(", "private bool TryExpireWorldCoin(", "if (pair.Value == coin.coinId)"),
        ("private void RetireCoinView(", "private bool TryExpireWorldCoin(",
         "foreach (int key in stale) coinIdByObject.Remove(key);"),
    ("private bool TryExpireWorldCoin(", "private void ResetIncomeState(",
     "bool complete = coinTerminals.MarkTerminal(coin.coinId, CoinTerminalState.Expired, 0UL)\n"
     "                || coinTerminals.IsTerminal(coin.coinId);"),
    ("private bool TryExpireWorldCoin(", "private void ResetIncomeState(",
     "coin.phase = CoinPhaseExpired;\n            RetireCoinView(coin);\n            if (!complete)"),
    ("private bool TryExpireWorldCoin(", "private void ResetIncomeState(",
     "pendingCoinExpirations.Add(coin.coinId)"),
    ("private bool TryExpireWorldCoin(", "private void ResetIncomeState(",
     "coinBaselineDeliveries.Clear();\n                return false;"),
    ("private bool TryExpireWorldCoin(", "private void ResetIncomeState(",
     "pendingCoinExpirations.Remove(coin.coinId);\n            worldCoins.Remove(coin.coinId);"),
    ("private bool TryExpireWorldCoin(", "private void ResetIncomeState(",
     "if (announce && coin.floor == hostFloorCounter\n"
     "                && coinTerminals.TryGet(coin.coinId, out state, out revision) && state == CoinTerminalState.Expired)"),
    ("private void WorldCoinReset(", "private void ClearWorldCoins(",
     "foreach (CoinFlight flight in coinFlights) RetireCoinView(flight.coin);"),
    ("private void WorldCoinReset(", "private void ClearWorldCoins(", "pendingCoinExpirations.Clear();"),
    ("private void WorldCoinReset(", "private void ClearWorldCoins(", "coinRemoveResends.Clear();"),
    ("private void ClearWorldCoins(", "private void InstallLocalIncomeBaseline(",
     "if (hosting)\n            {\n                foreach (WorldCoin coin in new List<WorldCoin>(worldCoins.Values))\n"
     "                    TryExpireWorldCoin(coin, false);"),
    ("private void ClearWorldCoins(", "private void InstallLocalIncomeBaseline(",
     "foreach (CoinFlight flight in coinFlights) RetireCoinView(flight.coin);"),
    ("private void ClearWorldCoins(", "private void InstallLocalIncomeBaseline(",
     "else WorldCoinReset();\n            coinRemoveResends.Clear();\n"
     "            coinBaselineDeliveries.Clear();\n            clientClaims.Clear();"),
    ),
    "EtgMultiplayerCoinBaselineTransfer.cs": (
    ("private bool TryAdvanceHostCoinCut(", "private void QueueCoinBaseline(",
     "if (pendingCoinExpirations.Count != 0) return false;"),
    ("private void QueueCoinBaseline(", "private void TickCoinBaselineTransfers(",
     "if (pendingCoinExpirations.Count != 0) return;"),
    ("private void TickCoinBaselineTransfers(", "private void HandleCoinBaselineChunk(",
     "if (pendingCoinExpirations.Count != 0) return;"),
    ),
}


def coin_expiry_state(sources):
    sources = {name: text.replace("\r\n", "\n") for name, text in sources.items()}
    currency = sources.get("EtgMultiplayerCurrency.cs", "")
    matches = [marker in sources.get(name, "").partition(start)[2].partition(end)[0]
               for name, shapes in COIN_EXPIRY_SHAPES.items() for start, end, marker in shapes]
    body = currency.partition("private bool TryExpireWorldCoin(")[2].partition("private void ResetIncomeState(")[0]
    state = "unrecognized"
    if ("TryExpireWorldCoin" not in currency and "private void TickCurrency(" in currency
            and "coinTerminals.MarkTerminal(coin.coinId, CoinTerminalState.Expired, 0UL);" in currency):
        state = "original_unchecked_expiry_and_floor_retirement"
    elif (all(matches) and body.index("return false;") < body.index("worldCoins.Remove(")
          < body.index("HostAnnounceCoinRemoval(")):
        state = "confirmed_expiry_and_identity_safe_retirement_only"
    return {"ruleVersion": 1, "state": state, "verificationCeiling": "source_evidence",
            "scope": "Host expiry retains refused terminal metadata and holds snapshots, client floor cleanup does not invent authority, and owned native views/retries are retired. Exhausted namespaces remain held until authoritative recovery or branch reset. Native lifetime/timing, all currency sources, other mechanisms and isolated acceptance remain open."}


COIN_CAUSALITY_SHAPES = (
    ("public bool CanInstallTerminal(", "public bool InstallTerminal(",
     "if (record.State == CoinTerminalState.Grounded) return revision > record.Revision;"),
    ("public bool InstallTerminal(", "private bool CanAllocateRevision(",
     "if (found && record.State == CoinTerminalState.Grounded && revision <= record.Revision) return false;"),
    ("public bool TryPrepareBaseline(", "public void InstallPreparedBaseline(",
     "if (found && prior.State == CoinTerminalState.Grounded\n"
     "                    && incoming.State != CoinTerminalState.Grounded && incoming.Revision <= prior.Revision) return false;"),
)


def coin_causality_state(income):
    income = income.replace("\r\n", "\n")
    bodies = [income.partition(start)[2].partition(end)[0] for start, end, _ in COIN_CAUSALITY_SHAPES]
    matches = [marker in body for body, (_, _, marker) in zip(bodies, COIN_CAUSALITY_SHAPES)]
    state = "unrecognized"
    if (matches[0] and not any(matches[1:]) and "record.State = state;" in bodies[1]
            and "candidate.records[incoming.CoinId] = installed;" in bodies[2]):
        state = "original_terminal_writes_without_grounded_order"
    elif (all(matches) and bodies[1].index(COIN_CAUSALITY_SHAPES[1][2]) < bodies[1].index("record.State = state;")
          and bodies[2].index(COIN_CAUSALITY_SHAPES[2][2])
          < bodies[2].index("candidate.records[incoming.CoinId] = installed;")
          < bodies[2].index("uint cut = Math.Max(")):
        state = "grounded_to_terminal_causality_only"
    return {"ruleVersion": 1, "state": state, "verificationCeiling": "source_evidence",
            "scope": "Direct terminal import and cloned baseline validation reject a terminal revision not newer than the known grounded revision, before mutation or cut reclamation. Provisional-terminal correction is distinct. Runtime namespace rollover, native acceptance and full recovery coverage remain open."}


COIN_NAMESPACE_SHAPES = {
    "EtgMultiplayerCoinNamespace.cs": (
        ("private byte[] StampCoinPacket(", "private static bool UnpackCoinPacket(",
         "generation == 0 ? coinNamespace : generation"),
        ("private static bool UnpackCoinPacket(", "private static bool IsCompleteCoinPacket(",
         "packet[5] != ProtocolRevision"),
        ("private static bool UnpackCoinPacket(", "private static bool IsCompleteCoinPacket(",
         "if (generation == 0) return false;"),
        ("private static bool IsCompleteCoinPacket(", "private bool AcceptCoinPacket(",
         "packet.Length == size + 8 && packet[5] == ProtocolRevision"),
        ("private bool AcceptCoinPacket(", "private bool TryRolloverHostCoins(",
         "if (acknowledgement || generation == coinNamespace) return true;"),
        ("private bool AcceptCoinPacket(", "private bool TryRolloverHostCoins(",
         "if (peer != null) QueueCoinBaseline(peer);"),
        ("private bool AcceptCoinPacket(", "private bool TryRolloverHostCoins(",
         "if (generation < coinNamespace)"),
        ("private bool AcceptCoinPacket(", "private bool TryRolloverHostCoins(",
         "commit.CommitSeq <= wallet.InMemoryAppliedCommit\n"
         "                    && commit.CumulativeEarned <= wallet.InMemoryAppliedEarned"),
        ("private bool AcceptCoinPacket(", "private bool TryRolloverHostCoins(",
         "SendIncomeAck(commit.CommitSeq, WalletAckState());\n                    return false;"),
        ("private bool TryRolloverHostCoins(", "\n    }\n}",
         "!coinTerminals.RevisionExhausted || coinNamespace == ulong.MaxValue"),
        ("private bool TryRolloverHostCoins(", "\n    }\n}",
         "coinBaselineSequence == ulong.MaxValue || worldCoins.Count > 1024"),
        ("private bool TryRolloverHostCoins(", "\n    }\n}", "CoinTerminalLedger.CreateNamespace()"),
        ("private bool TryRolloverHostCoins(", "\n    }\n}", "coin.revision != record.Revision"),
        ("private bool TryRolloverHostCoins(", "\n    }\n}", "coin.floor != hostFloorCounter"),
        ("private bool TryRolloverHostCoins(", "\n    }\n}", "float.IsNaN(coin.position.x)"),
        ("private bool TryRolloverHostCoins(", "\n    }\n}", "if (!grounded.Contains(pair.Key)) return false;"),
        ("private bool TryRolloverHostCoins(", "\n    }\n}",
         "BuildCoinBaseline(replacement, coinNamespace + 1)"),
        ("private bool TryRolloverHostCoins(", "\n    }\n}",
         "coinTerminals.InstallPreparedBaseline(replacement);\n            coinNamespace++;"),
        ("private bool TryRolloverHostCoins(", "\n    }\n}", "pendingCoinExpirations.Clear();"),
        ("private bool TryRolloverHostCoins(", "\n    }\n}", "receipt.Revision = current == 0 ? 1u : current;"),
        ("private bool TryRolloverHostCoins(", "\n    }\n}", "for (int slot = 1; slot <= 3; slot++)"),
    ),
    "EtgMultiplayerIncome.cs": (
        ("internal static CoinTerminalLedger CreateNamespace(", "public ", "nextRevision = 2, CutRevision = 1"),
    ),
    "EtgMultiplayerCurrency.cs": (
        ("private void HandleCoinBaseline(", "private static bool ValidateLiveCoinBaselineRows(",
         "generation < coinNamespace"),
        ("private bool TryPrepareBaselineCoinState(", "private void InstallBaselineCoinState(",
         "installingCoinNamespace > coinNamespace\n                ? new CoinTerminalLedger() : coinTerminals"),
        ("private void InstallBaselineCoinState(", "private bool ApplyLiveCoinBaseline(",
         "coinNamespace = installingCoinNamespace;"),
        ("private void GrantTeamIncome(", "private ", "TryRolloverHostCoins();"),
        ("private void TickCurrency(", "private void RetireCoinView(", "TryRolloverHostCoins();"),
    ),
    "EtgMultiplayerCoinBaselineTransfer.cs": (
        ("private bool TryAdvanceHostCoinCut(", "private void QueueCoinBaseline(", "TryRolloverHostCoins();"),
        ("private void QueueCoinBaseline(", "private void TickCoinBaselineTransfers(", "TryRolloverHostCoins();"),
        ("private void TickCoinBaselineTransfers(", "private void HandleCoinBaselineChunk(", "TryRolloverHostCoins();"),
    ),
}


def coin_namespace_state(sources):
    sources = {name: text.replace("\r\n", "\n") for name, text in sources.items()}
    namespace = sources.get("EtgMultiplayerCoinNamespace.cs", "")
    matches = [marker in sources.get(name, "").partition(start)[2].partition(end)[0]
               for name, shapes in COIN_NAMESPACE_SHAPES.items() for start, end, marker in shapes]
    currency = sources.get("EtgMultiplayerCurrency.cs", "")
    handlers = ("Claim", "Result", "Grant", "GrantAck", "Spawn", "Remove", "Announce", "Adopt", "Ledger")
    guards = [("AcceptCoinPacket(ref packet" in currency.partition("private void HandleCoin" + name + "(")[2]
               .partition("\n        private ")[0]) for name in handlers]
    stamped = [("StampCoinPacket(packet)" in currency.partition("private byte[] BuildCoin" + name + "(")[2]
                .partition("\n        private ")[0])
               for name in ("Spawn", "Claim", "Grant", "Remove", "Ledger", "Announce", "Adopt", "Result")]
    state = "unrecognized"
    if (not namespace and "TryRolloverHostCoins" not in currency
            and "private bool CanAllocateRevision(" in sources.get("EtgMultiplayerIncome.cs", "")):
        state = "original_exhaustion_without_coin_namespace"
    elif (all(matches) and all(guards) and all(stamped)
          and namespace.index("new CoinBaselineWire.Snapshot(")
          < namespace.index("coinTerminals.InstallPreparedBaseline(replacement);")
          < namespace.index("coinNamespace++;")):
        state = "versioned_coin_namespace_replacement_only"
    return {"ruleVersion": 1, "state": state, "verificationCeiling": "source_evidence",
            "scope": "Explicit coin packet namespaces and complete replacement snapshots recover revision exhaustion without resetting income or recycling coin IDs. Old world events cannot mutate the new namespace; covered old grants only acknowledge income. Namespace/sequence exhaustion still refuses. Native execution, other identity counters, all source authority and full inventory remain open."}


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
        "private byte[] BuildCoinBaseline(")[0]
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
    protocol = sources.get("EtgMultiplayerProtocol.cs", "")
    namespaced = "AcceptCoinPacket(ref packet" in currency
    wire_ok = (any("public const byte Revision = " + str(version) + ";" in protocol for version in (125, 126, 127, 128, 129, 130, 131))
               if namespaced else "public const byte Revision = 124;" in protocol)
    state = "unrecognized"
    if ("private const int CoinGrantPacketSize = 61;" in currency
            and "private const int CoinLedgerPacketSize = 61;" in currency
            and "coinTerminals.MarkTerminal(commit.CoinId, CoinTerminalState.Collected, commit.CommitSeq);" in apply):
        state = "original_grant_terminal_revision_absent"
    elif (all(matches) and "private const int CoinGrantPacketSize = 65;" in currency
          and "private const int CoinLedgerPacketSize = 65;" in currency
          and wire_ok
          and "public uint TerminalRevision;" in sources.get("EtgMultiplayerIncome.cs", "").partition(
              "public struct IncomeCommit")[2].partition("public sealed class")[0]
          and "incomeLedger.TryCommit(" in host and "IncomeApplicator.Apply(" in apply
          and host.index("CanMarkTerminal(") < host.index("incomeLedger.TryCommit(")
          and apply.index("CanInstallTerminal(") < apply.index("IncomeApplicator.Apply(")):
        state = "authoritative_grant_revision_admission_only"
    return {"ruleVersion": 1, "state": state, "verificationCeiling": "source_evidence",
            "scope": "Grant/ledger terminal revision and pre-wallet admission only; production cut/capacity relief, authenticated delivery, native flight/wallet lifecycle and full inventory remain open"}


COIN_ADOPT_SHAPES = (
    ("private void HandleCoinAnnounce(", "private void HandleCoinAdopt(",
     "SendWorldPacket(BuildCoinAdopt(token, existing.CoinId, existing.Revision), connection.handle);"),
    ("private void HandleCoinAnnounce(", "private void HandleCoinAdopt(",
     "existing.SourceEventId == clientSource && existing.Ordinal == clientOrdinal"),
    ("private void HandleCoinAnnounce(", "private void HandleCoinAdopt(",
     "if (window.HasConfirmedCut && IsCoinTokenBefore(token, window.ConfirmedCut))"),
    ("private void HandleCoinAdopt(", "private byte[] BuildCoinAnnounce(",
     "if (revision != 0u || announced.adoptedCoinId != 0u) return;"),
    ("private void HandleCoinAdopt(", "private byte[] BuildCoinAnnounce(",
     "announced.adoptedCoinId != coinId || announced.adoptedRevision != revision"),
    ("private void HandleCoinAdopt(", "private byte[] BuildCoinAnnounce(",
     "registeredId == coinId && coinTerminals.TryGet(coinId, out state, out groundedRevision)"),
    ("private void HandleCoinAdopt(", "private byte[] BuildCoinAnnounce(",
     "if (!terminal && !installed) return;"),
    ("private void HandleCoinAdopt(", "private byte[] BuildCoinAnnounce(",
     "else if (announced.pickup != null && installed && !terminal)\n            {\n                announced.pickup.PreventPickup = false;\n                ResetCoinPickupLatch(announced.pickup);\n            }"),
)


def coin_adopt_state(currency):
    currency = currency.replace("\r\n", "\n")
    host = currency.partition("private void HandleCoinAnnounce(")[2].partition("private void HandleCoinAdopt(")[0]
    client = currency.partition("private void HandleCoinAdopt(")[2].partition("private byte[] BuildCoinAnnounce(")[0]
    matches = [marker in currency.partition(start)[2].partition(end)[0] for start, end, marker in COIN_ADOPT_SHAPES]
    state = "unrecognized"
    if ("announcedCoins.Remove(token);" in client and "coinTerminals.MarkGrounded(coinId, revision);" in client
            and "coinTerminals.RevisionOf(existingCoinId)" in host):
        state = "original_adopt_destroys_before_replica_and_forgets_receipt"
    elif (all(matches) and "window.Active[token] = rejected;" in host
          and "window.Active[token] = accepted;" in host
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
    builder = currency.partition("private byte[] BuildCoinBaseline(")[2].partition(
        "private void SendIncomeBaseline(")[0]
    sender = currency.partition("private void SendIncomeBaseline(")[2].partition(
        "private void HandleCoinSpawn(")[0]
    apply = currency.partition("private bool ApplyLiveCoinBaseline(")[2].partition(
        "private byte[] BuildCoinBaseline(")[0]
    protocol = sources.get("EtgMultiplayerProtocol.cs", "")
    namespaced = "replacingCoinNamespace" in currency
    if namespaced:
        prune = ("if (!replacingCoinNamespace && coinSnapshotApplying\n"
                 "                    && pair.Value.revision > coinSnapshotRevisionBoundary) continue;")
        wire_ok = (any("public const byte Revision = " + str(version) + ";" in protocol for version in (125, 126, 127, 128, 129, 130, 131))
                   and "at + 2 + coins * 36 + 8 == data.Length" in sources.get("EtgMultiplayerCoinBaselineWire.cs", "")
                   and "BitConverter.ToUInt64(data, data.Length - 8) != 0" in sources.get("EtgMultiplayerCoinBaselineWire.cs", ""))
    else:
        prune = "if (coinSnapshotApplying && pair.Value.revision > coinSnapshotRevisionBoundary) continue;"
        wire_ok = any("public const byte Revision = " + str(revision) + ";" in protocol
                      for revision in (123, 124))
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
          and prune in apply
          and "TickCoinBaselineTransfers(now);" in currency and "ResetCoinBaselineTransfers();" in currency
          and "if (IsClient) HandleCoinBaselineChunk(data);" in sources.get("EtgMultiplayerMod.cs", "")
          and "return CoinBaselineWire.Validate(data);" in sources.get("EtgMultiplayerMod.cs", "")
          and wire_ok):
        state = "bounded_complete_coin_snapshot_path_only"
    return {"ruleVersion": 1, "state": state, "verificationCeiling": "source_evidence",
            "scope": "Complete bounded coin snapshots, per-peer cursors, assembly digest and post-frontier prune only; production loss/timing, terminal capacity relief, grants/adopts, full inventory and native acceptance remain open"}


FLOOR_READINESS_SHAPES = (
    "floor != null && floor.epoch == sessionEpoch && floor.generation == myFloor\n"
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


FLOOR_DEADLINE_SHAPES = {
    "limits": ("private const byte MsgFloorDescriptor", "private void InstallFloorHooks", (
        "private const float ClientFloorWaitSeconds = 180f;",)),
    "admit": ("private void AcceptFloorDescriptor(", "private static bool SameFloorDestination(", (
        "BeginClientFloorWait(floor);",)),
    "gate": ("private bool ExplicitFloorRecoveryReady()", "private void BeginClientFloorWait(", (
        "return ClientFloorWaitAllowsReady()", FLOOR_READINESS_SHAPES[0])),
    "begin": ("private void BeginClientFloorWait(", "private bool ClientFloorWaitMatches()", (
        "clientFloorWait = floor;", "clientFloorWaitWire = wireSessionId;",
        "clientFloorWaitHost = manualPeer;", "clientFloorWaitSlot = mySlot;",
        "clientFloorWaitStartedAt = Time.realtimeSinceStartup;",
        "clientFloorNativeWaitStarted = clientFloorWaitFailed = false;")),
    "identity": ("private bool ClientFloorWaitMatches()", "private bool ClientFloorWaitExpired()", (
        "clientFloorWait != null && clientFloorWait == currentFloorDescriptor",
        "clientFloorWait.epoch == sessionEpoch && clientFloorWait.generation == myFloor",
        "clientFloorWaitWire == wireSessionId && clientFloorWaitHost.Equals(manualPeer)",
        "clientFloorWaitSlot == mySlot;")),
    "expiry": ("private bool ClientFloorWaitExpired()", "private bool ClientFloorWaitAllowsReady()", (
        "float elapsed = Time.realtimeSinceStartup - clientFloorWaitStartedAt;",
        "elapsed < 0f || float.IsNaN(elapsed) || float.IsInfinity(elapsed)",
        "elapsed >= ClientFloorWaitSeconds;")),
    "ready": ("private bool ClientFloorWaitAllowsReady()", "private void FailClientFloorWait()", (
        "return !clientFloorWaitFailed && (clientFloorWait == null",
        "|| (ClientFloorWaitMatches() && !ClientFloorWaitExpired()));")),
    "fail": ("private void FailClientFloorWait()", "private void ReleaseNetworkRestartInput()", (
        "clientFloorWaitFailed = true;", "pendingStartSeen = true;", "followLoadTimer = -1f;",
        'TraceFloorTransition(clientFloorNativeWaitStarted ? "native-timeout" : "admission-timeout", true);',
        "LeaveMultiplayerToMainMenu();")),
    "tick": ("private void TickExplicitFloor(", "private void HandleFloorReady(", (
        "if (clientFloorWaitFailed) return;",
        "if (!ClientFloorWaitMatches()) return;",
        "if (ClientFloorWaitExpired()) { FailClientFloorWait(); return; }",
        "if (!sessionStarted || currentFloorDescriptor == null) return;",
        "if (!ExplicitFloorRecoveryReady())",
        "clientFloorWait = null;\n                pendingStartSeen = false;",
        "if (!clientFloorNativeWaitStarted)\n            {\n"
        "                clientFloorNativeWaitStarted = true;\n"
        "                clientFloorWaitStartedAt = Time.realtimeSinceStartup;\n            }")),
    "reset": ("private void ResetFloorDescriptors()", "\n    }\n}", (
        "clientFloorWait = null;", "clientFloorNativeWaitStarted = clientFloorWaitFailed = false;")),
}


def floor_deadline_state(source):
    source = source.replace("\r\n", "\n")
    blocks = {key: source.partition(start)[2].partition(end)[0]
              for key, (start, end, _) in FLOOR_DEADLINE_SHAPES.items()}
    state = "unrecognized"
    if "private bool ClientFloorWaitExpired()" not in source:
        if ("if (!NativeFloorReady(clientLoadingFloor))" in blocks["tick"]
                and "clientNativeLoadLogAt = now + 5f;" in blocks["tick"]):
            state = "native_floor_wait_unbounded"
    elif all(marker in blocks[key] for key, (_, _, markers) in FLOOR_DEADLINE_SHAPES.items()
             for marker in markers):
        tick, fail = blocks["tick"], blocks["fail"]
        identity = tick.index("if (!ClientFloorWaitMatches()) return;")
        expiry = tick.index("if (ClientFloorWaitExpired())")
        lobby = tick.index("TickLobbyLoadBarrier();", expiry)
        cleared = tick.index("if (!sessionStarted || currentFloorDescriptor == null) return;", lobby)
        if (identity < expiry < lobby < cleared < tick.index("GameManager gm =")
                and tick.index("if (!ExplicitFloorRecoveryReady())") < tick.index("clientFloorWait = null;")
                and fail.index("clientFloorWaitFailed = true;") < fail.index("LeaveMultiplayerToMainMenu();")):
            state = "bounded_floor_attempt_native_acceptance_open"
    return {"ruleVersion": 1, "state": state, "verificationCeiling": "source_evidence",
            "scope": "Descriptor/wire/host/slot-bound admission and native deadlines; duplicates and retries "
                     "do not renew a phase, expiry requests session teardown and never Ready. Actual native "
                     "coroutine cancellation, menu completion, every route and isolated two-end acceptance "
                     "remain unverified."}


def build(out):
    inputs = json.loads((out / "inputs.json").read_text())
    if not all(r["matches"] for r in inputs["reuseAssemblyHashes"]):
        raise ValueError("Native export assembly identity is stale; regenerate into a new audit-owned export before review.")
    project = Path(inputs["project"])
    baseline = {r["path"]: r["sha256"] for r in inputs["files"]}
    db = connect(out)
    samples = json.loads((out / "sample-selection.json").read_text())
    anchors = {}

    def src(name):
        return review_source(project, baseline, "src/" + name)

    currency_source = src("EtgMultiplayerCurrency.cs")
    goop_source = src("EtgMultiplayerGoop.cs")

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
    weapon_review = weapon_states(review_source(project, baseline, weapons))
    states.update({"weapon_" + name: state for name, state in weapon_review["states"].items()})
    weapon_tick_review = weapon_tick_state({
        name: src(name) for name in WEAPON_TICK_SHAPES})
    states["weaponTickPresentation"] = weapon_tick_review["state"]
    bandwidth_review = bandwidth_state({
        name: (project / "src" / name).read_text(encoding="utf-8-sig") for name in BANDWIDTH_SHAPES})
    states["transportBandwidth"] = bandwidth_review["state"]
    goop_allocation_review = goop_allocation_state(
        goop_source)
    states["goopAllocation"] = goop_allocation_review["state"]
    audio_capture_review = audio_capture_state({
        name: (project / "src" / name).read_text(encoding="utf-8-sig")
        for name in AUDIO_CAPTURE_SHAPES if (project / "src" / name).exists()})
    states["authoredAudioCapture"] = audio_capture_review["state"]
    audio_owner_review = audio_owner_state({
        name: (project / "src" / name).read_text(encoding="utf-8-sig")
        for name in AUDIO_CAPTURE_SHAPES if (project / "src" / name).exists()})
    states["authoredAudioEnemyOwner"] = audio_owner_review["state"]
    audio_emitter_review = audio_emitter_state({
        name: (project / "src" / name).read_text(encoding="utf-8-sig")
        for name in set(AUDIO_CAPTURE_SHAPES) | set(AUDIO_OWNER_SHAPES) | set(AUDIO_EMITTER_SHAPES)
        if (project / "src" / name).exists()})
    states["authoredAudioEmitter"] = audio_emitter_review["state"]
    audio_quarantine_review = audio_quarantine_state(
        (project / "src/EtgMultiplayerAuthoredAudioCapture.cs").read_text(encoding="utf-8-sig"))
    states["authoredAudioQuarantine"] = audio_quarantine_review["state"]
    audio_listener_review = audio_listener_state(
        (project / "src/EtgMultiplayerAuthoredAudioCapture.cs").read_text(encoding="utf-8-sig"))
    states["authoredAudioListener"] = audio_listener_review["state"]
    audio_order_review = audio_order_state(
        (project / "src/EtgMultiplayerAuthoredAudioCapture.cs").read_text(encoding="utf-8-sig"))
    states["authoredAudioOrder"] = audio_order_review["state"]
    reliable_identity_review = reliable_identity_state(
        (project / "src/EtgMultiplayerReliableStream.cs").read_text(encoding="utf-8-sig"))
    states["reliableRequestIdentity"] = reliable_identity_review["state"]
    blank_payload_review = blank_payload_state(
        (project / "src/EtgMultiplayerBlanks.cs").read_text(encoding="utf-8-sig"))
    states["blankPayloadIdentity"] = blank_payload_review["state"]
    reliable_lifecycle_review = reliable_lifecycle_state(
        (project / "src/EtgMultiplayerReliableStream.cs").read_text(encoding="utf-8-sig"))
    states["reliableLifecycle"] = reliable_lifecycle_review["state"]
    blank_admission_review = blank_admission_state(
        (project / "src/EtgMultiplayerBlanks.cs").read_text(encoding="utf-8-sig"))
    states["blankAdmission"] = blank_admission_review["state"]
    journal_path = project / "src/EtgMultiplayerAuthoredAudioJournal.cs"
    audio_journal_review = audio_journal_state(
        (project / "src/EtgMultiplayerAuthoredAudioCapture.cs").read_text(encoding="utf-8-sig"),
        journal_path.read_text(encoding="utf-8-sig") if journal_path.exists() else "")
    states["authoredAudioJournal"] = audio_journal_review["state"]
    audio_transport_review = audio_transport_state({
        key: (project / "src" / name).read_text(encoding="utf-8-sig")
        if (project / "src" / name).exists() else "" for key, name in AUDIO_TRANSPORT_FILES.items()})
    states["authoredAudioTransport"] = audio_transport_review["state"]
    audio_playback_review = audio_playback_state({
        key: (project / "src" / name).read_text(encoding="utf-8-sig")
        if (project / "src" / name).exists() else "" for key, name in AUDIO_PLAYBACK_FILES.items()})
    states["authoredAudioPlayback"] = audio_playback_review["state"]
    audio_lifecycle_review = audio_lifecycle_state({
        key: (project / "src" / name).read_text(encoding="utf-8-sig")
        if (project / "src" / name).exists() else "" for key, name in AUDIO_PLAYBACK_FILES.items()})
    states["authoredAudioLifecycle"] = audio_lifecycle_review["state"]
    audio_lifecycle_order_review = audio_lifecycle_order_state({
        key: (project / "src" / name).read_text(encoding="utf-8-sig")
        if (project / "src" / name).exists() else "" for key, name in AUDIO_PLAYBACK_FILES.items()})
    states["authoredAudioLifecycleOrder"] = audio_lifecycle_order_review["state"]
    recovery_baseline_review = recovery_baseline_state(
        currency_source)
    states["recoveryIncomePrerequisites"] = recovery_baseline_review["state"]
    recovery_durability_review = recovery_durability_state({
        name: src(name) for name in RECOVERY_DURABILITY_SHAPES})
    states["recoveryIncomeDurability"] = recovery_durability_review["state"]
    recovery_journal_income_review = recovery_journal_income_state({
        name: src(name) for name in RECOVERY_JOURNAL_INCOME_FILES})
    states["recoveryJournalIncome"] = recovery_journal_income_review["state"]
    recovery_inventory_failure_sources = {
        name: (project / "src" / name).read_text(encoding="utf-8-sig") for name in RECOVERY_INVENTORY_FAILURE_FILES}
    recovery_inventory_failure_review = recovery_inventory_failure_state(recovery_inventory_failure_sources)
    states["recoveryInventoryFailure"] = recovery_inventory_failure_review["state"]
    goop_player_step_review = goop_player_step_state(
        goop_source)
    states["goopPlayerStep"] = goop_player_step_review["state"]
    receive_admission_review = receive_admission_state(
        (project / "src/EtgMultiplayerMod.cs").read_text(encoding="utf-8-sig"))
    states["receiveAdmission"] = receive_admission_review["state"]
    recovery_coin_review = recovery_coin_state(
        currency_source)
    states["recoveryLiveCoins"] = recovery_coin_review["state"]
    coin_identity_review = recovery_coin_identity_state(
        currency_source)
    states["recoveryCoinIdentity"] = coin_identity_review["state"]
    floor_readiness_review = floor_readiness_state(
        (project / "src/EtgMultiplayerFloors.cs").read_text(encoding="utf-8-sig"),
        (project / mod).read_text(encoding="utf-8-sig"))
    states["floorClientReadiness"] = floor_readiness_review["state"]
    floor_deadline_review = floor_deadline_state(
        (project / "src/EtgMultiplayerFloors.cs").read_text(encoding="utf-8-sig"))
    states["floorDeadline"] = floor_deadline_review["state"]
    coin_terminal_review = coin_terminal_state(
        currency_source,
        (project / "src/EtgMultiplayerIncome.cs").read_text(encoding="utf-8-sig"))
    states["recoveryCoinTerminal"] = coin_terminal_review["state"]
    coin_admission_review = coin_admission_state(
        currency_source)
    states["recoveryCoinAdmission"] = coin_admission_review["state"]
    coin_order_review = coin_order_state(
        currency_source)
    states["recoveryCoinOrder"] = coin_order_review["state"]
    coin_snapshot_review = coin_snapshot_state({
        name: src(name)
        for name in (*COIN_SNAPSHOT_SHAPES, "EtgMultiplayerCurrency.cs",
                     "EtgMultiplayerMod.cs", "EtgMultiplayerProtocol.cs")
        if (project / "src" / name).exists()})
    states["recoveryCoinSnapshot"] = coin_snapshot_review["state"]
    coin_adopt_review = coin_adopt_state(currency_source)
    states["recoveryCoinAdopt"] = coin_adopt_review["state"]
    coin_grant_review = coin_grant_state({name: src(name)
                                         for name in (*COIN_GRANT_SHAPES, "EtgMultiplayerProtocol.cs")})
    states["recoveryCoinGrant"] = coin_grant_review["state"]
    coin_capacity_review = coin_capacity_state(
        currency_source,
        (project / "src/EtgMultiplayerIncome.cs").read_text(encoding="utf-8-sig"))
    states["recoveryCoinCapacity"] = coin_capacity_review["state"]
    coin_host_cut_review = coin_host_cut_state({
        name: src(name) for name in COIN_HOST_CUT_SHAPES
        if (project / "src" / name).exists()})
    states["recoveryCoinHostCut"] = coin_host_cut_review["state"]
    coin_pickup_review = coin_pickup_state(
        currency_source)
    states["recoveryCoinPickup"] = coin_pickup_review["state"]
    coin_expiry_review = coin_expiry_state({
        name: src(name) for name in COIN_EXPIRY_SHAPES})
    states["recoveryCoinExpiry"] = coin_expiry_review["state"]
    coin_causality_review = coin_causality_state(
        (project / "src/EtgMultiplayerIncome.cs").read_text(encoding="utf-8-sig"))
    states["recoveryCoinCausality"] = coin_causality_review["state"]
    coin_namespace_review = coin_namespace_state({
        name: src(name) for name in COIN_NAMESPACE_SHAPES
        if (project / "src" / name).exists()})
    states["recoveryCoinNamespace"] = coin_namespace_review["state"]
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
        ("pose_remove", session, "ghosts.Remove(slot);\n            ghostIdentity.Remove(slot);\n"
         "            RemoveRemoteTarget(slot);\n            RetirePlayerShotPeer(removed);\n"
         "            if (ghost != null) UnityEngine.Object.Destroy(ghost);"),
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
        if "wallet.AdoptBaseline(" in marker and "wallet.AdoptPendingBaseline(" in currency_source:
            marker = marker.replace("wallet.AdoptBaseline(", "wallet.AdoptPendingBaseline(")
        if index == 7 and recovery_baseline_review["state"] == "original_partial_install_before_ready":
            continue
        ev("recovery_income_" + str(index), "src/EtgMultiplayerCurrency.cs", marker.splitlines()[0])
    for name, markers in RECOVERY_DURABILITY_SHAPES.items():
        for index, marker in enumerate(markers):
            if marker in src(name):
                ev("recovery_durable_" + name + "_" + str(index), "src/" + name, marker.splitlines()[0])
    if recovery_journal_income_review["state"] == "snapshot_applied_income_cut_native_acceptance_open":
        for index, marker in enumerate(RECOVERY_JOURNAL_INCOME_SHAPES):
            ev("recovery_journal_income_" + str(index), "src/EtgMultiplayerRecoveryJournal.cs", marker)
        ev("recovery_journal_income_format", "src/EtgMultiplayerRecoveryState.cs",
           "private const ushort ClientJournalFormat = 11;")
        if recovery_commit_shape(recovery_inventory_failure_sources):
            for key, (name, _, _, markers) in recovery_commit_shapes(recovery_inventory_failure_sources).items():
                for index, marker in enumerate(markers):
                    ev("recovery_journal_income_commit_" + key + "_" + str(index), "src/" + name, marker)
    else:
        ev("recovery_journal_income_original", "src/EtgMultiplayerRecoveryJournal.cs",
           "private ClientRecoveryJournal CaptureClientJournal()")
    if recovery_inventory_failure_review["state"] == "partial_inventory_refused_actor_quarantined_native_acceptance_open":
        for key, (name, _, _, markers) in recovery_inventory_failure_shapes(recovery_inventory_failure_sources).items():
            for index, marker in enumerate(markers):
                ev("recovery_inventory_failure_" + key + "_" + str(index), "src/" + name, marker)
    else:
        ev("recovery_inventory_failure_original", "src/EtgMultiplayerRecoveryState.cs",
           "private void ApplyRecoveryInventory(")
    if goop_player_step_review["state"] == "player_step_lifetime_host_only_native_acceptance_open":
        for key, (_, _, markers) in GOOP_PLAYER_STEP_SHAPES.items():
            for index, marker in enumerate(markers):
                ev("goop_player_step_" + key + "_" + str(index), "src/EtgMultiplayerGoop.cs", marker)
    else:
        ev("goop_player_step_original", "src/EtgMultiplayerGoop.cs",
           "public static bool GoopProcessActorPrefix(")
    if receive_admission_review["state"] == "fair_receive_capacity_reserved_native_acceptance_open":
        for key, (_, _, markers) in RECEIVE_ADMISSION_SHAPES.items():
            for index, marker in enumerate(markers):
                ev("receive_admission_" + key + "_" + str(index), "src/EtgMultiplayerMod.cs", marker)
    else:
        ev("receive_admission_original", "src/EtgMultiplayerMod.cs", "private void PumpReceive()")
    for index, marker in enumerate(RECOVERY_COIN_SHAPES):
        if marker in currency_source:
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
    if floor_deadline_review["state"] == "bounded_floor_attempt_native_acceptance_open":
        for key, (_, _, markers) in FLOOR_DEADLINE_SHAPES.items():
            for index, marker in enumerate(markers):
                ev("floor_deadline_" + key + "_" + str(index), "src/EtgMultiplayerFloors.cs", marker)
    else:
        ev("floor_deadline_original", "src/EtgMultiplayerFloors.cs", "private void TickExplicitFloor(")
    for index, marker in enumerate(COIN_TERMINAL_SHAPES):
        relative = "src/EtgMultiplayerCurrency.cs" if index == 0 else "src/EtgMultiplayerIncome.cs"
        if marker in review_source(project, baseline, relative).replace("\r\n", "\n"):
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
    ev("coin_snapshot_builder", "src/EtgMultiplayerCurrency.cs", "private byte[] BuildCoinBaseline(")
    ev("coin_adopt_handler", "src/EtgMultiplayerCurrency.cs", "private void HandleCoinAdopt(byte[] packet)")
    ev("coin_grant_handler", "src/EtgMultiplayerCurrency.cs", "private void HandleCoinGrant(byte[] packet)")
    ev("coin_capacity_install", "src/EtgMultiplayerCurrency.cs", "private void InstallBaselineCoinState(")
    ev("coin_host_cut_queue", "src/EtgMultiplayerCoinBaselineTransfer.cs", "private void QueueCoinBaseline(")
    ev("coin_pickup_entry", "src/EtgMultiplayerCurrency.cs", "public static bool CurrencyPickupPrefix(")
    ev("coin_expiry_entry", "src/EtgMultiplayerCurrency.cs", "private void ClearWorldCoins(")
    ev("coin_causality_direct", "src/EtgMultiplayerIncome.cs", "public bool InstallTerminal(")
    ev("coin_causality_baseline", "src/EtgMultiplayerIncome.cs", "public bool TryPrepareBaseline(")
    ev("coin_namespace_baseline", "src/EtgMultiplayerCurrency.cs", "private void HandleCoinBaseline(")
    if coin_namespace_review["state"] == "versioned_coin_namespace_replacement_only":
        for name, shapes in COIN_NAMESPACE_SHAPES.items():
            for index, (_, _, marker) in enumerate(shapes):
                ev("coin_namespace_" + name + str(index), "src/" + name, marker)
    if audio_emitter_review["state"] == "emitter_lifetime_lease_only_transport_open":
        for name, shapes in AUDIO_EMITTER_SHAPES.items():
            for index, (_, _, marker) in enumerate(shapes):
                ev("audio_emitter_" + name + str(index), "src/" + name, marker)
    else:
        ev("audio_emitter_original", "src/EtgMultiplayerAuthoredAudioCapture.cs",
           "private AuthoredAudioObservation[] CopyAuthoredAudioEnemyObservations(")
    if audio_listener_review["state"] == "listener_callback_audio_boundary_only_transport_open":
        for index, (_, _, marker) in enumerate(AUDIO_LISTENER_SHAPES):
            ev("audio_listener_" + str(index), "src/EtgMultiplayerAuthoredAudioCapture.cs", marker)
    else:
        ev("audio_listener_original", "src/EtgMultiplayerAuthoredAudioCapture.cs",
           "for (byte site = 1; site <= 3; site++)")
    if audio_journal_review["state"] == "bounded_capture_handoff_only_transport_open":
        for index, (file, _, _, marker) in enumerate(AUDIO_JOURNAL_SHAPES):
            path = "src/EtgMultiplayerAuthoredAudio" + ("Capture" if file == "capture" else "Journal") + ".cs"
            ev("audio_journal_" + str(index), path, marker)
    else:
        ev("audio_journal_original", "src/EtgMultiplayerAuthoredAudioCapture.cs",
           "private const int AuthoredAudioObservationCapacity = 256;")
    if audio_transport_review["state"] == "bounded_peer_storage_only_playback_open":
        transport_sources = {"protocol": (project / "src/EtgMultiplayerProtocol.cs").read_text(encoding="utf-8-sig")}
        for index, (file, _, _, marker) in enumerate(audio_transport_shapes(transport_sources)):
            ev("audio_transport_" + str(index), "src/" + AUDIO_TRANSPORT_FILES[file], marker)
    else:
        ev("audio_transport_original", "src/EtgMultiplayerAuthoredAudioCapture.cs",
           "private AuthoredAudioJournal<AuthoredAudioObservation>")
    if audio_playback_review["state"] == "bounded_playback_native_acceptance_open":
        for index, (file, _, _, marker) in enumerate(AUDIO_PLAYBACK_SHAPES + AUDIO_PLAYBACK_SCOPE_SHAPES):
            ev("audio_playback_" + str(index), "src/" + AUDIO_PLAYBACK_FILES[file], marker)
    else:
        ev("audio_playback_original", "src/EtgMultiplayerAuthoredAudioDelivery.cs",
           "internal sealed class AuthoredAudioDeliveryInbox")
    if audio_lifecycle_review["state"] == "bounded_emitter_lifecycle_native_acceptance_open":
        for index, (file, _, _, marker) in enumerate(AUDIO_LIFECYCLE_SHAPES):
            ev("audio_lifecycle_" + str(index), "src/" + AUDIO_PLAYBACK_FILES[file], marker)
    else:
        ev("audio_lifecycle_original", "src/EtgMultiplayerAuthoredAudioPlayback.cs",
           "private void TickAuthoredAudioPlayback(")
    ev("audio_lifecycle_order_barrier", "src/EtgMultiplayerAuthoredAudioTransport.cs",
       AUDIO_LIFECYCLE_ORDER_BARRIER
       if audio_lifecycle_order_review["state"] == "pending_event_position_barrier_native_acceptance_open"
       else "private void TickAuthoredAudioEmitterLifecycle(")
    if audio_order_review["state"] == "invocation_ordered_observations_only_transport_open":
        for index, (_, _, marker) in enumerate(AUDIO_ORDER_SHAPES):
            ev("audio_order_" + str(index), "src/EtgMultiplayerAuthoredAudioCapture.cs", marker)
    else:
        ev("audio_order_original", "src/EtgMultiplayerAuthoredAudioCapture.cs", "sequence = ++authoredAudioSequence")
    if audio_quarantine_review["state"] == "client_quarantine_source_suppression_only":
        for index, (_, _, marker) in enumerate(AUDIO_QUARANTINE_SHAPES):
            ev("audio_quarantine_" + str(index), "src/EtgMultiplayerAuthoredAudioCapture.cs", marker)
    else:
        ev("audio_quarantine_original", "src/EtgMultiplayerAuthoredAudioCapture.cs",
           "uint playingId = AkSoundEngine.PostEvent(eventName, emitter);")
    if reliable_identity_review["state"] == "retained_request_identity_only":
        for index, (_, _, marker) in enumerate(RELIABLE_IDENTITY_SHAPES):
            ev("reliable_identity_" + str(index), "src/EtgMultiplayerReliableStream.cs", marker)
    else:
        ev("reliable_identity_original", "src/EtgMultiplayerReliableStream.cs",
           "Dictionary<ulong, byte> decided")
    if blank_payload_review["state"] == "blank_semantic_payload_hash_only":
        for index, marker in enumerate(BLANK_PAYLOAD_SHAPES):
            ev("blank_payload_" + str(index), "src/EtgMultiplayerBlanks.cs", marker)
    else:
        ev("blank_payload_original", "src/EtgMultiplayerBlanks.cs",
           "for (int i = 6; i < 24 && i < packet.Length; i++)")
    if reliable_lifecycle_review["state"] == "bounded_immutable_lifecycle_only":
        for index, (_, _, marker) in enumerate(RELIABLE_LIFECYCLE_SHAPES):
            ev("reliable_lifecycle_" + str(index), "src/EtgMultiplayerReliableStream.cs", marker)
    else:
        ev("reliable_lifecycle_original", "src/EtgMultiplayerReliableStream.cs",
           "if (seq >= terminalPrefix + (ulong)GapWindow)")
    if blank_admission_review["state"] == "retry_safe_blank_admission_only":
        for index, (_, _, marker) in enumerate(BLANK_ADMISSION_SHAPES):
            ev("blank_admission_" + str(index), "src/EtgMultiplayerBlanks.cs", marker)
    else:
        ev("blank_admission_original", "src/EtgMultiplayerBlanks.cs",
           "relayLedger.Abort((ulong)sequence, BlankPayloadHash(packet));")
    if coin_causality_review["state"] == "grounded_to_terminal_causality_only":
        for index, (_, _, marker) in enumerate(COIN_CAUSALITY_SHAPES):
            ev("coin_causality_" + str(index), "src/EtgMultiplayerIncome.cs", marker)
    if coin_expiry_review["state"] == "confirmed_expiry_and_identity_safe_retirement_only":
        for name, shapes in COIN_EXPIRY_SHAPES.items():
            for index, (start, end, marker) in enumerate(shapes):
                ev("coin_expiry_" + name + str(index), "src/" + name, marker)
    else:
        ev("coin_expiry_original", "src/EtgMultiplayerCurrency.cs",
           "coinTerminals.MarkTerminal(coin.coinId, CoinTerminalState.Expired, 0UL);")
    if coin_pickup_review["state"] == "registered_team_pickup_and_retry_only":
        for index, marker in enumerate(COIN_PICKUP_SHAPES):
            ev("coin_pickup_" + str(index), "src/EtgMultiplayerCurrency.cs", marker)
    else:
        ev("coin_pickup_original", "src/EtgMultiplayerCurrency.cs",
           "if (!plugin.coinIdByObject.TryGetValue(__instance.GetInstanceID(), out coinId)) return true;")
    if coin_host_cut_review["state"] == "complete_host_cut_and_immutable_remove_retry_only":
        for name, shapes in COIN_HOST_CUT_SHAPES.items():
            for index, (start, end, marker) in enumerate(shapes):
                ev("coin_host_cut_" + name + str(index), "src/" + name, marker)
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
    finding("F32-recovery-coin-host-cut", 32, coin_host_cut_review["state"], "Complete host coin cut",
        [key for key in anchors if key.startswith("coin_host_cut_")], "high", coin_host_cut_review["scope"],
        "Execute full host ledger reclamation, all-peer replacement, actual enveloped transfer/receiver, native and announcement admission, immutable removal retries, invalid complete proof and identity exhaustion.",
        "A locally frozen cut is not evidence of remote receipt. Host native refusal and expiry/floor settlement remain separate; no native or full mechanism closure.")
    finding("F33-recovery-coin-pickup", 33, coin_pickup_review["state"], "Registered team coin pickup",
        [key for key in anchors if key.startswith("coin_pickup_")], "high", coin_pickup_review["scope"],
        "Execute actual prefix through observation, host admission and wallet commit or client announcement/claim. Refuse capacity, exhausted IDs/revisions, stale object/floor/phase and ghost touches while preserving retry and native exceptions.",
        "This closes the unregistered native-credit fallback only. Native collision, all currency-source authority, expiry/floor terminal settlement and full mechanism coverage still require separate evidence.")
    finding("F34-recovery-coin-expiry", 34, coin_expiry_review["state"], "Confirmed coin lifecycle retirement",
        [key for key in anchors if key.startswith("coin_expiry_")], "high", coin_expiry_review["scope"],
        "Execute actual expiry and flight-null tick statements, terminal refusal and retry, snapshot hold, host/client floor clear, branch reset, immutable collected authority and native identity reuse exceptions.",
        "Destroying a view does not authorize a terminal. An exhausted revision is not restarted locally. Source and fixture evidence do not prove Unity lifetime, runtime recovery or full synchronization.")
    finding("F35-recovery-coin-causality", 35, coin_causality_review["state"], "Grounded to terminal revision order",
        [key for key in anchors if key.startswith("coin_causality_")], "high", coin_causality_review["scope"],
        "Execute lower, equal and newer Collected/Expired imports directly and through the chunk receiver; preserve wallet, live view and ledger on refusal, including cuts hiding conflicts, exhausted counters, full capacity and provisional-terminal exceptions.",
        "Rejecting stale terminal authority does not implement an exhausted namespace rollover or prove native timing. No whole recovery group or semantic inventory item is closed.")
    finding("F36-recovery-coin-namespace", 36, coin_namespace_review["state"], "Versioned coin namespace replacement",
        [key for key in anchors if key.startswith("coin_namespace_")], "high", coin_namespace_review["scope"],
        "Execute actual host recovery entries, immutable all-peer snapshots, partial/lost transfer, old-event and old-grant handling, pending expiry, live view preservation, native retry, exact wire incompatibility and exhausted namespace refusal.",
        "A replacement coin namespace is not an income reset, recycled coin ID or remote receipt. Offline source and fixture proofs do not close native acceptance or the full recovery group.")
    finding("F37-authored-audio-emitter", 37, audio_emitter_review["state"], "Authored audio emitter lifetime",
        [key for key in anchors if key.startswith("audio_emitter_")], "high", audio_emitter_review["scope"],
        "Execute pre/post-native and retained-record lifecycle changes, same object/playing ID reuse, replacement component, independent/shared emitters, inactive and failed attachment, and bounded ring saturation.",
        "Unity lifecycle callbacks are exercised with explicit stand-ins, not native Unity or Wwise execution. Diagnostic capture is not a reliable outbox, remote emitter mapping, active playback recovery or per-item closure.")
    finding("F38-authored-audio-quarantine", 38, audio_quarantine_review["state"], "Quarantined native actor audio",
        [key for key in anchors if key.startswith("audio_quarantine_")], "high", audio_quarantine_review["scope"],
        "Execute all three installed hooks with root and child sources, disabled/destroyed marker, reparenting, role changes, pre-session client, custom emitter and host/offline/unmarked exceptions.",
        "The marker and Transform hierarchy are explicit fixtures. This prevents local quarantined authored posts; it does not implement host audio transport or prove native double-end playback.")
    finding("F39-authored-audio-listener", 39, audio_listener_review["state"], "Callback-tag audio listener",
        [key for key in anchors if key.startswith("audio_listener_")], "high", audio_listener_review["scope"],
        "Execute fourth installed hook, Start initial callback and subscription, tag matching and duplicate rows, source/animator distinction, quarantined root/child, reentrant and retained owner/emitter revocation, and host/offline exceptions.",
        "Four native IL sites and Start binding are metadata checks, not Unity execution. Actual product hooks run against explicit native-service fixtures; no audio transport or per-resource completion is claimed.")
    finding("F40-authored-audio-order", 40, audio_order_review["state"], "Reentrant authored audio order",
        [key for key in anchors if key.startswith("audio_order_")], "high", audio_order_review["scope"],
        "Execute all installed hooks with nested posts, wrapped/full rings, late outer completion, native exceptions, namespace replacement, exhausted sequence and completed-copy admission.",
        "Explicit synchronous native-service fixtures prove invocation order, not Wwise scheduling. Retained loss and sequence gaps remain unsuitable as a reliable network outbox.")
    finding("F41-reliable-request-identity", 41, reliable_identity_review["state"], "Reliable request identity",
        [key for key in anchors if key.startswith("reliable_identity_")], "high", reliable_identity_review["scope"],
        "Execute live and terminal conflicts for every transaction key field and supplied payload hash, crossed occupied slots, exact retries, abandoned holes, eviction, namespace replacement and actual blank/death caller branches.",
        "Offline product receiver and extracted caller execution do not prove complete caller hashes, native blank effects, death visuals, audio delivery or the full transaction group.")
    finding("F42-blank-payload-identity", 42, blank_payload_review["state"], "Blank payload identity",
        [key for key in anchors if key.startswith("blank_payload_")], "high", blank_payload_review["scope"],
        "Execute per-byte capability conflicts, active and retained terminal retries, origin-sensitive relays and explicit framing/reserved/unused-slot exceptions through the actual hash and caller branches.",
        "Local hashes are not new wire fields. Offline admission evidence does not establish native capability lookup, blank execution, queue saturation recovery or full player-visible synchronization.")
    finding("F43-reliable-lifecycle", 43, reliable_lifecycle_review["state"], "Reliable receiver lifecycle",
        [key for key in anchors if key.startswith("reliable_lifecycle_")], "high", reliable_lifecycle_review["scope"],
        "Execute unsigned window boundaries, no successor, missing-head abandonment, queued terminal rewrites, repeated indeterminate transitions, explicit recovery settlement and caller saturation.",
        "Managed product receiver checks do not implement caller namespace rollover, reliable audio, native effects or the full recovery group.")
    finding("F44-blank-admission", 44, blank_admission_review["state"], "Blank retry-safe admission",
        [key for key in anchors if key.startswith("blank_admission_")], "high", blank_admission_review["scope"],
        "Execute global and per-peer saturation, refused fresh relays, same-ID retries, conflicts, full-queue own echoes, nonfinite duration rejection and corrected same-ID retries.",
        "Exact extracted product handlers use explicit ACK and native-service fixtures. Queue admission does not prove Unity execution, transport retry exhaustion, full blank lifecycle or per-item completion.")
    finding("F45-authored-audio-journal", 45, audio_journal_review["state"], "Authored audio capture handoff",
        [key for key in anchors if key.startswith("audio_journal_")], "high", audio_journal_review["scope"],
        "Execute installed capture hooks beyond diagnostic-ring capacity, nested reservation, saturation, native exceptions, zero playing ID, invalid completion, namespace replacement and immutable head-only handoff.",
        "Local journal acknowledgement is not a remote receipt. Native PostEvent and Unity lifetimes remain explicit fixtures; reliable peer transport, emitter mapping, playback recovery and per-resource closure remain open.")
    finding("F46-authored-audio-transport", 46, audio_transport_review["state"], "Authored audio receiver storage",
        [key for key in anchors if key.startswith("audio_transport_")], "high", audio_transport_review["scope"],
        "Execute live journal handoff, open/event/ACK loss, conflicting duplicate, reordering, saturation, SDK refusal, exact ulong, scope and lease replacement; check actual candidate DLL envelope admission and incompatible revision rejection.",
        "Managed capture/transport tests substitute Unity, Wwise and sockets. Static full-DLL entry checks do not execute dispatch. This storage rule establishes neither a playback consumer nor a recovery baseline; no audio item is closed.")
    finding("F47-authored-audio-playback", 47, audio_playback_review["state"], "Authored audio client consumption",
        [key for key in anchors if key.startswith("audio_playback_")], "high", audio_playback_review["scope"],
        "Execute live client consumption, lost-ACK retry window, retired duplicate/conflict, saturation, native registration/position/post exceptions, reentrant cleanup, instance replacement and post-cleanup ACK scope fences.",
        "Actual product is compiled against game APIs, but regression calls use managed Unity/Wwise/socket fixtures. Position snapshots and proxy emitters do not establish moving-source fidelity, live playing recovery or native acceptance; no audio item is closed.")
    finding("F48-authored-audio-lifecycle", 48, audio_lifecycle_review["state"], "Authored audio emitter lifecycle",
        [key for key in anchors if key.startswith("audio_lifecycle_")], "high", audio_lifecycle_review["scope"],
        "Execute independent motion, owner/emitter termination, pool reuse, shared emitters, bounded scan/send/track queues, lost terminal retries, conflicting retired duplicates, native failure and reentrant scope changes.",
        "Managed fixtures establish neither Wwise acoustic fidelity nor Unity lifetime execution. Ordered lifecycle storage is not a live playing baseline; no audio item or synchronization group is closed.")
    finding("F49-authored-audio-lifecycle-order", 49, audio_lifecycle_order_review["state"], "Authored audio position ordering",
        ["audio_lifecycle_order_barrier"], "high", audio_lifecycle_order_review["scope"],
        "Execute older event versus latest position, partial 32-event drain, reserved and unreserved native-post reentry, every required peer's backpressure, and terminal capacity release while posting.",
        "The barrier preserves captured event ordering in managed product fixtures, not native command-time spatial correctness. Static, offset and orientation semantics and all native acceptance remain open.")
    finding("F50-recovery-journal-income", 50, recovery_journal_income_review["state"], "Recovery balance and income snapshot",
        [key for key in anchors if key.startswith("recovery_journal_income_")], "high", recovery_journal_income_review["scope"],
        "Execute actual capture/encode/frame/decode/restore/baseline chains with spent balances, duplicate/reordered income, lagging/equal/ahead/foreign/missing/unreadable income files, reentrant capture changes, failed writes and old-client-format rejection.",
        "Extracted product methods use explicit native and filesystem boundaries. Empty-inventory wallet fixtures do not prove native equipment recovery, terminal receipt atomicity, real crash durability or whole-group completion.")
    finding("F51-recovery-inventory-failure", 51, recovery_inventory_failure_review["state"], "Partial native inventory recovery",
        [key for key in anchors if key.startswith("recovery_inventory_failure_")], "high", recovery_inventory_failure_review["scope"],
        "Execute actual client, preload and host callers with create, clear, pickup, gun merge, state, deserialize and finalization failures; verify no completion or terminal receipt, no uncertain-actor replay, staged clone cleanup, exact empty inventory and bounded fresh-actor identity.",
        "Native boundaries are instrumented stand-ins. Quarantine is not native rollback, automatic fresh-player reconstruction, per-item coverage or whole-group completion; later NPC, vitals and floor orchestration failures remain separate open work.")
    finding("F52-goop-player-step", 52, goop_player_step_review["state"], "Player contact goop lifetime authority",
        [key for key in anchors if key.startswith("goop_player_step_")], "high", goop_player_step_review["scope"],
        "Run the actual Harmony installer and write-site converter under client/host/offline/install/replay scopes, authority changes between stores, native exceptions, repeated contacts, malformed IL and incoming branch labels; transform the genuine native method with the complete product DLL.",
        "Managed native-boundary fixtures and exact native IL preservation do not execute Unity gameplay or prove goop creation, spread, authoritative effect causes, per-resource coverage or whole-group completion.")
    finding("F53-receive-admission", 53, receive_admission_review["state"], "Receive fairness and capacity admission",
        [key for key in anchors if key.startswith("receive_admission_")], "high", receive_admission_review["scope"],
        "Execute actual pump and managed Steam adapter with full count/byte backlog, native staging, expensive handlers, rejected entries, exact capacity equality, FIFO, authorization changes and preserved arrival age; verify before-failures and compiled admission mutants.",
        "DTO bridge and dispatch fixtures do not execute native sockets, gameplay application or prove native frame latency. Capacity pressure can defer unknown critical traffic until space exists; kernel loss, per-peer fairness and all message-level recovery remain open.")
    finding("F54-floor-deadline", 54, floor_deadline_review["state"], "Finite client floor attempt failure",
        [key for key in anchors if key.startswith("floor_deadline_")], "high", floor_deadline_review["scope"],
        "Execute actual descriptor admission, tick, lobby and recovery gates with stalled/late native loads, route variants, duplicate/conflicting descriptors, retries, changed owners, wrap, foreign locks, reset and exact expiry; detect compiled deadline mutants.",
        "Fake monotonic clock, player, coroutine, transport, checkpoint and menu boundaries cannot establish native cancellation, menu completion or complete route/resource coverage.")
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
