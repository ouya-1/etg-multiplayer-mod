using System;
using System.Collections.Generic;
using UnityEngine;

public enum AKRESULT { AK_Success = 1, AK_Fail = 2 }
public static partial class AkSoundEngine
{
    public static readonly List<GameObject> registered = new List<GameObject>();
    public static readonly List<GameObject> stopped = new List<GameObject>();
    public static readonly List<GameObject> unregistered = new List<GameObject>();
    public static readonly List<float[]> positions = new List<float[]>();
    public static AKRESULT registerResult = AKRESULT.AK_Success, positionResult = AKRESULT.AK_Success;
    public static AKRESULT unregisterResult = AKRESULT.AK_Success;
    public static Action onRegister, onPosition, onStop, onUnregister;
    // #257 lane 257-a1: the gun/duck channel applies its switch state through the native
    // SetSwitch(string,string,GameObject) that the playback lane resolves at install time.
    public static readonly List<GameObject> switches = new List<GameObject>();
    private static readonly Dictionary<GameObject, string> enemySwitches = new Dictionary<GameObject, string>();
    public static string lastSwitchGroup, lastSwitchState;
    public static AKRESULT switchResult = AKRESULT.AK_Success;
    public static void ResetPlaybackFixture()
    {
        registered.Clear(); stopped.Clear(); unregistered.Clear(); positions.Clear(); switches.Clear();
        enemySwitches.Clear();
        registerResult = positionResult = unregisterResult = switchResult = AKRESULT.AK_Success;
        lastSwitchGroup = lastSwitchState = null;
        onRegister = onPosition = onStop = onUnregister = null;
        calls = 0; during = null; result = 42;
    }
    public static AKRESULT RegisterGameObj(GameObject value)
    { registered.Add(value); if (onRegister != null) onRegister(); return registerResult; }
    public static AKRESULT GetPlayingIDsFromGameObject(GameObject value, ref uint count, uint[] ids)
    { count = 1; return AKRESULT.AK_Success; }
    public static AKRESULT SetObjectPosition(GameObject value, float x, float y, float z,
        float fx, float fy, float fz, float ux, float uy, float uz)
    {
        positions.Add(new[] { x, y, z, fx, fy, fz, ux, uy, uz });
        if (onPosition != null) onPosition();
        return positionResult;
    }
    public static void StopAll(GameObject value)
    { stopped.Add(value); if (onStop != null) onStop(); }
    public static AKRESULT SetSwitch(string group, string state, GameObject value)
    {
        switches.Add(value); lastSwitchGroup = group; lastSwitchState = state;
        if (switchResult == AKRESULT.AK_Success && group == "CHR_Enemy") enemySwitches[value] = state;
        return switchResult;
    }
    public static string FixtureEnemySwitch(GameObject emitter)
    {
        string state;
        return enemySwitches.TryGetValue(emitter, out state) ? state : null;
    }
    public static AKRESULT UnregisterGameObj(GameObject value)
    {
        unregistered.Add(value);
        if (onUnregister != null) onUnregister();
        if (unregisterResult == AKRESULT.AK_Success) enemySwitches.Remove(value);
        return unregisterResult;
    }
}
