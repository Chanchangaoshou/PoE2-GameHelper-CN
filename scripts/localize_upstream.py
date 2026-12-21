#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""Apply CN localization overlays and auto-fill new upstream keys.

Pipeline (called by scripts/build-and-package.ps1 after GhSimplifier convert/cleanup
and after the custom CN plugins have been overlaid onto the upstream directory):

1. Apply ``localization/overlays/<Plugin>/zh-CN.json`` (and ``_root`` -> root
   ``Localization/zh-CN.json``) on top of the Simplified-converted upstream files.
2. For every remaining key that exists in a plugin's ``en-US.json`` but is missing
   (or empty) in ``zh-CN.json``, look up the English text in the translation memory
   ``localization/tm/zh-CN.json`` (built from all previously translated plugins).
3. Write back ``zh-CN.json`` only when its content actually changed and emit a
   machine-readable report (``localization-report.json``) plus a Markdown summary
   used for CHANGELOG / release notes.

The script never deletes keys that are only present in ``zh-CN.json`` (DLL-referenced
keys that upstream forgot to add to ``en-US.json`` are preserved).
"""
from __future__ import annotations

import argparse
import datetime
import json
import os
import re
import sys

SCHEMA_VERSION = 1
UNTRANSLATED_SAMPLE_LIMIT = 40


def load_json(path):
    if not os.path.isfile(path):
        return None
    with open(path, 'r', encoding='utf-8-sig') as f:
        data = json.load(f)
    if not isinstance(data, dict):
        raise ValueError(f'{path}: expected a JSON object')
    return data


def load_overlay(path, en):
    """Same key, different units/parameters: use the old translation only on an exact source match."""
    overlay = load_json(path)
    if overlay is not None:
        legacy = load_json(os.path.join(os.path.dirname(path), 'legacy.json')) or {}
        for key, pair in legacy.items():
            if en.get(key) == pair['en']:
                overlay[key] = pair['zh']
    return overlay


def write_json_if_changed(path, data):
    text = json.dumps(data, ensure_ascii=False, indent=2) + '\n'
    old = None
    if os.path.isfile(path):
        with open(path, 'r', encoding='utf-8-sig') as f:
            old = f.read()
    if old == text:
        return False
    os.makedirs(os.path.dirname(path), exist_ok=True)
    with open(path, 'w', encoding='utf-8', newline='\n') as f:
        f.write(text)
    return True


def is_translatable(value):
    return isinstance(value, str) and value.strip() != ''


def merge_localization(en, existing, overlay, tm, has_overlay=False):
    """Merge one localization file set and return (merged, stats).

    When a CN overlay exists it is the authoritative schema for that plugin:
    stale keys left in the upstream zh-CN.json that are neither in en-US.json nor
    in the overlay (e.g. StashUtility's old key schema) are dropped.
    """
    en = en if isinstance(en, dict) else {}
    existing = existing if isinstance(existing, dict) else {}
    overlay = overlay if isinstance(overlay, dict) else {}

    merged = {}
    stats = {
        'overlayKeys': len(overlay),
        'overlayApplied': 0,
        'existingKeys': len(existing),
        'tmFilled': 0,
        'untranslated': [],
        'overlayOnlyKeys': 0,
        'staleKeysDropped': 0,
    }

    # Order: en-US keys first (matches upstream layout), then zh-only keys, then overlay-only keys.
    ordered_keys = list(en.keys())
    for k in existing.keys():
        if k in en or k in ordered_keys:
            continue
        # Keys injected by GhSimplifier (plugin.display.* / plugin.summary.*) or any other
        # plugin.* metadata must survive even when they are not listed in the overlay.
        if has_overlay and k not in overlay and not k.startswith('plugin.'):
            stats['staleKeysDropped'] += 1
            continue
        ordered_keys.append(k)
    for k in overlay.keys():
        if k not in en and k not in existing and k not in ordered_keys:
            ordered_keys.append(k)

    for key in ordered_keys:
        ov = overlay.get(key)
        ex = existing.get(key)
        en_val = en.get(key)
        if is_translatable(ov):
            merged[key] = ov
            if key in overlay:
                stats['overlayApplied'] += 1
            if key not in en:
                stats['overlayOnlyKeys'] += 1
            continue
        if is_translatable(ex) and (not has_overlay or key in en or key.startswith('plugin.')):
            merged[key] = ex
            continue
        if is_translatable(en_val):
            hit = tm.get(en_val.strip())
            if hit:
                merged[key] = hit
                stats['tmFilled'] += 1
            else:
                stats['untranslated'].append(key)
            continue
        # Neither overlay/existing nor en-US has text: keep overlay/existing non-string values if any.
        if key in overlay:
            merged[key] = overlay[key]
        elif key in existing and (not has_overlay or key in en or key.startswith('plugin.')):
            merged[key] = existing[key]

    return merged, stats


def build_translation_memory(upstream, repo, overlay_root, manual_tm):
    """Build an EN->ZH translation memory at runtime.

    Sources (higher priority last):
      1. Every upstream plugin's existing en-US.json <-> zh-CN.json pairs (after
         GhSimplifier simplified them) plus the root Localization pair;
      2. Repo bundled plugin localizations (plugins/<p>/Localization);
      3. All CN overlays (en-US.json from the same plugin dir <-> overlay zh-CN.json);
      4. Manual glossary localization/tm/zh-CN.json.
    """
    pairs = {}
    conflicts = {}

    def add(en, zh):
        if not isinstance(en, str) or not isinstance(zh, str):
            return
        e = en.strip()
        z = zh.strip()
        if len(e) < 2 or len(e) > 300 or not z or e == z:
            return
        if not any('\u4e00' <= ch <= '\u9fff' for ch in z):
            return
        if e in pairs and pairs[e] != z:
            conflicts[e] = conflicts.get(e, 0) + 1
            return
        pairs[e] = z

    def ingest(en, zh):
        if isinstance(en, dict) and isinstance(zh, dict):
            for k, v in en.items():
                if k in zh:
                    add(v, zh[k])

    def load_dict(path):
        try:
            return load_json(path) or {}
        except Exception:
            return {}

    root_en = load_dict(os.path.join(upstream, 'Localization', 'en-US.json'))
    root_zh = load_dict(os.path.join(upstream, 'Localization', 'zh-CN.json'))
    ingest(root_en, root_zh)

    plugins_dir = os.path.join(upstream, 'Plugins')
    if os.path.isdir(plugins_dir):
        for name in sorted(os.listdir(plugins_dir)):
            loc = os.path.join(plugins_dir, name, 'Localization')
            if not os.path.isdir(loc):
                continue
            en = load_dict(os.path.join(loc, 'en-US.json'))
            zh = load_dict(os.path.join(loc, 'zh-CN.json'))
            ingest(en, zh)
            ov = load_overlay(os.path.join(overlay_root, name, 'zh-CN.json'), en)
            ingest(en, ov)

    repo_plugins = os.path.join(repo, 'plugins')
    if os.path.isdir(repo_plugins):
        for name in sorted(os.listdir(repo_plugins)):
            loc = os.path.join(repo_plugins, name, 'Localization')
            if not os.path.isdir(loc):
                continue
            ingest(load_dict(os.path.join(loc, 'en-US.json')), load_dict(os.path.join(loc, 'zh-CN.json')))

    root_ov = load_dict(os.path.join(overlay_root, '_root', 'zh-CN.json'))
    ingest(root_en, root_ov)

    # Manual glossary wins.
    for k, v in (manual_tm or {}).items():
        if isinstance(k, str) and isinstance(v, str) and v.strip():
            pairs[k.strip()] = v.strip()

    return pairs, conflicts


def coverage(en_keys, zh):
    total = len(en_keys)
    if total == 0:
        return 100.0
    translated = sum(1 for k in en_keys if is_translatable(zh.get(k)))
    return round(100.0 * translated / total, 2)


def process_dir(label, loc_dir, overlay_path, tm, write=True):
    en_path = os.path.join(loc_dir, 'en-US.json')
    zh_path = os.path.join(loc_dir, 'zh-CN.json')
    en = load_json(en_path) or {}
    existing = load_json(zh_path) or {}
    overlay = load_overlay(overlay_path, en) if overlay_path else None

    if overlay is None and not os.path.isfile(zh_path):
        # No overlay and no zh-CN.json -> nothing to do (plugin has no localization).
        return None

    merged, stats = merge_localization(en, existing, overlay or {}, tm, has_overlay=overlay is not None)
    # A non-empty translation is not usable if it lost a numbered .NET format argument.
    for key, source in en.items():
        if is_translatable(source) and is_translatable(merged.get(key)):
            pattern = r'(?<!\{)\{\d+[^{}]*\}'
            if sorted(re.findall(pattern, source)) != sorted(re.findall(pattern, merged[key])):
                raise ValueError(f'{label}.{key}: format arguments differ between en-US and zh-CN')
    changed = False
    if write and (overlay is not None or os.path.isfile(zh_path)):
        changed = write_json_if_changed(zh_path, merged)

    en_keys = [k for k, v in en.items() if is_translatable(v)]
    entry = {
        'name': label,
        'enKeys': len(en_keys),
        'zhKeys': len(merged),
        'translatedEnKeys': sum(1 for k in en_keys if is_translatable(merged.get(k))),
        'coveragePercent': coverage(en_keys, merged),
        'overlayKeys': stats['overlayKeys'],
        'overlayApplied': stats['overlayApplied'],
        'overlayOnlyKeys': stats['overlayOnlyKeys'],
        'staleKeysDropped': stats['staleKeysDropped'],
        'tmFilled': stats['tmFilled'],
        'untranslatedCount': len(stats['untranslated']),
        'untranslatedSample': stats['untranslated'][:UNTRANSLATED_SAMPLE_LIMIT],
        'changed': changed,
        'hasEnUs': os.path.isfile(en_path),
    }
    return entry


def build_markdown(report):
    s = report['summary']
    lines = []
    lines.append(f"### 本地化状态（上游 v{report['upstreamVersion']}）")
    lines.append('')
    lines.append(f"- 扫描插件：{s['pluginsScanned']} 个，其中含本地化文件 {s['pluginsWithLocalization']} 个")
    lines.append(f"- 覆盖 overlay 的插件：{s['overlayPlugins']} 个（含根目录 `Localization`：{'是' if s['rootOverlayApplied'] else '否'}）")
    lines.append(f"- 插件翻译覆盖率：{s['translatedKeys']}/{s['enKeys']}（{s['coveragePercent']}%）")
    lines.append(f"- 翻译记忆库自动补全新增键：{s['tmFilledKeys']} 个；仍待人工翻译：{s['untranslatedKeys']} 个")
    if s.get('staleKeysDropped', 0) > 0:
        lines.append(f"- 清理上游已过时的旧键：{s['staleKeysDropped']} 个")
    lines.append(f"- 根目录主程序语言文件：{s['rootTranslatedKeys']}/{s['rootEnKeys']}（{s['rootCoveragePercent']}%）")
    lines.append('')
    if s['untranslatedKeys'] > 0:
        lines.append('待翻译键（前 20 个插件）：')
        lines.append('')
        lines.append('| 插件 | 待翻译键数 | 示例键 |')
        lines.append('| :--- | ---: | :--- |')
        for p in report['plugins']:
            if p['untranslatedCount'] > 0:
                sample = ', '.join(f'`{k}`' for k in p['untranslatedSample'][:5])
                lines.append(f"| `{p['name']}` | {p['untranslatedCount']} | {sample} |")
        lines.append('')
    return '\n'.join(lines) + '\n'


def main():
    ap = argparse.ArgumentParser(description='Apply CN localization overlays and auto-fill new upstream keys.')
    ap.add_argument('--upstream', required=True, help='GameHelper root directory (extracted upstream + built CN plugins)')
    ap.add_argument('--repo', default=os.path.abspath(os.path.join(os.path.dirname(__file__), '..')), help='CN repository root')
    ap.add_argument('--version', default='unknown', help='Upstream GameHelper version')
    ap.add_argument('--report', default='', help='Report JSON path (default: <repo>/localization-report.json)')
    ap.add_argument('--markdown', default='', help='Optional Markdown summary output path')
    ap.add_argument('--check', action='store_true', help='Dry-run: do not write any file')
    args = ap.parse_args()

    upstream = os.path.abspath(args.upstream)
    repo = os.path.abspath(args.repo)
    report_path = args.report or os.path.join(repo, 'localization-report.json')
    overlay_root = os.path.join(repo, 'localization', 'overlays')
    tm_path = os.path.join(repo, 'localization', 'tm', 'zh-CN.json')

    if not os.path.isdir(os.path.join(upstream, 'Plugins')):
        print(f'ERROR: {upstream}/Plugins not found', file=sys.stderr)
        return 2

    manual_tm = load_json(tm_path) or {}
    manual_tm = {k: v for k, v in manual_tm.items() if isinstance(k, str) and isinstance(v, str) and v.strip()}

    plugins_dir = os.path.join(upstream, 'Plugins')
    plugin_names = sorted(d for d in os.listdir(plugins_dir) if os.path.isdir(os.path.join(plugins_dir, d)))
    overlay_names = []
    if os.path.isdir(overlay_root):
        overlay_names = sorted(d for d in os.listdir(overlay_root) if os.path.isdir(os.path.join(overlay_root, d)))

    tm, tm_conflicts = build_translation_memory(upstream, repo, overlay_root, manual_tm)
    print(f"translation memory: {len(tm)} entries (auto pairs + {len(manual_tm)} manual glossary terms, {len(tm_conflicts)} ambiguous EN strings skipped)")

    results = []
    skipped_overlays = []
    scanned = 0
    with_loc = 0

    # --- root Localization (main application overlay)
    root_loc = os.path.join(upstream, 'Localization')
    root_overlay = os.path.join(overlay_root, '_root', 'zh-CN.json')
    root_entry = None
    if os.path.isdir(root_loc):
        root_entry = process_dir('_root', root_loc, root_overlay if os.path.isfile(root_overlay) else None, tm, write=not args.check)
    root_overlay_applied = bool(root_entry and root_entry['overlayApplied'] > 0)

    # --- plugin localizations
    for name in plugin_names:
        loc_dir = os.path.join(plugins_dir, name, 'Localization')
        has_loc_dir = os.path.isdir(loc_dir)
        overlay_path = os.path.join(overlay_root, name, 'zh-CN.json')
        # Match the actual release dictionary, not the installed GH version or Git tag.
        if name in ('RitualHelper', 'RunecraftHelper'):
            keys = load_json(os.path.join(loc_dir, 'en-US.json')) or {}
            if ((name == 'RitualHelper' and 'tab.defer' in keys) or
                    (name == 'RunecraftHelper' and 'exp.strategy' in keys)):
                overlay_path = os.path.join(repo, 'localization', 'standalone', name, 'zh-CN.json')
        has_overlay = os.path.isfile(overlay_path)

        if not has_loc_dir and not has_overlay:
            continue
        if not has_loc_dir and has_overlay and not args.check:
            os.makedirs(loc_dir, exist_ok=True)

        if has_overlay and not has_loc_dir and args.check:
            # treat as pure overlay
            pass

        if has_loc_dir or has_overlay:
            entry = process_dir(name, loc_dir, overlay_path if has_overlay else None, tm, write=not args.check)
            if entry is not None:
                scanned += 1
                if entry['hasEnUs'] or entry['zhKeys'] > 0:
                    with_loc += 1
                results.append(entry)

    applied_overlays = set(r['name'] for r in results if r['overlayKeys'] > 0)
    for ov in overlay_names:
        if ov == '_root':
            continue
        if ov not in applied_overlays:
            skipped_overlays.append(ov)

    en_keys_total = sum(r['enKeys'] for r in results)
    translated_total = sum(r['translatedEnKeys'] for r in results)
    tm_filled = sum(r['tmFilled'] for r in results)
    untranslated = sum(r['untranslatedCount'] for r in results)
    stale_dropped = sum(r['staleKeysDropped'] for r in results) + ((root_entry or {}).get('staleKeysDropped', 0))

    summary = {
        'pluginsScanned': scanned,
        'pluginsWithLocalization': with_loc,
        'overlayPlugins': len([o for o in applied_overlays]),
        'overlayPluginsConfigured': len([o for o in overlay_names if o != '_root']),
        'rootOverlayApplied': root_overlay_applied,
        'enKeys': en_keys_total,
        'translatedKeys': translated_total,
        'coveragePercent': round(100.0 * translated_total / en_keys_total, 2) if en_keys_total else 100.0,
        'tmFilledKeys': tm_filled,
        'untranslatedKeys': untranslated,
        'staleKeysDropped': stale_dropped,
        'rootEnKeys': root_entry['enKeys'] if root_entry else 0,
        'rootTranslatedKeys': root_entry['translatedEnKeys'] if root_entry else 0,
        'rootCoveragePercent': root_entry['coveragePercent'] if root_entry else 100.0,
        'rootTmFilled': root_entry['tmFilled'] if root_entry else 0,
        'rootUntranslatedCount': root_entry['untranslatedCount'] if root_entry else 0,
        'skippedOverlays': skipped_overlays,
        'translationMemoryEntries': len(tm),
        'translationMemoryManualEntries': len(manual_tm),
        'translationMemoryAmbiguousSkipped': len(tm_conflicts),
    }

    report = {
        'schemaVersion': SCHEMA_VERSION,
        'generatedUtc': datetime.datetime.now(datetime.timezone.utc).strftime('%Y-%m-%dT%H:%M:%SZ'),
        'upstreamVersion': args.version,
        'dryRun': bool(args.check),
        'translationMemoryEntries': len(tm),
        'summary': summary,
        'root': root_entry,
        'plugins': results,
    }

    if not args.check:
        with open(report_path, 'w', encoding='utf-8', newline='\n') as f:
            json.dump(report, f, ensure_ascii=False, indent=2)
            f.write('\n')

    md = build_markdown(report)
    if args.markdown and not args.check:
        with open(args.markdown, 'w', encoding='utf-8', newline='\n') as f:
            f.write(md)

    print(f"localize_upstream: upstream v{args.version}, plugins scanned={scanned}, overlays applied={summary['overlayPlugins']}/{summary['overlayPluginsConfigured']}")
    print(f"  plugin keys: {translated_total}/{en_keys_total} translated ({summary['coveragePercent']}%), TM filled={tm_filled}, untranslated={untranslated}")
    if root_entry:
        print(f"  root keys:   {root_entry['translatedEnKeys']}/{root_entry['enKeys']} translated ({root_entry['coveragePercent']}%), overlayApplied={root_entry['overlayApplied']}")
    if skipped_overlays:
        print(f"  skipped overlays (plugin missing in upstream): {', '.join(skipped_overlays)}")
    print(md)
    return 0


if __name__ == '__main__':
    sys.exit(main())
