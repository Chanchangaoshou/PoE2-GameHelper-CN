import unittest

from verify_release import check_path


class ArchivePrivacyTests(unittest.TestCase):
    def test_excludes_user_data_and_backups(self):
        for path in (
            'configs/core_settings.json', 'Plugins/Atlas/config/coords.json',
            'Plugins/RunecraftHelper/config/settings.txt', 'backup/Plugin.dll',
            'Plugins/test/file.bak.json', 'Plugins/test/price_cache.json',
            'Plugins/test/prices.json', 'Plugins/test/leagues.json', 'imgui.ini',
            'launcher.log', 'tempFileLocations.dat', 'Alias.exe', 'private.zip',
            '../cache.json', 'D:/app/GameHelper.dll', 'Plugins\\cfg.json',
        ):
            with self.subTest(path=path), self.assertRaises(ValueError):
                check_path(path)

    def test_keeps_distribution_metadata_and_assets(self):
        for path in (
            'GameHelper.runtimeconfig.json', 'GameHelper.App.exe', 'update.state.json',
            'Plugins/PoBCompare/Worker/PobWorker.runtimeconfig.json',
            'Plugins/Radar/stairs_tgt_files.txt', 'licenses/SkiaSharp.txt',
            'Plugins/RunecraftHelper/Localization/zh-CN.json',
        ):
            with self.subTest(path=path):
                check_path(path)
