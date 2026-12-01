import argparse
import json
import re
import sys
from pathlib import Path

GUID = re.compile(r'^guid:\s*([0-9a-fA-F]{32})\s*$', re.MULTILINE)

def audit(assets):
    assets = Path(assets)
    if not assets.is_dir():
        raise ValueError('Assets directory does not exist')
    entries = sorted(p for p in assets.rglob('*') if not any(part.startswith('.') or part.endswith('~') for part in p.relative_to(assets).parts) and not p.is_symlink())
    names = {p.relative_to(assets).as_posix() for p in entries}
    issues, guids = [], {}
    for p in entries:
        name = p.relative_to(assets).as_posix()
        if name.endswith('.meta') and p.is_file():
            if name[:-5] not in names:
                issues.append({'type':'orphan_meta','path':name})
            try:
                match = GUID.search(p.read_text(encoding='utf-8-sig'))
            except (OSError, UnicodeError):
                match = None
            if not match:
                issues.append({'type':'invalid_guid','path':name})
            else:
                guids.setdefault(match.group(1).lower(), []).append(name)
        elif name + '.meta' not in names:
            issues.append({'type':'missing_meta','path':name})
    for guid, paths in sorted(guids.items()):
        if len(paths) > 1:
            issues.append({'type':'duplicate_guid','guid':guid,'paths':paths})
    return issues

def main():
    parser = argparse.ArgumentParser(description='Read-only Unity Assets metadata audit')
    parser.add_argument('assets', type=Path, help='Path to Assets directory')
    parser.add_argument('--json', action='store_true')
    args = parser.parse_args()
    try:
        issues = audit(args.assets)
    except (ValueError, OSError) as exc:
        print(str(exc), file=sys.stderr)
        return 2
    if args.json:
        print(json.dumps(issues, ensure_ascii=False, indent=2))
    else:
        for issue in issues:
            print(issue['type'], issue.get('path', ', '.join(issue.get('paths', []))))
        print(f'{len(issues)} issue(s)')
    return int(bool(issues))

if __name__ == '__main__':
    raise SystemExit(main())
