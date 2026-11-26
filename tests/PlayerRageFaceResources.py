import argparse
import json
import sys
from pathlib import Path


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument('--game', type=Path, required=True)
    parser.add_argument('--unitypy-path', type=Path, required=True)
    args = parser.parse_args()
    sys.path.insert(0, str(args.unitypy_path.resolve(strict=True)))
    import UnityPy
    from UnityPy.classes.PPtr import PPtr

    assets = args.game.resolve(strict=True) / 'EtG_Data/StreamingAssets/Assets'
    environment = UnityPy.load(*(str(assets / name) for name in
                                 ('brave_resources_001', 'shared_auto_001', 'shared_auto_002')))
    database = next(reader for reader in environment.objects if reader.path_id == 6081573529375381590)

    def reference(reader, value):
        return PPtr(**value, assetsfile=reader.assets_file).deref()

    item_reader = reference(database, database.read_typetree()['Objects'][353])
    item = item_reader.read_typetree()
    root = reference(item_reader, item['OverheadVFX'])
    components = {}
    for entry in root.read().m_Component:
        reader = entry.component.deref()
        kind = reader.type.name
        if kind == 'MonoBehaviour':
            kind = reader.read().m_Script.read().m_ClassName
        components[kind] = reader
    sprite = components['tk2dSprite'].read_typetree()
    animator = components['tk2dSpriteAnimator'].read_typetree()
    library_reader = reference(components['tk2dSpriteAnimator'], animator['library'])
    library = library_reader.read_typetree()
    clips = []
    for index, clip in enumerate(library['clips']):
        if clip['name'] not in ('rage_face_vfx', 'rage_face_vfx_out'):
            continue
        clips.append({'index': index, 'name': clip['name'], 'fps': clip['fps'], 'wrapMode': clip['wrapMode'],
                      'loopStart': clip['loopStart'], 'sprites': [frame['spriteId'] for frame in clip['frames']],
                      'collections': list({frame['spriteCollection']['m_PathID'] for frame in clip['frames']}),
                      'events': [frame for frame in clip['frames'] if frame['triggerEvent']]})
    checks = {'actual353': item['PickupObjectId'] == 353,
              'actualRoot': root.path_id == 2851210042008772492 and root.read().m_Name == 'VFX_Rage',
              'smartOverhead': 'SmartOverheadVFXController' in components,
              'noChildren': not components['Transform'].read().m_Children,
              'outClip': any(clip['name'] == 'rage_face_vfx_out' for clip in clips),
              'knownFrames': [(clip['index'], clip['sprites']) for clip in clips]
                            == [(25, list(range(190, 201))), (26, list(range(201, 206)))],
              'noFrameEvents': all(not clip['events'] for clip in clips),
              'oneCollection': all(clip['collections'] == [-391010935940717994] for clip in clips),
              'defaultMaterial': sprite['OverrideMaterialMode'] == 0}
    print(json.dumps({'nativeExecution': False, 'unityPy': UnityPy.__version__, 'components': list(components),
                      'rootPathId': root.path_id, 'defaultSprite': sprite['_spriteId'],
                      'defaultClip': animator['defaultClipId'],
                      'smartOffset': components['SmartOverheadVFXController'].read_typetree()['offset'],
                      'libraryPathId': library_reader.path_id, 'clips': clips, 'checks': checks}, indent=2))
    if not all(checks.values()):
        raise SystemExit('Rage resource binding failed.')


if __name__ == '__main__':
    main()
