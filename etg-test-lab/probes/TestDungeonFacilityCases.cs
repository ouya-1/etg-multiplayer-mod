using System;
using System.Collections;
using UnityEngine;

public sealed partial class FourPlayerScenario
{
    private IEnumerator RunBodyOracleSelfTest()
    {
        PlayerController player = ScenarioOracle.Player();
        tk2dBaseSprite nativeShadow = player.ShadowObject != null
            ? player.ShadowObject.GetComponent<tk2dBaseSprite>() : null;
        Check(player.sprite != null && nativeShadow != null, "body oracle self-test resolves native body and shadow resources");
        if (failed) yield break;
        GameObject copy = new GameObject("R1OwnedOracleCopy-" + role);
        OwnCaseObject(copy);
        copy.transform.position = ExactAnchor("T01", "center") + Vector2.right * Array.IndexOf(Roles, role) * 2f;
        tk2dSprite body = CopyOracleSprite(copy, "PlayerSprite", player.sprite);
        tk2dSprite shadow = CopyOracleSprite(copy, "shadow", nativeShadow);
        shadow.transform.localPosition = new Vector3(0, -0.25f, 0.1f);
        caseRestores.Add(delegate { if (body != null && body.renderer != null) body.renderer.enabled = true; });
        yield return null;
        string detail, shadowDetail;
        Check(ScenarioOracle.GhostBodyVisible(copy, out detail), "body oracle accepts intact native-resource copy: " + detail);
        Check(ScenarioOracle.GhostHasShadow(copy, out shadowDetail), "separate native shadow is visible: " + shadowDetail);
        body.renderer.enabled = false;
        yield return null;
        bool bodyVisible = ScenarioOracle.GhostBodyVisible(copy, out detail);
        bool shadowVisible = ScenarioOracle.GhostHasShadow(copy, out shadowDetail);
        observations.Observe(currentCaseKey, "expected-negative-body", role,
            "bodyVisible=" + bodyVisible + " shadowVisible=" + shadowVisible + " " + detail, Time.realtimeSinceStartup);
        Check(!bodyVisible && shadowVisible, "R1-O03 shadow-only copy fails the same exact-body oracle");
        yield return Capture("oracle-shadow-only");
        body.renderer.enabled = true;
        yield return null;
        Check(ScenarioOracle.GhostBodyVisible(copy, out detail), "body oracle observes restored copy");
        Check(!ScenarioOracle.Body(body, null).Dangerous, "oracle copy has no gameplay collider");
    }

    private static tk2dSprite CopyOracleSprite(GameObject rootObject, string name, tk2dBaseSprite source)
    {
        GameObject child = new GameObject(name);
        child.transform.parent = rootObject.transform;
        child.transform.localPosition = Vector3.zero;
        tk2dSprite sprite = child.AddComponent<tk2dSprite>();
        sprite.SetSprite(source.Collection, source.spriteId);
        sprite.color = Color.white;
        return sprite;
    }
}
