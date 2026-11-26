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
    objects = database.read_typetree()['Objects']

    def reference(reader, value):
        return PPtr(**value, assetsfile=reader.assets_file).deref()

    def components(reader):
        result = {}
        for entry in reader.read().m_Component:
            target = entry.component.deref()
            kind = target.type.name
            if kind == 'MonoBehaviour':
                kind = target.read().m_Script.read().m_ClassName
            result[kind] = target
        return result

    lights = []
    bound_lights = []
    for gun_id, pointer in enumerate(objects):
        if not pointer['m_PathID']:
            continue
        item = reference(database, pointer).read_typetree()
        if 'gunClass' in item and item['light']['m_PathID']:
            bound_lights.append(gun_id)
    for gun_id in bound_lights:
        gun_reader = reference(database, objects[gun_id])
        gun = gun_reader.read_typetree()
        light_reader = reference(gun_reader, gun['light'])
        light = light_reader.read_typetree()
        light_object = reference(light_reader, light['m_GameObject'])
        light_components = components(light_object)
        transform = light_components['Transform'].read_typetree()
        lights.append({'gunId': gun['PickupObjectId'], 'gunPathId': gun_reader.path_id,
                       'lightPathId': light_reader.path_id, 'components': list(light_components),
                       'baseIntensity': gun['baseLightIntensity'], 'light': light,
                       'localPosition': transform['m_LocalPosition'],
                       'localRotation': transform['m_LocalRotation'], 'localScale': transform['m_LocalScale'],
                       'heightController': light_components['ObjectHeightController'].read_typetree(),
                       'singleModule': gun.get('singleModule'), 'volley': gun.get('Volley')})

    mask_reader = reference(database, objects[338])
    mask = mask_reader.read_typetree()
    mask_object = reference(mask_reader, mask['m_GameObject'])
    mask_components = components(mask_object)
    talk_reader = mask_components['TalkingGunModifier']
    talk = talk_reader.read_typetree()
    point_reader = reference(talk_reader, talk['talkPoint'])
    point = point_reader.read_typetree()
    checks = {'all15LightBindings': set(bound_lights) == {36, 617, 618, 619, 620, 621, 622, 623, 624,
                                                        748, 125, 336, 444, 698, 722},
              'positiveLightIntensity': all(row['light']['m_Intensity'] > 0 for row in lights),
              'actual338': mask['PickupObjectId'] == 338,
              'actualTalkingPoint': point_reader.path_id != 0,
              'threeFriendshipRanges': talk['roomsToRankUp'] == 3,
              'nativeRandomChance': talk['ChanceToGainFriendship'] == 0.5}
    print(json.dumps({'nativeExecution': False, 'readOnly': True, 'unityPy': UnityPy.__version__,
                      'databaseSlots': len(objects), 'boundGunLights': bound_lights,
                      'lights': lights, 'mask': {'components': list(mask_components), 'talk': talk,
                                               'point': point}, 'checks': checks},
                     ensure_ascii=False, indent=2))
    if not all(checks.values()):
        raise SystemExit('Gun effect resource binding failed.')


if __name__ == '__main__':
    main()
