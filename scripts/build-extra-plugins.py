#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""Build and localize the 16 curated third-party GH2 3.0.14 community plugins from pinned commits."""
from __future__ import annotations

import argparse
import hashlib
import json
from pathlib import Path
import re
import shutil
import subprocess
import sys

REFS = [
    'GameHelper', 'GameOffsets', 'ImGui.NET', 'ClickableTransparentOverlay',
    'Newtonsoft.Json', 'Coroutine', 'ProcessMemoryUtilities', 'SkiaSharp',
    'Vortice.Mathematics', 'Vortice.Direct3D11', 'SharpGen.Runtime',
]

# Pinned upstream sources: every commit SHA is verified before compilation.
PLUGINS = {
    'AtlasRecruits': {
        'repo': 'aPafPaf/AtlasRecruits',
        'commit': '51de8d9e5ed2d9d9575197d4be3c72a022bfc859',
        'version': '0.1.1',
        'title': '星图招募列表',
        'implicit': 'enable',
        'subpath': '',
    },
    'AtlasWorldMap': {
        'repo': 'GodMaehwa/AtlasWorldMap',
        'commit': '2e0684829e9bef3e3cc8b3c36d57e006a0b6aeae',
        'version': '1.0.2',
        'title': '异界星图总览',
        'implicit': 'enable',
        'subpath': '',
    },
    'ExchangeHelper': {
        'repo': 'APXEOLOG/GameHelper2-ExchangeHelper',
        'commit': '1462988e97ae146579b658c5901630b6ee490008',
        'version': '1.4.0',
        'title': '通货汇兑助手',
        'implicit': 'enable',
        'subpath': '',
    },
    'ItemHighlight': {
        'repo': 'APXEOLOG/GameHelper2-ItemHighlight',
        'commit': 'f7a1fd86c391a76f7e61ac615057febb53f08783',
        'version': '0.7.0',
        'title': '物品规则高亮',
        'implicit': 'enable',
        'subpath': '',
    },
    'LootValuePlus': {
        'repo': 'Glouthe/LootValuePlus',
        'commit': '28b7169675800879d9d6fee851d2ceb421a9f16d',
        'version': '1.0.8',
        'title': '奖励及仓库估价增强',
        'implicit': 'disable',
        'subpath': '',
    },
    'OutpostHelper': {
        'repo': 'TheLastRonin-TLR/OutpostHelper',
        'commit': '585ab260e318a4566dbdf82ec1f07965e86ec41e',
        'version': '1.0.0',
        'title': '招募前哨筛选',
        'implicit': 'enable',
        'subpath': '',
    },
    'RecruitTracker': {
        'repo': 'APXEOLOG/GameHelper2-RecruitTracker',
        'commit': '12c5844d335b64bb38beff40c21ab99d28558770',
        'version': '1.0.2',
        'title': '招募前哨记录',
        'implicit': 'enable',
        'subpath': '',
    },
    'RemnantRunes': {
        'repo': 'Glouthe/RemnantRunes',
        'commit': 'c7c083dd2b54027eb80ac8f08f446f9405024da0',
        'version': '1.2.0',
        'title': '探险符文推荐',
        'implicit': 'enable',
        'subpath': '',
    },
    'SquireInfo': {
        'repo': 'APXEOLOG/GameHelper2-SquireInfo',
        'commit': 'd68b1a5f42612965420d6c9a93046354bac98033',
        'version': '1.0.0',
        'title': '侍从状态',
        'implicit': 'enable',
        'subpath': '',
    },
    'WellWise': {
        'repo': 'headman0/WellWise-GH',
        'commit': '2801a413097cb879c4fc1d48ba489d84fd96ea76',
        'version': '1.0.0',
        'title': '灵魂之井助手',
        'implicit': 'enable',
        'subpath': '',
    },
    'XPBar': {
        'repo': 'headman0/XPBar',
        'commit': '5d4c20f3a34579519c84bbe80e7cf9cbcaeeca9f',
        'version': '1.0.0',
        'title': '经验进度条',
        'implicit': 'disable',
        'subpath': '',
    },
    'AffinityFlow': {
        'repo': 'Glouthe/AffinityFlow',
        'commit': '9fadaafa12f3a5e2a32226cd4089b441eec47239',
        'version': '1.0.0',
        'title': '仓库亲和自动入库',
        'implicit': 'enable',
        'subpath': '',
    },
    'Inspector': {
        'repo': 'APXEOLOG/GameHelper2-Inspector',
        'commit': '7f31c8b3105e04589a8ff173370c2db19c27c713',
        'version': '1.0.2',
        'title': '只读数据检查器',
        'implicit': 'enable',
        'subpath': '',
    },
    'MapKillCounter': {
        'repo': 'MordWraith/MapKillCounter',
        'commit': '955e8c05a5518c4ba6f21606ad182bbca44208b6',
        'version': '1.0.0',
        'title': '地图击杀计数',
        'implicit': 'enable',
        'subpath': '',
    },
    'AutoPotion': {
        'repo': 'zeaxth1bee/GameHelper2-AutoPotion',
        'commit': 'd07015538d7c9a861913802f1c40b5cef86ceed9',
        'version': '1.0.0',
        'title': '自动药剂',
        'implicit': 'enable',
        'subpath': '',
    },
    'AreaTracker': {
        'repo': 'Breakinsoul/GameHelper2-current',
        'commit': 'bd0b00e605882556ffe62d39e2a25f1ecdba3088',
        'version': '1.0.0',
        'title': '区域访问记录',
        'implicit': 'enable',
        'subpath': 'Plugins/AreaTracker',
    },
}

EXTRA_TRAD = set('裡裏祕砲佈臺檯颱噁妳牠摺彙迴閒鉅啓爲眞衆羣於餘佔併採託祇溼汙錶捲昇讚藉穀慾誌製鬆齣闆夥樑籤盪矇濛薑癥徵喫牀鑑係繫衝範準麵髮發乾後隻鐘鍾曆歷劃雲鬥鍊願恆況淨涼減決')
FMT_RE = re.compile(r'(?<!\{)\{\d+[^{}]*\}')


def load_json(p: Path):
    return json.loads(p.read_bytes().decode('utf-8-sig'))


def check_trad(text: str, ctx: str):
    bad = sorted(set(c for c in text if c in EXTRA_TRAD))
    if bad:
        raise ValueError(f'Traditional Chinese chars {bad} in {ctx}')


def git_rev(repo_dir: Path) -> str:
    return subprocess.check_output(['git', '-C', str(repo_dir), 'rev-parse', 'HEAD'], text=True).strip()


def resolve_repo(meta: dict, cache_dirs: list[Path], work_src: Path) -> Path:
    folder = meta['repo'].replace('/', '--')
    expected = meta['commit']
    for cdir in cache_dirs:
        cand = cdir / folder
        if cand.is_dir() and (cand / '.git').exists():
            rev = git_rev(cand)
            if rev.startswith(expected[:10]):
                return cand
    dst = work_src / folder
    if dst.is_dir() and (dst / '.git').exists():
        if git_rev(dst).startswith(expected[:10]):
            return dst
        shutil.rmtree(dst)
    dst.parent.mkdir(parents=True, exist_ok=True)
    # Fetch exact pinned commit cleanly (works even if branch moves forward later).
    subprocess.run(['git', 'init', '-q', str(dst)], check=True)
    url = f"https://github.com/{meta['repo']}.git"
    subprocess.run(['git', '-C', str(dst), 'remote', 'add', 'origin', url], check=True)
    r = subprocess.run(['git', '-C', str(dst), 'fetch', '--depth', '1', 'origin', expected], capture_output=True, text=True)
    if r.returncode != 0:
        # Fallback if server disallows direct SHA fetch: shallow clone default branch then checkout/verify
        shutil.rmtree(dst)
        subprocess.run(['git', 'clone', '--depth', '1', url, str(dst)], check=True)
    else:
        subprocess.run(['git', '-C', str(dst), 'checkout', '-q', 'FETCH_HEAD'], check=True)
    rev = git_rev(dst)
    if not rev.startswith(expected[:10]):
        raise RuntimeError(f"{meta['repo']} commit mismatch: got {rev}, expected {expected}")
    return dst


def find_cs_root(plugin_root: Path) -> Path:
    if (plugin_root / 'Source').is_dir():
        return plugin_root / 'Source'
    if (plugin_root / 'src').is_dir():
        return plugin_root / 'src'
    return plugin_root


def apply_custom_patches(name: str, code: dict[str, str]):
    if name == 'WellWise':
        code['WellWiseCore.cs'] = (
            code['WellWiseCore.cs']
            .replace('return "Prefix";', 'return "前缀";')
            .replace('return "Suffix";', 'return "后缀";')
        )
    elif name == 'ExchangeHelper':
        code['ExchangeHelperSettings.cs'] = code['ExchangeHelperSettings.cs'].replace(
            'public bool SellAutoCopy = true;', 'public bool SellAutoCopy = false;'
        )
    elif name == 'MapKillCounter':
        s = code['MapKillCounterCore.cs']
        assert 'OverlayLocalization.L(english, german)' in s
        s = s.replace('OverlayLocalization.L(english, german)', 'english')
        s = s.replace('this.DrawKillLine(killCounts, "N",', 'this.DrawKillLine(killCounts, "普通",')
        s = s.replace('this.DrawKillLine(killCounts, "M",', 'this.DrawKillLine(killCounts, "魔法",')
        s = s.replace('this.DrawKillLine(killCounts, "R",', 'this.DrawKillLine(killCounts, "稀有",')
        s = s.replace('this.DrawKillLine(killCounts, "U",', 'this.DrawKillLine(killCounts, "传奇",')
        code['MapKillCounterCore.cs'] = s
    elif name == 'AutoPotion':
        s_norm = code['AutoPotionCore.cs'].replace('\r\n', '\n')
        old_block = '''        ImGui.Text("Mode");
        string[] modes = { "Standard", "ES", "MoM" };
        int modeIdx = Settings.Mode switch { "ES" => 1, "MoM" => 2, _ => 0 };
        if (ImGui.Combo("Mode", ref modeIdx, modes, modes.Length))
            Settings.Mode = modes[modeIdx];'''
        new_block = '''        ImGui.Text("药剂模式");
        string[] modes = { "Standard", "ES", "MoM" };
        string[] modeLabels = { "标准（生命/魔力）", "能量护盾（ES 触发生命药剂）", "异灵之体 MoM（优先魔力）" };
        int modeIdx = Settings.Mode switch { "ES" => 1, "MoM" => 2, _ => 0 };
        if (ImGui.Combo("触发模式", ref modeIdx, modeLabels, modeLabels.Length))
            Settings.Mode = modes[modeIdx];'''
        assert old_block in s_norm, 'AutoPotion Mode block not found'
        code['AutoPotionCore.cs'] = s_norm.replace(old_block, new_block)
    elif name == 'Inspector':
        s = code['InspectorCore.cs']
        s = s.replace('| client ', '| 客户端：').replace('| served ', '| 已处理请求：').replace('| last error: ', '| 最近错误：')
        code['InspectorCore.cs'] = s
    elif name == 'RemnantRunes':
        s = code['AtlasRumourOverlay.cs']
        old_sec = 'ImGui.TextUnformatted(section.Key.ToString());'
        new_sec = 'ImGui.TextUnformatted(section.Key switch { IslandKind.Grand => "大型探险", IslandKind.Unique => "传奇地图", _ => "首领" });'
        assert old_sec in s, 'RemnantRunes section.Key line not found'
        s = s.replace(old_sec, new_sec)
        old_combo = '''if (ImGui.BeginCombo("##grade", tier))
                {
                    foreach (string value in IslandRumours.Tiers)
                        if (ImGui.Selectable(value, value == tier))'''
        new_combo = '''if (ImGui.BeginCombo("##grade", tier == "Hide" ? "隐藏" : tier))
                {
                    foreach (string value in IslandRumours.Tiers)
                        if (ImGui.Selectable(value == "Hide" ? "隐藏" : value, value == tier))'''
        s_norm = s.replace('\r\n', '\n')
        assert old_combo in s_norm, 'RemnantRunes grade combo block not found'
        code['AtlasRumourOverlay.cs'] = s_norm.replace(old_combo, new_combo)
    elif name == 'AreaTracker':
        s = code['AreaTracker.cs']
        old_save = 'GameHelper.Utils.JsonHelper.SafeToFile(this.Settings, new FileInfo(this.SettingPathname));'
        new_save = 'Directory.CreateDirectory(Path.GetDirectoryName(this.SettingPathname)!); File.WriteAllText(this.SettingPathname, JsonConvert.SerializeObject(this.Settings, Formatting.Indented));'
        assert old_save in s, 'AreaTracker SafeToFile line not found'
        code['AreaTracker.cs'] = s.replace(old_save, new_save)


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument('--gamehelper-dir', required=True, type=Path)
    ap.add_argument('--output-dir', required=True, type=Path)
    ap.add_argument('--repo-root', default=Path(__file__).resolve().parents[1], type=Path)
    ap.add_argument('--src-cache', action='append', default=[], type=Path)
    ap.add_argument('--work-dir', type=Path, default=None)
    ap.add_argument('--plugins', nargs='*', default=[])
    args = ap.parse_args()

    gh_dir = args.gamehelper_dir.resolve()
    out_plugins = args.output_dir.resolve() / 'Plugins'
    out_plugins.mkdir(parents=True, exist_ok=True)
    repo_root = args.repo_root.resolve()

    work_dir = args.work_dir.resolve() if args.work_dir else (repo_root / 'work' / 'extra-plugins')
    work_src = work_dir / 'src'
    work_build = work_dir / 'build'
    if work_build.exists():
        shutil.rmtree(work_build)
    work_build.mkdir(parents=True, exist_ok=True)

    nuget_cfg = work_build / 'NuGet.Config'
    nuget_cfg.write_text('<configuration><packageSources><clear /></packageSources></configuration>', encoding='utf-8')

    ref_dir = work_build / 'ref'
    ref_dir.mkdir()
    for n in REFS:
        src_dll = gh_dir / f'{n}.dll'
        if not src_dll.is_file():
            raise FileNotFoundError(f'Missing host DLL: {src_dll}')
        shutil.copy2(src_dll, ref_dir / src_dll.name)
    ref_xml = '\n'.join(f'    <Reference Include="{n}" HintPath="../ref/{n}.dll" Private="false" />' for n in REFS)

    selected = args.plugins or list(PLUGINS.keys())
    cache_dirs = [p.resolve() for p in args.src_cache if p.is_dir()]
    overlays_root = repo_root / 'localization' / 'overlays'
    literals_root = repo_root / 'localization' / 'literals'

    built_manifest = {}
    for name in selected:
        meta = PLUGINS[name]
        repo_dir = resolve_repo(meta, cache_dirs, work_src)
        plugin_root = repo_dir / meta['subpath'] if meta['subpath'] else repo_dir
        cs_root = find_cs_root(plugin_root)

        pr = work_build / name
        pr.mkdir()
        code = {f.name: f.read_text('utf-8-sig') for f in sorted(cs_root.glob('*.cs'))}
        assert code, f'No .cs files in {cs_root}'

        apply_custom_patches(name, code)

        lit_path = literals_root / name / 'literal.json'
        lit = load_json(lit_path) if lit_path.is_file() else {}
        for en in sorted(lit, key=len, reverse=True):
            zh = lit[en]
            check_trad(zh, f'{name}/literal.json:{en}')
            pat = '"' + en + '"'
            repl = '"' + zh + '"'
            matched = False
            for k, v in list(code.items()):
                if pat in v:
                    code[k] = v.replace(pat, repl)
                    matched = True
            assert matched, f'Literal not found in {name}: {en}'

        for fname, content in code.items():
            (pr / fname).write_text(content, encoding='utf-8')

        assets_xml = []
        if name == 'SquireInfo':
            (pr / 'icons').mkdir()
            for icon in (cs_root / 'icons').glob('*.png'):
                shutil.copy2(icon, pr / 'icons' / icon.name)
            assets_xml.append('    <EmbeddedResource Include="icons/*.png" LogicalName="%(Filename)" />')
        elif name == 'ExchangeHelper':
            shutil.copy2(cs_root / 'ItemNames.tsv', pr / 'ItemNames.tsv')
            assets_xml.append('    <EmbeddedResource Include="ItemNames.tsv" LogicalName="ExchangeHelper.ItemNames.tsv" />')
        elif name == 'RemnantRunes':
            for res_name in ('RuneshapeRecipes.json', 'RuneshapeFamilies.json'):
                shutil.copy2(cs_root / res_name, pr / res_name)
                assets_xml.append(f'    <EmbeddedResource Include="{res_name}" LogicalName="RemnantRunes.{res_name}" />')
        elif name == 'ItemHighlight':
            shutil.copy2(cs_root / 'Data.tsv', pr / 'Data.tsv')
            assets_xml.append('    <EmbeddedResource Include="Data.tsv" LogicalName="ItemHighlight.Data.tsv" />')
            (pr / 'icons').mkdir()
            for icon in (cs_root / 'icons').glob('*.webp'):
                shutil.copy2(icon, pr / 'icons' / icon.name)
            assets_xml.append('    <EmbeddedResource Include="icons/*.webp" LogicalName="%(Filename)" />')

        zh_path = overlays_root / name / 'zh-CN.json'
        en_path = plugin_root / 'Localization' / 'en-US.json'
        zh_keys = 0
        if zh_path.is_file():
            zh_data = load_json(zh_path)
            for k, v in zh_data.items():
                check_trad(v, f'{name}/zh-CN.json:{k}')
                assert v.strip(), f'Empty value in {name}/zh-CN.json:{k}'
            zh_keys = len(zh_data)
            if en_path.is_file():
                en_data = load_json(en_path)
                assert set(zh_data) == set(en_data), f'Key mismatch in {name}: {set(zh_data) ^ set(en_data)}'
                for k, ev in en_data.items():
                    assert sorted(FMT_RE.findall(ev)) == sorted(FMT_RE.findall(zh_data[k])), f'Placeholder mismatch in {name}:{k}'

        ver = meta['version']
        proj_xml = f'''<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <TargetFramework>net10.0-windows</TargetFramework>
    <PlatformTarget>x64</PlatformTarget>
    <ImplicitUsings>{meta['implicit']}</ImplicitUsings>
    <Nullable>enable</Nullable>
    <Version>{ver}</Version>
    <AssemblyVersion>{ver}.0</AssemblyVersion>
    <AllowUnsafeBlocks>true</AllowUnsafeBlocks>
    <Optimize>true</Optimize>
    <DebugType>none</DebugType>
    <DebugSymbols>false</DebugSymbols>
    <EnableDefaultItems>false</EnableDefaultItems>
    <RunAnalyzers>false</RunAnalyzers>
  </PropertyGroup>
  <ItemGroup>
    <Compile Include="*.cs" />
{ref_xml}
{chr(10).join(assets_xml)}
  </ItemGroup>
</Project>
'''
        csproj = pr / f'{name}.csproj'
        csproj.write_text(proj_xml, encoding='utf-8')

        res = subprocess.run(
            ['dotnet', 'build', str(csproj), '-c', 'Release', '--nologo', f'-p:RestoreConfigFile={nuget_cfg}'],
            capture_output=True, text=True
        )
        if res.returncode != 0:
            print(f'[FAIL] {name}')
            print((res.stdout + res.stderr)[-1500:])
            return 1

        dll = pr / 'bin' / 'Release' / 'net10.0-windows' / f'{name}.dll'
        assert dll.is_file(), f'Built DLL missing: {dll}'

        dst = out_plugins / name
        if dst.exists():
            shutil.rmtree(dst)
        dst.mkdir(parents=True)
        shutil.copy2(dll, dst / dll.name)

        if zh_path.is_file() or en_path.is_file():
            dst_loc = dst / 'Localization'
            dst_loc.mkdir()
            if en_path.is_file():
                shutil.copy2(en_path, dst_loc / 'en-US.json')
            if zh_path.is_file():
                shutil.copy2(zh_path, dst_loc / 'zh-CN.json')

        extra_files = []
        if name == 'WellWise':
            src_tiers = plugin_root / 'data' / 'well_of_souls_tiers.json'
            assert src_tiers.is_file(), 'Missing WellWise data/well_of_souls_tiers.json'
            (dst / 'data').mkdir()
            shutil.copy2(src_tiers, dst / 'data' / 'well_of_souls_tiers.json')
            extra_files.append('data/well_of_souls_tiers.json')

        built_manifest[name] = {
            'repo': meta['repo'],
            'commit': git_rev(repo_dir),
            'version': ver,
            'title': meta['title'],
            'dllSha256': hashlib.sha256(dll.read_bytes()).hexdigest(),
            'literalCount': len(lit),
            'jsonKeys': zh_keys,
            'extraFiles': extra_files,
        }
        print(f"[EXTRA OK] {name:<16} v{ver:<5} ({meta['title']}) | dll={dll.stat().st_size:>7} B | lit={len(lit):<3} | json={zh_keys:<3}")

    print(f'Built {len(built_manifest)} extra community plugins -> {out_plugins}')
    return 0


if __name__ == '__main__':
    sys.exit(main())
