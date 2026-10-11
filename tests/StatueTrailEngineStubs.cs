// Engine stand-ins for the statue combat-trail runtime gate (r87).
//
// This file is deliberately SEPARATE from the shared EnemyLaserRuntimeTests fixture:
// that fixture has no TrailRenderer, Material, MonoBehaviour, Collider, Quaternion.identity
// or GetComponentsInChildren, and it is not partial, so the trail runtime cannot be
// compiled against it.  Everything here is a stand-in for a Unity type the shipped
// src/EtgMultiplayerStatueTrail.cs, src/EtgMultiplayerStatueTrailResources.cs and
// src/EtgMultiplayerStatueEye*.cs actually touch; no capture/render logic is copied.
using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

namespace UnityEngine
{
    public class Object
    {
        public string name;
        public bool destroyed;
        private static int nextInstanceId = 100;
        private readonly int instanceId = ++nextInstanceId;
        public virtual int GetInstanceID() { return instanceId; }
        public static T Instantiate<T>(T original) where T : Object
        {
            GameObject go = original as GameObject;
            if (go == null) return original;
            GameObject copy = new GameObject(go.name);
            CopyChildren(go, copy);
            return (T)(Object)copy;
        }
        public static T Instantiate<T>(T original, Transform parent) where T : Object
        {
            T copy = Instantiate(original);
            GameObject go = copy as GameObject;
            if (go != null && parent != null) { go.transform.parent = parent; }
            return copy;
        }
        public static void Destroy(Object value)
        {
            if (value == null) return;
            value.destroyed = true;
            GameObject go = value as GameObject;
            if (go != null) { SetActiveRecursive(go, false); go.destroyed = true; }
        }
        private static void SetActiveRecursive(GameObject go, bool active)
        { go.activeInHierarchy = active; foreach (Transform child in go.transform.children) SetActiveRecursive(child.gameObject, active && child.gameObject.activeSelf); }
        private static void CopyChildren(GameObject source, GameObject target)
        {
            foreach (Transform child in source.transform.children)
            {
                GameObject childCopy = new GameObject(child.gameObject.name);
                childCopy.transform.SetParent(target.transform);
                childCopy.transform.localPosition = child.localPosition;
                childCopy.activeSelf = child.gameObject.activeSelf;
                TrailRenderer tr = child.gameObject.GetComponent<TrailRenderer>();
                if (tr != null)
                {
                    TrailRenderer copy = childCopy.AddComponent<TrailRenderer>();
                    copy.sharedMaterial = tr.sharedMaterial;
                    copy.time = tr.time; copy.minVertexDistance = tr.minVertexDistance;
                    copy.startWidth = tr.startWidth; copy.endWidth = tr.endWidth;
                    copy.widthMultiplier = tr.widthMultiplier; copy.autodestruct = tr.autodestruct;
                }
                if (child.gameObject.GetComponent<MonoBehaviour>() != null) childCopy.AddComponent<MonoBehaviour>();
                if (child.gameObject.GetComponent<Collider>() != null) childCopy.AddComponent<BoxCollider>();
                CopyChildren(child.gameObject, childCopy);
            }
        }
    }

    public class Component : Object
    {
        public GameObject gameObject;
        public Transform transform { get { return gameObject.transform; } }
        public Renderer renderer { get { return gameObject.GetComponent<Renderer>(); } }
        public T GetComponent<T>() where T : class { return gameObject.GetComponent<T>(); }
        public T GetComponentInParent<T>() where T : class
        {
            for (Transform current = transform; current != null; current = current.parent)
            { T value = current.gameObject.GetComponent<T>(); if (value != null) return value; }
            return null;
        }
    }

    public class MonoBehaviour : Component { }

    public class Transform : Component
    {
        public Transform parent;
        public Vector3 position, eulerAngles, localPosition, localScale = new Vector3(1, 1, 1);
        public Quaternion localRotation = Quaternion.identity;
        public Quaternion rotation { get { return Quaternion.Euler(0, 0, eulerAngles.z); } set { eulerAngles.z = value.z; } }
        public readonly List<Transform> children = new List<Transform>();
        public void SetParent(Transform value) { parent = value; if (value != null) value.children.Add(this); }
    }

    public class GameObject : Object
    {
        private readonly Dictionary<Type, Component> components = new Dictionary<Type, Component>();
        public static int Created;
        public readonly Transform transform;
        public bool activeInHierarchy = true;
        public int layer;
        public GameObject(string name)
        {
            this.name = name; transform = new Transform { gameObject = this };
            components[typeof(Transform)] = transform; Created++;
        }
        public bool activeSelf { get { return _activeSelf; } set { _activeSelf = value; activeInHierarchy = value; } }
        private bool _activeSelf = true;
        public void SetActive(bool value) { activeSelf = value; }
        public T AddComponent<T>() where T : Component, new()
        { T value = new T { gameObject = this }; components[typeof(T)] = value; return value; }
        public T GetComponent<T>() where T : class
        { foreach (Component value in components.Values) if (value is T) return value as T; return null; }
        public T GetComponentInChildren<T>(bool includeInactive) where T : class
        {
            foreach (Component value in components.Values) if (value is T) return value as T;
            foreach (Transform child in transform.children)
                if (includeInactive || child.gameObject.activeInHierarchy)
                { T found = child.gameObject.GetComponentInChildren<T>(includeInactive); if (found != null) return found; }
            return null;
        }
        public T[] GetComponentsInChildren<T>(bool includeInactive) where T : class
        {
            List<T> found = new List<T>();
            Collect(this, includeInactive, found);
            return found.ToArray();
        }
        private static void Collect<T>(GameObject go, bool includeInactive, List<T> found) where T : class
        {
            foreach (Component value in go.components.Values) if (value is T) found.Add(value as T);
            foreach (Transform child in go.transform.children)
                if (includeInactive || child.gameObject.activeInHierarchy) Collect(child.gameObject, includeInactive, found);
        }
    }

    public class Renderer : Component { public bool enabled = true; public Material sharedMaterial; public string sortingLayerName; public int sortingOrder; }
    public enum LineAlignment { View = 0, Local = 1 }
    public enum LineTextureMode { Stretch = 0, Tile = 1, DistributePerSegment = 2, RepeatPerSegment = 3 }
    public struct Color { public float r, g, b, a; public Color(float r, float g, float b, float a) { this.r = r; this.g = g; this.b = b; this.a = a; } }
    public class AnimationCurve { public float startValue, endValue; public AnimationCurve() { } public AnimationCurve(float start, float end) { startValue = start; endValue = end; } }
    public class Gradient { public Color startColor, endColor; }
    public class TrailRenderer : Renderer
    {
        public float time = 0.2f, minVertexDistance = 0.1f, startWidth = 0.2f, endWidth = 0.15f, widthMultiplier = 1f;
        public bool autodestruct;
        public int numCornerVertices, numCapVertices;
        public LineAlignment alignment; public LineTextureMode textureMode;
        public AnimationCurve widthCurve = new AnimationCurve(0.2f, 0.15f);
        public Gradient colorGradient = new Gradient();
        // LIVE world-space history the authority samples with the real Unity API.
        public readonly List<Vector3> positions = new List<Vector3>();
        public int numPositions { get { return positions.Count; } }
        public int positionCount { get { return positions.Count; } set { while (positions.Count > value) positions.RemoveAt(positions.Count - 1); } }
        public int GetPositions(Vector3[] buffer)
        {
            int count = Math.Min(buffer.Length, positions.Count);
            for (int i = 0; i < count; i++) buffer[i] = positions[i];
            return count;
        }
        public Vector3 GetPosition(int index) { return index >= 0 && index < positions.Count ? positions[index] : Vector3.zero; }
        public int ClearCalls;
        public void Clear() { ClearCalls++; positions.Clear(); }
    }
    // A fresh pure polyline view the client authors from the host's world points.
    public class LineRenderer : Renderer
    {
        public float startWidth = 0.2f, endWidth = 0.15f, widthMultiplier = 1f;
        public bool autodestruct, useWorldSpace, loop;
        public int numCornerVertices, numCapVertices, SetPositionsCalls;
        public LineAlignment alignment; public LineTextureMode textureMode;
        public AnimationCurve widthCurve = new AnimationCurve();
        public Gradient colorGradient = new Gradient();
        public readonly List<Vector3> positions = new List<Vector3>();
        public int positionCount { get { return positions.Count; } set { while (positions.Count > value) positions.RemoveAt(positions.Count - 1); } }
        public int numPositions { get { return positions.Count; } }
        public void SetPositions(Vector3[] points)
        {
            SetPositionsCalls++;
            positions.Clear();
            for (int i = 0; i < points.Length; i++) positions.Add(points[i]);
        }
        public void SetPosition(int index, Vector3 value) { if (index >= 0 && index < positions.Count) positions[index] = value; }
        public Vector3 GetPosition(int index) { return index >= 0 && index < positions.Count ? positions[index] : Vector3.zero; }
    }
    public class Material : Object { }
    public class Collider : Component { }
    public class BoxCollider : Collider { }
    public struct Vector2 { public float x, y; public Vector2(float x, float y) { this.x = x; this.y = y; } }
    public struct Vector3
    {
        public float x, y, z;
        public Vector3(float x, float y, float z) { this.x = x; this.y = y; this.z = z; }
        public static Vector3 zero { get { return new Vector3(0, 0, 0); } }
        public static Vector3 operator +(Vector3 a, Vector3 b) { return new Vector3(a.x + b.x, a.y + b.y, a.z + b.z); }
        public static Vector3 operator -(Vector3 a, Vector3 b) { return new Vector3(a.x - b.x, a.y - b.y, a.z - b.z); }
    }
    public struct IntVector2 { public int x, y; public IntVector2(int x, int y) { this.x = x; this.y = y; } }
    public struct Quaternion
    {
        public float z;
        public static Quaternion identity { get { return new Quaternion(); } }
        public static Quaternion Euler(float x, float y, float z) { return new Quaternion { z = z }; }
    }
    public struct Color32
    { public byte r, g, b, a; public Color32(byte r, byte g, byte b, byte a) { this.r = r; this.g = g; this.b = b; this.a = a; } }
    public static class Time { public static float unscaledTime; }
    public static class Mathf { public static int FloorToInt(float value) { return (int)Math.Floor(value); } public static int Max(int a,int b){return a>b?a:b;} public static int Min(int a,int b){return a<b?a:b;} public static float Max(float a,float b){return a>b?a:b;} public static float Min(float a,float b){return a<b?a:b;} }
}

public class tk2dSpriteDefinition { }
public class tk2dSpriteCollectionData : UnityEngine.Object { public tk2dSpriteDefinition[] spriteDefinitions; }
public class tk2dBaseSprite : Component
{
    public tk2dSpriteCollectionData Collection; public int spriteId;
    public bool FlipX, FlipY, IsPerpendicular, usesOverrideMaterial; public float HeightOffGround;
    public Color32 color = new Color32(255, 255, 255, 255);
}
public class HealthHaver { public bool IsDead; }
public class PlayerController : Component { public Dungeonator.RoomHandler CurrentRoom; }
public static class GameManager
{
    public static bool HasInstance;
    public static GameManagerInstance Instance;
}
public class GameManagerInstance
{
    public PlayerController PrimaryPlayer;
    public Dungeon Dungeon;
}
public class Dungeon { public DungeonData data; }
public class DungeonData { }
public class AIActor : Component
{
    public object CompanionOwner; public bool IsGone;
    public HealthHaver healthHaver = new HealthHaver();
    public AIShooter aiShooter; public string EnemyGuid = "statue-fixture";
    public object ParentRoom;
}
public class AIShooter : Component { public object CurrentGun; }

// The native controller's LevelData + private fields the reflection bridge reads.  Only
// the shape the bridge touches is modelled (levelData, m_level, m_currentEyeVfx).
public class BossStatueController : Component
{
    public class LevelData { public string idleSprite, idleAnim, fireAnim, deathAnim; public GameObject EyeTrailVFX; }
    public List<LevelData> levelData = new List<LevelData>();
    private int m_level;
    private GameObject m_currentEyeVfx;
    public void FixtureSetLevel(int level) { m_level = level; }
    public void FixtureSetEyeVfx(GameObject vfx) { m_currentEyeVfx = vfx; }
    public int FixtureLevel { get { return m_level; } }
    public GameObject FixtureEyeVfx { get { return m_currentEyeVfx; } }
    public bool IsKali { get { return m_level >= levelData.Count - 1; } }
    public LevelData CurrentLevel { get { return levelData[m_level]; } }
}

namespace Dungeonator
{
    public class RoomHandler { }
}
