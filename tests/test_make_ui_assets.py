import base64
import io
import os
from pathlib import Path
import re
import runpy
import shutil
import tempfile
import unittest

from PIL import Image


class SlotAssetTests(unittest.TestCase):
    def test_regenerate_slots_without_replacing_banner(self):
        repo = Path(__file__).resolve().parents[1]
        with tempfile.TemporaryDirectory(prefix='etgm-ui-slots-') as temp:
            root = Path(temp)
            for folder in ('tools', 'src', 'assets/ui'):
                (root / folder).mkdir(parents=True)
            tool = root / 'tools/make_ui_assets.py'
            skin = root / 'src/EtgMultiplayerUiSkin.cs'
            source = root / 'assets/ui-src.png'
            shutil.copyfile(repo / 'tools' / tool.name, tool)
            shutil.copyfile(repo / 'src' / skin.name, skin)
            with Image.open(repo / 'assets/ui-src.png') as im:
                image = im.convert('RGB')
            for color in ((187, 22, 233), (31, 220, 141)):
                image.putpixel((300, 300), color)
                image.save(source)
                runpy.run_path(os.fspath(tool), run_name='__main__')
                text = skin.read_text(encoding='utf-8-sig')
                for name, expected in (('BannerLeftB64', (197, 198)), ('BannerMidB64', (95, 102)),
                                       ('BannerRightB64', (197, 198)), ('SlotsStripB64', (590, 233))):
                    declaration = re.search(r'private const string ' + name + r'\s*=([^;]+);', text)
                    png = base64.b64decode(''.join(re.findall(r'"([^"]+)"', declaration[1])), validate=True)
                    with Image.open(io.BytesIO(png)) as embedded:
                        self.assertEqual(embedded.size, expected, name)
                        if name == 'SlotsStripB64':
                            self.assertEqual(embedded.convert('RGBA').getpixel((276, 55)), (*color, 255))
                with Image.open(root / 'assets/ui/slots-strip.png') as preview:
                    self.assertEqual(preview.getpixel((276, 55)), (*color, 255))
                self.assertFalse(list((root / 'assets/ui').glob('banner*.png')))


if __name__ == '__main__':
    unittest.main()
