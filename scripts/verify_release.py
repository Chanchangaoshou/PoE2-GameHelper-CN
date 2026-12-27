"""Check the actual release ZIPs before publication. No installed client is needed."""
import argparse
import hashlib
import json
from pathlib import Path, PurePosixPath
import re
from zipfile import ZipFile


ROOT = Path(__file__).resolve().parents[1]
UNSAFE = re.compile(
    r'(^|/)(\.git(hub)?|configs?|backups?|bak|logs?|cache|temp|userdata|saves?|profiles?)(/|$)'
    r'|(^|[./_-])(bak|backup|old|orig|tmp|cache|log|ini|pdb|user|dmp|zip|7z|rar)([./_-]|$)'
    r'|(^|/)([^/]*settings|prices|leagues|price_cache|tempfilelocations|inventory_dump|expedition_planner_log)\.[^/]+$',
    re.I,
)
EXECUTABLES = {'GameHelper.exe', 'GameHelper.App.exe', 'Plugins/PoBCompare/Worker/PobWorker.exe'}
FORMAT = re.compile(r'(?<!\{)\{\d+[^{}]*\}')


def check_path(name):
    parts = name.rstrip('/').split('/')
    if (not name or any(p in ('', '.', '..') for p in parts) or ':' in name
            or '\\' in name or UNSAFE.search(name)):
        raise ValueError(f'Personal, backup or unsafe path: {name}')
    if name.endswith('/'):
        return
    if name.lower().endswith('.exe') and name not in EXECUTABLES:
        raise ValueError(f'Unexpected executable: {name}')
    if name.lower().endswith('.txt') and not (name.startswith('licenses/') or
            re.fullmatch(r'Plugins/Radar/(boss_arena|important|stairs)_tgt_files\.txt', name)):
        raise ValueError(f'Unexpected text file: {name}')
    if name != 'LICENSE' and PurePosixPath(name).suffix.lower() not in {
            '.json', '.dll', '.exe', '.lua', '.png', '.ttf', '.md', '.txt', '.tsv'}:
        raise ValueError(f'Unexpected file type: {name}')


def check_zip(path, version, bundle):
    with ZipFile(path) as z:
        names = z.namelist()
        if len(names) != len({s.casefold() for s in names}):
            raise ValueError(f'Duplicate files in {path}')
        for name in names:
            check_path(name)
        full = 'GameHelper.exe' in names
        if full != ('-Full-' in path.name):
            raise ValueError(f'Wrong archive layout: {path}')
        if not full and any(not n.startswith(('Plugins/', 'Optional-zh-CN/')) for n in names):
            raise ValueError(f'Unexpected client file in plugin archive: {path}')
        if bundle['distribution'] == version:
            if full:
                state = json.loads(z.read('update.state.json'))
                if state['lastVersion'] != version or state['packageHash'].lower() != bundle['baseSHA256']:
                    raise ValueError('Wrong distribution metadata')
            for name, pin in bundle['plugins'].items():
                folder = f'Plugins/{name}/'
                meta = json.loads(z.read(folder + 'plugin.json'))
                if (meta['name'] != name or meta['version'] != pin['version']
                        or not z.getinfo(folder + name + '.dll').file_size):
                    raise ValueError(f'Wrong release for {name}')
                en = json.loads(z.read(folder + 'Localization/en-US.json'))
                zh = json.loads(z.read(folder + 'Localization/zh-CN.json'))
                for key, value in en.items():
                    if not zh.get(key, '').strip() or sorted(FORMAT.findall(value)) != sorted(FORMAT.findall(zh[key])):
                        raise ValueError(f'Missing or malformed translation: {name}.{key}')
        # Reading every entry verifies its CRC; compare shared bytes between ZIPs.
        files = {n: hashlib.sha256(z.read(n)).digest() for n in names if not n.endswith('/')}
        print(f'OK: {path.name}, {len(files)} files, SHA256={hashlib.sha256(path.read_bytes()).hexdigest()}')
        return files


if __name__ == '__main__':
    parser = argparse.ArgumentParser()
    parser.add_argument('--version', required=True)
    parser.add_argument('archives', nargs='+', type=Path)
    args = parser.parse_args()
    bundle = json.loads((ROOT / 'upstream-sources.json').read_bytes())['standaloneBundle']
    checked = [check_zip(path, args.version, bundle) for path in args.archives]
    if bundle['distribution'] == args.version and len(checked) == 2:
        plugins, full = checked
        for name, digest in plugins.items():
            if full.get(name) != digest:
                raise ValueError(f'Plugin and full archive differ: {name}')
