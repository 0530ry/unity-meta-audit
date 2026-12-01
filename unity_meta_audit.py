"""Read-only metadata and serialized-reference checks for Unity projects."""
import argparse
import json
import os
import re
import sys
from pathlib import Path

VERSION = '0.2.0'
GUID = re.compile(r'^guid:[ \t]*([0-9a-fA-F]{32})[ \t]*\r?$', re.MULTILINE)
HEX = re.compile(r'[0-9a-fA-F]{32}')
PPTR = re.compile(r'\{[ \t]*fileID:[ \t]*(-?\d+)[ \t]*,[ \t]*guid:[ \t]*([0-9a-fA-F]{32})\b')
SERIALIZED = {'.unity', '.prefab', '.asset', '.mat', '.anim', '.controller',
              '.overridecontroller', '.playable', '.mask', '.physicmaterial',
              '.physicsmaterial2d', '.spriteatlas', '.terrainlayer', '.rendertexture'}
BUILTIN = {'0'*32} | {'0'*16 + c + '0'*15 for c in 'def'}

def entries(root):
    """Skip hidden paths, Unity ignored suffixes, and symbolic links."""
    def onerror(exc):
        raise exc
    def allowed(p):
        return not (p.name.startswith('.') or p.name.endswith('~') or p.is_symlink())
    for base, dirs, files in os.walk(root, onerror=onerror, followlinks=False):
        parent = Path(base)
        dirs[:] = sorted(d for d in dirs if allowed(parent / d))
        yield from (parent / d for d in dirs)
        yield from (parent / f for f in sorted(files) if allowed(parent / f))

def read_guid(path):
    match = GUID.search(path.read_text(encoding='utf-8-sig'))
    return match.group(1).lower() if match else None

def inventory(assets):
    root = Path(assets)
    if not root.is_dir():
        raise ValueError('Assets directory does not exist: ' + str(root))
    items = sorted(entries(root))
    names = {p.relative_to(root).as_posix() for p in items}
    issues, mapping, guids = [], {}, {}
    for p in items:
        name = p.relative_to(root).as_posix()
        if name.endswith('.meta') and p.is_file():
            if name[:-5] not in names:
                issues.append({'type':'orphan_meta','path':name})
            try:
                guid = read_guid(p)
            except (OSError, UnicodeError) as exc:
                issues.append({'type':'unreadable_meta','path':name,'detail':str(exc)})
                continue
            if not guid:
                issues.append({'type':'invalid_guid','path':name})
                continue
            guids.setdefault(guid, []).append(name)
            if name[:-5] in names:
                mapping[name[:-5]] = guid
        elif name + '.meta' not in names:
            issues.append({'type':'missing_meta','path':name})
    for guid, paths in sorted(guids.items()):
        if len(paths) > 1:
            issues.append({'type':'duplicate_guid','guid':guid,'paths':paths})
    return issues, mapping, items

def audit(assets):
    return inventory(assets)[0]

def external_guids(roots):
    known = set()
    for root in map(Path, roots):
        if not root.is_dir():
            raise ValueError('External directory does not exist: ' + str(root))
        for path in entries(root):
            if path.suffix == '.meta' and path.is_file():
                try:
                    guid = read_guid(path)
                except UnicodeError as exc:
                    raise ValueError('Cannot decode metadata: ' + str(path)) from exc
                if guid:
                    known.add(guid)
    return known

def references(assets, items, mapping, roots=(), allow=()):
    known = set(mapping.values()) | BUILTIN | external_guids(roots)
    for guid in allow:
        if not HEX.fullmatch(guid):
            raise ValueError('Invalid --allow-guid: ' + guid)
        known.add(guid.lower())
    issues = []
    for path in items:
        if path.suffix.lower() not in SERIALIZED or not path.is_file():
            continue
        name = path.relative_to(assets).as_posix()
        try:
            with path.open('rb') as stream:
                header = stream.read(256).lstrip(b'\xef\xbb\xbf \t\r\n')
                if not header.startswith((b'%YAML', b'--- !u!')):
                    continue
                stream.seek(0)
                for number, line in enumerate(stream, 1):
                    for match in PPTR.finditer(line.decode('utf-8', errors='replace')):
                        file_id, guid = match.groups()
                        guid = guid.lower()
                        if int(file_id) != 0 and guid not in known:
                            issues.append({'type':'unresolved_reference','path':name,
                                           'line':number,'guid':guid})
        except OSError as exc:
            issues.append({'type':'unreadable_asset','path':name,'detail':str(exc)})
    return issues

def load_snapshot(path):
    with Path(path).open(encoding='utf-8-sig') as stream:
        data = json.load(stream)
    if not isinstance(data, dict) or data.get('schema') != 1 or not isinstance(data.get('guids'), dict):
        raise ValueError('Unsupported snapshot schema')
    values = data['guids']
    if any(not isinstance(v, str) or not HEX.fullmatch(v) for v in values.values()):
        raise ValueError('Invalid GUID in snapshot')
    return {k:v.lower() for k,v in values.items()}

def compare(baseline, current):
    """Only flag changed GUIDs at unchanged paths; moves/deletions are not errors."""
    return [{'type':'guid_changed','path':path,'old_guid':baseline[path],
             'guid':current[path]} for path in sorted(baseline.keys() & current.keys())
            if baseline[path] != current[path]]

def main(argv=None):
    parser = argparse.ArgumentParser(description='Read-only Unity Assets metadata audit')
    parser.add_argument('--version', action='version', version=VERSION)
    parser.add_argument('assets', type=Path, help='Path to Assets directory')
    parser.add_argument('--json', action='store_true', help='JSON diagnostics')
    parser.add_argument('--references', action='store_true', help='Check text-serialized references')
    parser.add_argument('--external-root', action='append', default=[], type=Path,
                        help='Additional package metadata directory; repeat as needed')
    parser.add_argument('--allow-guid', action='append', default=[], help='Known external GUID; repeat as needed')
    parser.add_argument('--snapshot', action='store_true', help='Print clean GUID inventory as JSON')
    parser.add_argument('--baseline', type=Path, help='Compare against saved GUID inventory')
    args = parser.parse_args(argv)
    if args.snapshot and (args.baseline or args.references or args.json):
        parser.error('--snapshot cannot be combined with --baseline, --references or --json')
    if (args.external_root or args.allow_guid) and not args.references:
        parser.error('--external-root and --allow-guid require --references')
    try:
        issues, mapping, items = inventory(args.assets)
        if args.references:
            issues.extend(references(args.assets, items, mapping, args.external_root, args.allow_guid))
        if args.baseline:
            issues.extend(compare(load_snapshot(args.baseline), mapping))
    except (ValueError, OSError, UnicodeError) as exc:
        print(str(exc), file=sys.stderr)
        return 2
    if args.snapshot:
        if issues:
            print(json.dumps(issues, ensure_ascii=False), file=sys.stderr)
            return 1
        print(json.dumps({'schema':1, 'guids':mapping}, ensure_ascii=True, indent=2, sort_keys=True))
        return 0
    if args.json:
        print(json.dumps(issues, ensure_ascii=False, indent=2))
    else:
        for issue in issues:
            where = issue.get('path', ', '.join(issue.get('paths', [])))
            if 'line' in issue:
                where += ':' + str(issue['line'])
            detail = {k:v for k,v in issue.items() if k not in ('type','path','paths','line')}
            print(issue['type'], where, json.dumps(detail, ensure_ascii=False) if detail else '')
        print(f'{len(issues)} issue(s)')
    return int(bool(issues))

if __name__ == '__main__':
    raise SystemExit(main())
