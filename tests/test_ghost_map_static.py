from pathlib import Path


ROOT = Path(__file__).resolve().parents[1]
SOURCES = {
    name: (ROOT / "src" / f"EtgMultiplayer{name}.cs").read_text(encoding="utf-8-sig")
    for name in ("GhostCorpses", "Minimap")
}


def corpse_contract(sources):
    source = sources["GhostCorpses"]
    for needle in (
        "Dictionary<int, GhostCorpseView>",
        "view.identity == identity && view.deaths == deaths && view.floor == floor",
        "local.specRigidbody.GetUnitCenter(ColliderType.HitBox)",
        "body.transform.position - bodyRootPosition",
        "life.anchorFloor != floor",
        "life.anchor, vitals.hitboxOffset",
        "localLife.anchor : localDownAnchor",
        "anchor, localHitboxOffset",
        '"Global Prefabs/PlayerCorpse"',
        '"etgm-minimap-corpse"',
        "bool visible = view.room.IsVisible;",
        "visible && !view.room.PreventMinimapUpdates",
        "ApplyMinimapMarker(view.marker, minimap, view.anchor",
        "private void TickGhostCorpses()",
        "private void ReleaseGhostCorpse(int slot)",
        "private void ClearGhostCorpses()",
        "UnityEngine.Object.Destroy(view.corpse)",
        "UnityEngine.Object.Destroy(view.marker)",
    ):
        assert needle in source, needle
    for forbidden in (
        "TryCoopPosition", "private Vector2 localDownAnchor", "localDownAnchor =",
        "view.corpse.transform.position =", "RevealMinimapRoom", "HandleCoopDeath",
        "AddComponent<PlayerController>", "DebrisObject", "PresentationFor",
    ):
        assert forbidden not in source, forbidden


def marker_contract(sources):
    source = sources["Minimap"]
    for needle in ("int localSlot = IsClient ? mySlot : 0", "if (localDowned && (!IsClient || mySlot > 0))",
                   "local.transform.position", "ghost.transform.position", "DimMinimapSlotColor",
                   "peer.floor != floor", "gameOverRequested", "settlementPending", "settlementFinalized"):
        assert needle in source, needle
    assert "remotePlayers.Count == 0" not in source


def main():
    corpse_contract(SOURCES)
    marker_contract(SOURCES)
    mutations = (
        (corpse_contract, "GhostCorpses", "view.deaths == deaths", "true"),
        (corpse_contract, "GhostCorpses", "life.anchorFloor != floor", "false"),
        (corpse_contract, "GhostCorpses", "body.transform.position - bodyRootPosition", "body.transform.position"),
        (corpse_contract, "GhostCorpses", "bool visible = view.room.IsVisible;", "bool visible = false;"),
        (corpse_contract, "GhostCorpses", "view.anchor, GhostCorpseMarkerColor", "Vector2.zero, GhostCorpseMarkerColor"),
        (marker_contract, "Minimap", "if (localDowned && (!IsClient || mySlot > 0))", "if (false)"),
        (marker_contract, "Minimap", "peer.floor != floor", "false"),
    )
    for check, name, before, after in mutations:
        assert before in SOURCES[name], before
        changed = dict(SOURCES)
        changed[name] = changed[name].replace(before, after)
        try:
            check(changed)
        except AssertionError:
            continue
        raise AssertionError(f"source mutation not rejected: {before}")
    print(f"PASS map source contracts=2; in-memory source negative controls={len(mutations)}; no native execution")


if __name__ == "__main__":
    main()
