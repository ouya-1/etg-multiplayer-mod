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
    public static void ResetPlaybackFixture()
    {
        registered.Clear(); stopped.Clear(); unregistered.Clear(); positions.Clear();
        registerResult = positionResult = unregisterResult = AKRESULT.AK_Success;
        onRegister = onPosition = onStop = onUnregister = null;
        calls = 0; during = null; result = 42;
    }
    public static AKRESULT RegisterGameObj(GameObject value)
    { registered.Add(value); if (onRegister != null) onRegister(); return registerResult; }
    public static AKRESULT SetObjectPosition(GameObject value, float x, float y, float z,
        float fx, float fy, float fz, float ux, float uy, float uz)
    {
        positions.Add(new[] { x, y, z, fx, fy, fz, ux, uy, uz });
        if (onPosition != null) onPosition();
        return positionResult;
    }
    public static void StopAll(GameObject value)
    { stopped.Add(value); if (onStop != null) onStop(); }
    public static AKRESULT UnregisterGameObj(GameObject value)
    { unregistered.Add(value); if (onUnregister != null) onUnregister(); return unregisterResult; }
}
