import json
import sys
from pathlib import Path

import UnityPy


sys.stdout.reconfigure(encoding="utf-8", errors="replace")
asset_root = Path(__file__).resolve().parents[2] / "EtG_Data" / "StreamingAssets" / "Assets"
fsm_ids = {
    "Sorceress": -8533549062155487516,
    "Bowler": -6249310883055155836,
    "Tonic": 1704034995991902809,
    "Daisuke": 8789146499215399806,
}
states_to_read = {
    "Idle", "Take Metas", "Take Metas 2", "Take Metas 3", "Take Metas 4",
    "Be Blessed", "Be Blessed 2", "Cast", "Cast 2", "Set Gun Mode",
    "Set Gun Mode 2", "Wait", "Wait 2", "End Conversation ",
}
environment = UnityPy.load(str(asset_root / "shared_auto_001"))
objects = {reader.path_id: reader for reader in environment.objects}
print("UnityPy", UnityPy.__version__, "asset_root", asset_root)
for npc_name, component_id in fsm_ids.items():
    component = objects[component_id].read_typetree()
    fsm = component["fsm"]
    print("NPC", npc_name, "PathID", component_id, "FSM", fsm.get("name"))
    print("GLOBAL", json.dumps(fsm.get("globalTransitions", []), ensure_ascii=False))
    for state in fsm.get("states", []):
        if state["name"] not in states_to_read:
            continue
        action_data = state.get("actionData", {})
        print("STATE", repr(state["name"]), "ACTIONS", action_data.get("actionNames", []))
        print("TRANSITIONS", json.dumps(state.get("transitions", []), ensure_ascii=False))
        for field in ("fsmStringParams", "fsmBoolParams", "actionStartIndex"):
            print(field, json.dumps(action_data.get(field, []), ensure_ascii=False))
        raw = bytes(action_data.get("byteData", []))
        for name, data_type, position, size in zip(
            action_data.get("paramName", []), action_data.get("paramDataType", []),
            action_data.get("paramDataPos", []), action_data.get("paramByteDataSize", []),
        ):
            if name in {"time", "success", "failure", "amount", "consumableType"}:
                print("PARAM", name, data_type, list(raw[position:position + size]))

text_keys = {
    "#SORCERESS_ACCEPTED", "#RAINBOWCHESTGUY_ACCEPTED", "#TONIC_ACCEPTED", "#DAISUKE_ACCEPTED",
}
text_environment = UnityPy.load(str(asset_root / "brave_resources_001"))
for reader in text_environment.objects:
    if reader.type.name != "TextAsset":
        continue
    text_asset = reader.read()
    if text_asset.m_Name != "chinese":
        continue
    text = text_asset.m_Script
    if isinstance(text, bytes):
        text = text.decode("utf-8", errors="replace")
    lines = text.splitlines()
    print("TEXT PathID", reader.path_id, "name", text_asset.m_Name)
    for line_number, line in enumerate(lines):
        if line.strip() not in text_keys:
            continue
        end = line_number + 1
        while end < len(lines) and not lines[end].startswith("#"):
            end += 1
        print("KEY", line.strip(), "decoded-line", line_number + 1, lines[line_number + 1:end])
