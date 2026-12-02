from pathlib import Path
import re


ROOT = Path(__file__).resolve().parents[1]
SOURCES = {
    name: (ROOT / "src" / f"EtgMultiplayer{name}.cs").read_text(encoding="utf-8-sig")
    for name in ("Mod", "PlayerPresentation", "Outlines", "GhostForm", "Lifecycle")
}


def method(source, name):
    found = re.search(r"(?ms)^        (?:public|private) [^\n]*\b" + name + r"\([^{}]*?\)[^{}]*\{.*?^        \}", source)
    assert found, f"method missing: {name}"
    return found.group()


def material_contract(sources):
    mod = sources["Mod"]
    body = method(mod, "ApplyRemoteOverrideColor")
    for symbol, property_name in (("OverrideColor", "_OverrideColor"), ("FlatColor", "_FlatColor"), ("SpecialFlags", "_SpecialFlags")):
        assert f'Remote{symbol}Id = Shader.PropertyToID("{property_name}");' in mod
    assert "coopLives.TryGetValue(p.assignedSlot, out life) && life.downed" in body
    assert "Color want = downed ? Color.clear" in body
    assert "Color wantFlat = downed ? GhostFormColor" in body
    assert "presentation.ghostMaterial != material" in body
    assert "presentation.ghostShaderFlag = flags.x;" in body
    assert "flags.x = 1f;" in body
    assert "material.SetVector(RemoteSpecialFlagsId, flags);" in body
    assert "if (material.GetColor(RemoteOverrideColorId) != want) material.SetColor(RemoteOverrideColorId, want);" in body
    assert "if (material.GetColor(RemoteFlatColorId) != wantFlat) material.SetColor(RemoteFlatColorId, wantFlat);" in body
    assert "body.usesOverrideMaterial = true;" in body
    assert "p.remoteFlatColorShownValue = wantFlat;" in body
    assert "p.remoteOverrideColorShownValue = want;" in body
    assert "new Material" not in body


def local_contract(sources):
    ghost = sources["GhostForm"]
    assert ghost.count("static readonly Color GhostFormColor =") == 1
    assert "targetColor = GhostFormColor;" in method(ghost, "GhostFlatColorPrefix")
    assert "sprite.color = Color.white;" in method(ghost, "GhostFlatColorPrefix")
    assert 'material.SetColor("_OverrideColor", Color.clear);' in method(ghost, "GhostFlatColorPrefix")
    assert "flagIndex == 0 && IsNetworkGhost(__instance)" in method(ghost, "GhostSpecialFlagPrefix")
    assert "ghostSavedChargedColor" in method(sources["Lifecycle"], "RestoreCoopPlayerNative")
    assert "ghostSavedUnchargedColor" in method(sources["Lifecycle"], "RestoreCoopPlayerNative")
    assert "player.OnOverrideColorsChanged();" in method(sources["Lifecycle"], "RestoreCoopPlayerNative")


def presentation_contract(sources):
    body = method(sources["PlayerPresentation"], "ApplyPresentation")
    assert "Color tint = !downed && flash ? new Color(1f, 0.55f, 0.55f, 1f) : Color.white;" in body
    assert "SetRemoteOutlineVisible(peer.assignedSlot, visible);" in body
    assert "SetRemoteGunVisible(peer, ghost, visible && !downed)" in body
    assert "EnsureRemoteOutline(p.assignedSlot, BodySpriteFor(kv.Key, go));" in sources["Mod"]
    assert "SpriteOutlineManager.AddOutlineToSprite(body, binding.color" in sources["Outlines"]


def restore_contract(sources):
    released = method(sources["PlayerPresentation"], "ReleasePresentation")
    assert "presentation.ghostMaterial != null" in released
    assert released.index("RestoreRemoteGhostFormMaterial(presentation);") < released.index("remotePresentations.Remove(slot);")
    restored = method(sources["Mod"], "RestoreRemoteGhostFormMaterial")
    assert "flags.x = presentation.ghostShaderFlag;" in restored
    assert "presentation.ghostMaterial.SetVector(RemoteSpecialFlagsId, flags);" in restored
    assert "presentation.ghostMaterial = null;" in restored
    assert "ReleasePresentation(PeerSlotForKey(kv.Key));" in method(sources["Mod"], "ClearGhosts")


def animator_sprite_contract(sources):
    lookup = method(sources["PlayerPresentation"], "GhostBodyFor")
    assert "cached.ghost == ghost) return cached;" in lookup
    assert "body.animatorSprite = body.animator != null ? body.animator.GetComponent<tk2dBaseSprite>() : null;" in lookup
    assert "body.sprite = body.animatorSprite != null ? body.animatorSprite : ghost.GetComponentInChildren<tk2dBaseSprite>(true);" in lookup
    drive = method(sources["Mod"], "DriveGhostAnimation")
    assert "GhostBody ghostBody = GhostBodyFor(key, go);" in drive
    assert "shipSpr = ghostBody.animatorSprite;" in drive
    assert "bodySpr = ghostBody.animatorSprite;" in drive
    assert "GetComponent<tk2dBaseSprite>()" not in drive


CHECKS = (material_contract, local_contract, presentation_contract, restore_contract, animator_sprite_contract)
MUTATIONS = (
    (material_contract, "Mod", "flags.x = 1f;", "flags.x = 0f;"),
    (material_contract, "Mod", "Color want = downed ? Color.clear", "Color want = downed ? Color.red"),
    (material_contract, "Mod", "Color wantFlat = downed ? GhostFormColor", "Color wantFlat = downed ? Color.white"),
    (material_contract, "Mod", "presentation.ghostMaterial != material", "false"),
    (material_contract, "Mod", "if (material.GetColor(RemoteFlatColorId) != wantFlat) ", ""),
    (local_contract, "GhostForm", "targetColor = GhostFormColor;", "targetColor = Color.white;"),
    (local_contract, "Lifecycle", "player.OnOverrideColorsChanged();", ""),
    (presentation_contract, "PlayerPresentation", "!downed && flash", "flash"),
    (presentation_contract, "PlayerPresentation", "visible && !downed", "visible"),
    (restore_contract, "Mod", "flags.x = presentation.ghostShaderFlag;", "flags.x = 1f;"),
    (animator_sprite_contract, "Mod", "shipSpr = ghostBody.animatorSprite;", "shipSpr = anim.GetComponent<tk2dBaseSprite>();"),
)


def main():
    for check in CHECKS:
        check(SOURCES)
    for check, name, before, after in MUTATIONS:
        assert before in SOURCES[name], f"mutation target absent: {before}"
        changed = dict(SOURCES)
        changed[name] = changed[name].replace(before, after)
        try:
            check(changed)
        except AssertionError:
            continue
        raise AssertionError(f"negative control not rejected: {check.__name__}")
    print(f"PASS ghost color source contracts={len(CHECKS)}; negative controls={len(MUTATIONS)}; no native execution")


if __name__ == "__main__":
    main()
