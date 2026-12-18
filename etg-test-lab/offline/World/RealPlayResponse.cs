using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Reflection;
using HarmonyLib;
using InControl;
using UnityEngine;

public sealed partial class RealPlayProbe
{
    // Polled by the unchanged InControl action update; no action API or OS input injection.
    private sealed class ResponseBinding : DeviceBindingSource
    {
        internal float value;
        internal Action sampled;
        internal ResponseBinding() : base(InputControlType.Action1) { }
        public override float GetValue(InputDevice device)
        {
            if (value != 0f && sampled != null) sampled();
            return value;
        }
        public override bool GetState(InputDevice device) { return GetValue(device) != 0f; }
    }

    private readonly Dictionary<PlayerAction, List<BindingSource>> responseOriginal =
        new Dictionary<PlayerAction, List<BindingSource>>();
    private readonly Dictionary<PlayerAction, ResponseBinding> responseBindings =
        new Dictionary<PlayerAction, ResponseBinding>();
    private PlayerController responsePlayer;
    private GungeonActions responseActions;
    private StreamWriter responseEvents, responseFrames;
    private bool responseCapturing;
    private int responseFloor, responseTrial, responseCompleted, responseRows;
    private string responseKind = "idle";
    private long responseRequestTick, responseSampleTick, responseEffectTick;
    private long responseAttackLoggedTick;
    private int responseRequestFrame, responseSampleFrame;
    private Vector2 responseStart, responseDirection;
    private float responseAngle;
    private float responseNextDiagnostic;
    private string responseFailure;
    private readonly Dictionary<string, FieldInfo> responsePeerFields = new Dictionary<string, FieldInfo>();
    private bool ResponseMode { get { return Arg("-etgm-real-response") == "true"; } }

    private static long ResponseTick() { return Stopwatch.GetTimestamp(); }
    private static string ResponseNumber(double value) { return value.ToString("R", CultureInfo.InvariantCulture); }

    private IEnumerator RunResponseChecks(int floor)
    {
        if (!ResponseMode) yield break;
        responsePlayer = GameManager.Instance.PrimaryPlayer;
        responseActions = BraveInput.GetInstanceForPlayer(responsePlayer.PlayerIDX).ActiveActions;
        Check(responseActions != null && !responsePlayer.usingForcedInput && !responsePlayer.forceAimPoint.HasValue,
            "response uses native input, without forced movement/aim");
        if (responseEvents == null)
        {
            new Harmony("com.local.etg.realplay.response").Patch(
                AccessTools.Method(typeof(Gun), "Attack"),
                postfix: new HarmonyMethod(typeof(RealPlayProbe), "ObserveResponseAttack"));
            responseEvents = new StreamWriter(Path.Combine(output, "response-events.tsv"));
            responseEvents.WriteLine("floor\ttrial\tkind\trequestTick\tsampleTick\teffectTick\trequestFrame\tsampleFrame\teffectFrame\tfrequency");
            responseFrames = new StreamWriter(Path.Combine(output, "response-frames.tsv"));
            responseFrames.WriteLine("tick\tfrequency\tseconds\tframe\tfloor\ttrial\tkind\tlocalX\tlocalY\tlocalAngle\tpeer\tsequence\tappliedAgeMs\trenderLeadMs\tsourceMs\tnetX\tnetY\tghostX\tghostY\tvisible");
        }
        responseFloor = floor;
        foreach (PlayerAction action in responseActions.Actions)
        {
            responseOriginal.Add(action, new List<BindingSource>(action.UnfilteredBindings));
            action.ClearBindings();
            ResponseBinding binding = new ResponseBinding();
            Check(action.AddBinding(binding), "response binding " + action.Name);
            responseBindings.Add(action, binding);
        }
        responsePlayer.PostProcessProjectile += ResponseProjectile;
        responsePlayer.OnRollStarted += ResponseRoll;
        Vector2 origin = responsePlayer.transform.position;
        yield return Barrier("response-start" + floor);
        responseCapturing = true;
        for (int trial = 0; trial < 8; trial++)
        {
            responseTrial = trial;
            responseKind = "reset";
            responsePlayer.WarpToPoint(origin, false, true);
            yield return new WaitForSeconds(0.4f);
            responseDirection = trial % 2 == 0 ? Vector2.right : Vector2.left;
            PlayerAction move = trial % 2 == 0 ? responseActions.Right : responseActions.Left;
            BeginResponse("move", move);
            yield return Wait("response move", delegate { return responseEffectTick != 0; }, 2f);
            yield return new WaitForSeconds(0.3f);
            ReleaseResponse();
            yield return new WaitForSeconds(0.2f);

            responseAngle = trial % 2 == 0 ? 90f : -90f;
            PlayerAction aim = trial % 2 == 0 ? responseActions.AimUp : responseActions.AimDown;
            PlayerAction oppositeAim = trial % 2 == 0 ? responseActions.AimDown : responseActions.AimUp;
            responseBindings[oppositeAim].value = 1f;
            yield return Wait("response aim preparation", delegate {
                return Mathf.Abs(Mathf.DeltaAngle(responsePlayer.CurrentGun.CurrentAngle, -responseAngle)) < 5f;
            }, 2f);
            responseBindings[oppositeAim].value = 0f;
            yield return new WaitForSeconds(0.1f);
            BeginResponse("aim", aim);
            yield return Wait("response aim", delegate { return responseEffectTick != 0; }, 2f);
            yield return new WaitForSeconds(0.15f);
            ReleaseResponse();

            responseBindings[responseActions.ReloadAction].value = 1f;
            yield return new WaitForSeconds(0.1f);
            responseBindings[responseActions.ReloadAction].value = 0f;
            yield return Wait("response weapon ready", delegate {
                return responsePlayer.CurrentGun != null && !responsePlayer.CurrentGun.IsReloading
                    && !responsePlayer.CurrentGun.IsFiring;
            }, 5f);
            // The floor-two entrance blocks downward muzzle rays. Aim into the room
            // through the native binding before timing fire; keep both aim trials above.
            responseBindings[responseActions.AimUp].value = 1f;
            yield return Wait("response firing direction", delegate {
                return Mathf.Abs(Mathf.DeltaAngle(responsePlayer.CurrentGun.CurrentAngle, 90f)) < 5f;
            }, 2f);
            responseBindings[responseActions.AimUp].value = 0f;
            yield return new WaitForSeconds(0.2f);
            BeginResponse("fire", responseActions.ShootAction);
            yield return Wait("response projectile", delegate { return responseEffectTick != 0; }, 2f);
            ReleaseResponse();
            yield return new WaitForSeconds(0.25f);

            responseBindings[move].value = 1f;
            yield return new WaitForSeconds(0.1f);
            BeginResponse("roll", responseActions.DodgeRollAction);
            yield return Wait("response native roll", delegate { return responseEffectTick != 0; }, 2f);
            ReleaseResponse();
            yield return Wait("response roll ended", delegate { return !responsePlayer.IsDodgeRolling; }, 3f);
            yield return new WaitForSeconds(0.2f);
        }
        responseKind = "settle";
        yield return new WaitForSeconds(1f);
        responseCapturing = false;
        RestoreResponseBindings();
        responseEvents.Flush();
        responseFrames.Flush();
        Check(responseCompleted == floor * 32, "all native response effects observed floor " + floor);
        yield return Barrier("response-done" + floor);
    }

    private void BeginResponse(string kind, PlayerAction action)
    {
        responseKind = kind;
        responseStart = responsePlayer.transform.position;
        responseSampleTick = responseEffectTick = 0;
        responseRequestFrame = Time.frameCount;
        responseRequestTick = ResponseTick();
        responseBindings[action].sampled = delegate {
            if (responseSampleTick != 0) return;
            responseSampleTick = ResponseTick();
            responseSampleFrame = Time.frameCount;
        };
        responseBindings[action].value = 1f;
        LogResponseState("request");
        responseNextDiagnostic = Time.unscaledTime + 0.5f;
    }

    private void ReleaseResponse()
    {
        foreach (ResponseBinding binding in responseBindings.Values) { binding.value = 0f; binding.sampled = null; }
        responseKind = "idle";
    }

    private void ResponseEffect()
    {
        if (!responseCapturing || responseSampleTick == 0 || responseEffectTick != 0) return;
        responseEffectTick = ResponseTick();
        responseCompleted++;
        responseEvents.WriteLine(responseFloor + "\t" + responseTrial + "\t" + responseKind + "\t"
            + responseRequestTick + "\t" + responseSampleTick + "\t" + responseEffectTick + "\t"
            + responseRequestFrame + "\t" + responseSampleFrame + "\t" + Time.frameCount + "\t" + Stopwatch.Frequency);
    }

    private void ResponseProjectile(Projectile projectile, float scalar)
    {
        if (responseKind == "fire" && projectile != null && projectile.Owner == responsePlayer) ResponseEffect();
    }

    private void ResponseRoll(PlayerController player, Vector2 direction)
    {
        if (responseKind == "roll" && player == responsePlayer) ResponseEffect();
    }

    public static void ObserveResponseAttack(Gun __instance, Gun.AttackResult __result)
    {
        RealPlayProbe p = instance;
        if (p == null || !p.responseCapturing || p.responseKind != "fire"
            || p.responsePlayer == null || __instance != p.responsePlayer.CurrentGun
            || p.responseAttackLoggedTick == p.responseRequestTick) return;
        p.responseAttackLoggedTick = p.responseRequestTick;
        p.Log("RESPONSE attack result=" + __result + " blocked="
            + AccessTools.Field(typeof(Gun), "m_cachedIsGunBlocked").GetValue(__instance)
            + " position=" + p.responsePlayer.transform.position + " angle=" + __instance.CurrentAngle);
    }

    private T ResponsePeer<T>(object peer, string name)
    {
        FieldInfo field;
        if (!responsePeerFields.TryGetValue(name, out field))
        {
            field = peer.GetType().GetField(name, Hidden);
            responsePeerFields.Add(name, field);
        }
        return (T)field.GetValue(peer);
    }

    private void ObserveResponseFrame()
    {
        if (!responseCapturing || responsePlayer == null) return;
        if (responseSampleTick != 0 && responseEffectTick == 0 && Time.unscaledTime >= responseNextDiagnostic)
        {
            LogResponseState("pending");
            responseNextDiagnostic = Time.unscaledTime + 0.5f;
        }
        Vector2 local = responsePlayer.transform.position;
        float angle = responsePlayer.CurrentGun == null ? float.NaN : responsePlayer.CurrentGun.CurrentAngle;
        if (responseKind == "move" && Vector2.Dot(local - responseStart, responseDirection) > 0.01f) ResponseEffect();
        if (responseKind == "aim" && Mathf.Abs(Mathf.DeltaAngle(angle, responseAngle)) < 5f) ResponseEffect();
        IDictionary peers = Field<IDictionary>("remotePlayers");
        IDictionary bodies = Field<IDictionary>("ghosts");
        foreach (DictionaryEntry entry in peers)
        {
            if (++responseRows > 30000) throw new InvalidOperationException("Response diagnostic row cap exceeded.");
            object peer = entry.Value;
            GameObject body = bodies[entry.Key] as GameObject;
            Vector3 net = ResponsePeer<Vector3>(peer, "netPos");
            EtgMultiplayer.RemotePoseWatermark watermark =
                ResponsePeer<EtgMultiplayer.RemotePoseGate>(peer, "poseGate").Watermark;
            if (!watermark.HasPoseSeq) throw new InvalidOperationException("Response peer has no accepted pose.");
            Vector3 ghost = body == null ? new Vector3(float.NaN, float.NaN, 0f) : body.transform.position;
            Renderer renderer = body == null ? null : body.GetComponentInChildren<Renderer>();
            responseFrames.WriteLine(ResponseTick() + "\t" + Stopwatch.Frequency + "\t"
                + ResponseNumber(Time.unscaledTime) + "\t" + Time.frameCount + "\t" + responseFloor + "\t"
                + responseTrial + "\t" + responseKind + "\t" + ResponseNumber(local.x) + "\t" + ResponseNumber(local.y)
                + "\t" + ResponseNumber(angle) + "\t" + entry.Key + "\t" + watermark.PoseSeq
                + "\t" + ResponseNumber(1000f * (Time.unscaledTime - ResponsePeer<float>(peer, "poseUpdatedAt")))
                + "\t" + ResponseNumber(1000f * (ResponsePeer<float>(peer, "lastPacketTime") - Time.unscaledTime))
                + "\t" + watermark.SourceMs
                + "\t" + ResponseNumber(net.x) + "\t" + ResponseNumber(net.y)
                + "\t" + ResponseNumber(ghost.x) + "\t" + ResponseNumber(ghost.y)
                + "\t" + (renderer != null && renderer.enabled && body.activeInHierarchy));
        }
    }

    private void LogResponseState(string stage)
    {
        Gun gun = responsePlayer.CurrentGun;
        Log("RESPONSE " + stage + " floor=" + responseFloor + " trial=" + responseTrial + " kind=" + responseKind
            + " sample=" + responseSampleTick + " actions=" + responseActions.Enabled
            + " shoot=" + responseActions.ShootAction.Value + " pressed=" + responseActions.ShootAction.WasPressed
            + " roll=" + responsePlayer.IsDodgeRolling + " input=" + responsePlayer.CurrentInputState
            + " gun=" + (gun == null ? "null" : gun.PickupObjectId + " ammo=" + gun.CurrentAmmo
                + " clip=" + gun.ClipShotsRemaining + " reload=" + gun.IsReloading + " firing=" + gun.IsFiring));
    }

    private void SafeObserveResponseFrame()
    {
        if (responseFailure != null) return;
        try { ObserveResponseFrame(); }
        catch (Exception e)
        {
            responseFailure = e.ToString();
            responseCapturing = false;
            Log("RESPONSE observation failed " + responseFailure);
        }
    }

    private void RestoreResponseBindings()
    {
        ReleaseResponse();
        if (responsePlayer != null)
        {
            responsePlayer.PostProcessProjectile -= ResponseProjectile;
            responsePlayer.OnRollStarted -= ResponseRoll;
        }
        foreach (KeyValuePair<PlayerAction, List<BindingSource>> entry in responseOriginal)
        {
            entry.Key.ClearBindings();
            foreach (BindingSource binding in entry.Value) entry.Key.AddBinding(binding);
        }
        responseOriginal.Clear();
        responseBindings.Clear();
    }

    private string RecordResponseEvidence(string result)
    {
        if (!ResponseMode) return result;
        responseCapturing = false;
        RestoreResponseBindings();
        if (responseEvents != null) responseEvents.Dispose();
        if (responseFrames != null) responseFrames.Dispose();
        int expected = int.Parse(Arg("-etgm-real-floors") ?? "2", CultureInfo.InvariantCulture) * 32;
        if (responseCompleted != expected || responseRows == 0) result = "FAIL response evidence incomplete; " + result;
        if (responseFailure != null) result = "FAIL response observation " + responseFailure + "; " + result;
        File.WriteAllText(Path.Combine(output, "response-result.json"), "{\"schema\":2,\"completed\":" + responseCompleted
            + ",\"expected\":" + expected + ",\"rows\":" + responseRows
            + ",\"inputSource\":\"InControl.DeviceBindingSource\",\"hardwareLatencyMeasured\":false}");
        return result;
    }
}
