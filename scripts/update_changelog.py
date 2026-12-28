#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""Prepend a release entry to CHANGELOG.md and emit release notes.

Inputs:
  --check    upstream-check.json produced by scripts/check-upstream.ps1 -AsJson
  --report   localization-report.json produced by scripts/localize_upstream.py
  --version  upstream GameHelper version (e.g. 1.5.21)
  --tag      release tag (default: v<version>-cn)
  --changelog CHANGELOG.md path
  --notes-out optional markdown file with the freshly generated entry (release body)

Idempotent: if an entry for the same tag already exists it is left untouched
(unless --force is given).
"""
from __future__ import annotations

import argparse
import datetime
import json
import os
import sys

HEADER = """# 更新记录（CHANGELOG）

本文件由 `.github/workflows/upstream-sync-cn.yml` 在每次检测到上游新版本并完成
自动汉化、本地化优化、编译与发布后自动追加，记录每个 CN 版本的：

- 上游基线版本、提交与发布时间
- 自动本地化结果（overlay 覆盖数、翻译覆盖率、翻译记忆库自动补全数、待翻译键）
- 本次自动构建/发布的 CN 插件与发布产物

格式遵循 [Keep a Changelog](https://keepachangelog.com/zh-CN/1.1.0/)，版本号格式为 `v<上游版本>-cn`。

"""


def load_json(path):
    if not path or not os.path.isfile(path):
        return None
    with open(path, 'r', encoding='utf-8-sig') as f:
        return json.load(f)


def short(sha):
    return (sha or '')[:10]


def build_entry(tag, version, check, report, date_str):
    lines = []
    lines.append(f'## [{tag}] - {date_str}')
    lines.append('')

    # --- upstream baseline
    tracked = (check or {}).get('TrackedVersion', 'unknown')
    latest = (check or {}).get('LatestDistVersion', version)
    mord = None
    for u in (check or {}).get('Upstreams', []) or []:
        if u.get('Repo') == 'MordWraith/Gamehelper':
            mord = u
            break
    upstream_bits = [f'`MordWraith/Gamehelper` v{latest}（上一基线 v{tracked}）']
    if mord and mord.get('LatestCommit'):
        commit_txt = f"提交 `{mord.get('LatestCommit')}`"
        if mord.get('LatestDate'):
            commit_txt += f"，{mord.get('LatestDate')}"
        upstream_bits.append(commit_txt)
        if mord.get('LatestMessage'):
            upstream_bits.append(f'说明：{mord.get("LatestMessage")}')
    lines.append('- **上游基线**：' + '；'.join(upstream_bits))
    lines.append('')

    if version == '1.6.0':
        lines.extend([
            '### GameHelper 1.6.0（GH2 3.1.0）中文适配版 · 全量简体化与 43 款插件集成',
            '',
            '- **上游同步至 `MordWraith/Gamehelper v1.6.0` + `Gordin/GameHelper2 v3.1.0`**（PoE 2 `1.0.1`）：',
            '  - **`Radar` 多项增强与修复**：新增识别 `Steppe` 与 `Mire` Boss 竞技场（新 Boss 竞技场默认橙色路径），抵达预估深渊坑后自动隐藏图标与路径，修复尾随下划线阿兹莫里鬼火路径识别，防止重载覆盖自定义 Boss 列表，修复手柄模式地图层移位并新增地图诊断复制按钮。',
            '  - **`PoBCompare` 增强**：支持悬停天赋树节点实时预览改动，改进武器基底伤害、行内物品名与时间迷失珠宝（Time-Lost Jewel）半径读取。',
            '  - **核心反膨胀修复持久化**：`GhSimplifier` 直接对 `GameHelper.dll` 注入 `JsonHelper.CreateOrLoadJsonFile<T>` 的 `ObjectCreationHandling.Replace` IL 补丁，跨版本根治 `core_settings.json` 列表重启翻倍膨胀，同时完整保留 `MordWraith 1.6.0` 隐藏 Gordin 独立更新页与启动器防覆盖机制。',
            '- **独立插件**：`Atlas 1.0.18`、`RunecraftHelper 1.0.11`、`LootTracker 1.0.7`、`SekhemaHelper 1.0.1` 全量简体汉化。',
            '- **16 款社区插件全量针对 GH2 3.1.0 编译与汉化**：`AtlasWorldMap 1.0.2`、`LootValuePlus 1.0.8`、`RemnantRunes 1.2.0`、`ItemHighlight 0.7.0`、`ExchangeHelper 1.4.0`、`WellWise`、`SquireInfo`、`XPBar`、`AffinityFlow`、`Inspector`、`MapKillCounter`、`AutoPotion`、`AreaTracker`、`AtlasRecruits`、`OutpostHelper`、`RecruitTracker`。',
            '- 整包含主程序和 **43 个插件**；插件包不含主程序，适用于已升级核心的用户。两包均不含任何个人配置、缓存、日志或备份。',
            '',
        ])
    elif version == '1.5.26':
        lines.extend([
            '### 中文修订版 · GH2 3.0.14 内核、5 款插件上游同步升级与全量简体汉化',
            '',
            '- **主程序内核 `GH2 3.0.14`**（保留 `1.5.26` 启动器兼容与版本标识）：同步上游技能荣耀值（`PlayerBuffBar` / `AutoHotKeyTrigger`）、`LootValue` 战争战利品估价、`Radar` 手柄与深渊坑去重修复、`Buffs.StatusEffects` 原始名合并，并保留 `JsonHelper` 反序列化列表去重修复（根治 `core_settings.json` 重启翻倍膨胀）。',
            '- **独立插件同步升级**：',
            '  - `Atlas` `1.0.16` → **`1.0.18`**（新增 14 键，410/410 全覆盖）：不再每帧重算路线、拖动星图增量读取+异步存盘大幅降低帧耗时；新增未查看藏身处 NEW 标记与高价值奖励横幅提醒、内容/目标与招募阶层筛选，移除重复旧势力声望窗。',
            '  - `RunecraftHelper` `1.0.10` → **`1.0.11`**（新增 2 键，192/192 全覆盖）：新增按插槽数保留石碑并在符文策略下作为路线锚点。',
            '  - `LootTracker 1.0.7`、`SekhemaHelper 1.0.1` 保持最新。',
            '- **16 款社区插件同步升级与简体汉化**：',
            '  - `AtlasWorldMap` `1.0.0` → **`1.0.2`**（新增 11 键，32/32）：联动 `Atlas`「我的分组」最短路线规划与实时侧栏开关，修复滚动 `EndChild` 绘制异常。',
            '  - `LootValuePlus` `1.0.7` → **`1.0.8`**（新增 1 键，65/65）：新增无名先知（Nameless Seer）赠礼传奇估价覆盖层。',
            '  - `RemnantRunes` `1.0.7` → **`1.2.0`**（源码全量简体化）：新增星图岛屿传闻 20 条评级与筛选、S+ 海船金色光环与悬停预览已知岛屿、已激活/重随石碑静默与精准符文图标高亮。',
            '  - 其余 13 款（`ItemHighlight 0.7.0`、`ExchangeHelper 1.4.0`、`WellWise`、`SquireInfo`、`XPBar`、`AffinityFlow`、`Inspector`、`MapKillCounter`、`AutoPotion`、`AreaTracker`、`AtlasRecruits`、`OutpostHelper`、`RecruitTracker`）全部保持最新并针对 `GH2 3.0.14` 编译。',
            '- 整包含主程序和 **43 个插件**；插件包不含主程序，适用于已升级核心的用户。两包均不含任何个人配置、缓存、日志或备份。',
            '',
        ])

    # --- localization summary
    if report:
        s = report.get('summary', {})
        lines.append('### 自动本地化与优化')
        lines.append('')
        lines.append(
            f"- 已应用中文 overlay 的插件：{s.get('overlayPlugins', 0)}/{s.get('overlayPluginsConfigured', 0)} 个"
            f"（根目录主程序语言文件 overlay：{'已应用' if s.get('rootOverlayApplied') else '未应用'}）"
        )
        lines.append(
            f"- 插件翻译覆盖率：{s.get('translatedKeys', 0)}/{s.get('enKeys', 0)} 键（{s.get('coveragePercent', 100.0)}%）"
        )
        lines.append(f"- 翻译记忆库自动补全上游新增键：{s.get('tmFilledKeys', 0)} 个（记忆库条目 {s.get('translationMemoryEntries', 0)} 条）")
        if s.get('staleKeysDropped', 0) > 0:
            lines.append(f"- 清理上游已过时的旧键（如旧键结构残留）：{s.get('staleKeysDropped', 0)} 个")
        lines.append(
            f"- 根目录主程序语言文件：{s.get('rootTranslatedKeys', 0)}/{s.get('rootEnKeys', 0)} 键"
            f"（{s.get('rootCoveragePercent', 100.0)}%），自动补全 {s.get('rootTmFilled', 0)} 键"
        )
        skipped = s.get('skippedOverlays') or []
        if skipped:
            lines.append(f"- 未随本次整包安装的插件（未计入覆盖率）：{', '.join(f'`{x}`' for x in skipped)}")
        untranslated_total = s.get('untranslatedKeys', 0) + s.get('rootUntranslatedCount', 0)
        if untranslated_total > 0:
            lines.append(f"- 仍待人工翻译：{untranslated_total} 键（运行时自动回退英文，可在下次提交中补充 `localization/overlays/` 或 `localization/tm/zh-CN.json`）")
            pending = []
            for p in report.get('plugins', []) or []:
                if p.get('untranslatedCount', 0) > 0:
                    sample = '、'.join(f'`{k}`' for k in (p.get('untranslatedSample') or [])[:5])
                    pending.append(f"  - `{p['name']}`：{p['untranslatedCount']} 键（{sample}）")
            lines.extend(pending)
        else:
            lines.append('- 仍待人工翻译：0 键（全部键均有中文译文）')
        lines.append('')

    # --- pipeline
    lines.append('### 自动构建与发布')
    lines.append('')
    lines.append('- 自动拉取上游整包，重编本次选用的 CN 插件（含全汉化重写版 `Autopot` / `SimpleBars` / `NearestEnemyHighlight` 等）')
    lines.append('- 运行 `GhSimplifier convert/cleanup` 全面简体化并清理繁体残留，再应用 `localization/overlays/` 与翻译记忆库')
    lines.append('- `GhSimplifier convert` 同时为 `GameHelper.dll` 注入 `OverlayLocalization.__CnPluginDisplayName` 补丁，设置界面的插件列表/标题/管理表格自动读取 `plugin.display.*` 中文显示名')
    lines.append('- `RitualHelper` 合并上游 `v1.0.1` 全量功能（延后兑换标记/分类搜索目录/符文大师与符文锻造传奇独立定价/可选诊断定价）并重构为无外部依赖的内存 PCM 提示音（支持音量调节、自定义 WAV 与延后命中提醒）')
    lines.append('- 通过 .NET 10 CLR `verify-load` 验证全部插件可正常加载')
    lines.append('- 两个压缩包的 `Optional-zh-CN` 目录另附 Atlas、LootTracker、RunecraftHelper、SekhemaHelper 和 RitualHelper 独立版简中资源，使用方法见目录内 README.md。')
    lines.append(f'- 发布产物：`PoE2-GameHelper-CN-Full-{version}.zip`、`PoE2-GameHelper-CN-Plugins-{version}.zip`')
    lines.append('')
    return '\n'.join(lines) + '\n'


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument('--check', default='upstream-check.json')
    ap.add_argument('--report', default='localization-report.json')
    ap.add_argument('--version', required=True)
    ap.add_argument('--tag', default='')
    ap.add_argument('--changelog', default='CHANGELOG.md')
    ap.add_argument('--notes-out', default='')
    ap.add_argument('--date', default='')
    ap.add_argument('--force', action='store_true')
    args = ap.parse_args()

    tag = args.tag or f'v{args.version}-cn'
    date_str = args.date or datetime.datetime.now(datetime.timezone.utc).strftime('%Y-%m-%d')
    check = load_json(args.check)
    report = load_json(args.report)

    entry = build_entry(tag, args.version, check, report, date_str)

    if args.notes_out:
        with open(args.notes_out, 'w', encoding='utf-8', newline='\n') as f:
            f.write(entry)

    existing = ''
    if os.path.isfile(args.changelog):
        with open(args.changelog, 'r', encoding='utf-8-sig') as f:
            existing = f.read()

    marker = f'## [{tag}]'
    if marker in existing and not args.force:
        print(f'update_changelog: entry for {tag} already exists, skipping')
        return 0

    if not existing.strip():
        existing = HEADER

    # Insert new entry right after the header (before the first "## [" section).
    idx = existing.find('\n## [')
    if idx == -1:
        new_content = existing.rstrip('\n') + '\n\n' + entry
    else:
        new_content = existing[:idx].rstrip('\n') + '\n\n' + entry + existing[idx:].lstrip('\n')

    with open(args.changelog, 'w', encoding='utf-8', newline='\n') as f:
        f.write(new_content)

    print(f'update_changelog: prepended entry {tag} to {args.changelog}')
    return 0


if __name__ == '__main__':
    sys.exit(main())
