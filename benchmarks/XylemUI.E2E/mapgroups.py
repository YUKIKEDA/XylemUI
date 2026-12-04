"""Splits the difference of two ILC map files into named groups, by regular expressions over the node names, and the rest.
Usage: python -I mapgroups.py <a.map.xml> <b.map.xml> "name=regex" ... [--list name]
A node goes to the first group whose regex it matches (re.search over "Kind Name"); the rest is printed by kind."""
import collections
import io
import re
import sys

NODE = re.compile(r'<(\w+) Name="([^"]*)" Length="(\d+)"')


def load(path):
    nodes = collections.Counter()
    for m in NODE.finditer(io.open(path, encoding='utf-8', errors='replace').read()):
        nodes[m.group(1) + ' ' + m.group(2)] += int(m.group(3))
    return nodes


args = sys.argv[3:]
show = None
if '--list' in args:
    i = args.index('--list')
    show = args[i + 1]
    args = args[:i] + args[i + 2:]
groups = [(g.split('=', 1)[0], re.compile(g.split('=', 1)[1])) for g in args]
a, b = load(sys.argv[1]), load(sys.argv[2])
sums = collections.Counter()
rest = collections.Counter()
members = collections.defaultdict(list)
for key in set(a) | set(b):
    d = b.get(key, 0) - a.get(key, 0)
    if not d:
        continue
    for name, rx in groups:
        if rx.search(key):
            sums[name] += d
            members[name].append((d, key))
            break
    else:
        rest[key.split(' ', 1)[0]] += d
        members['rest'].append((d, key))
total = sum(b.values()) - sum(a.values())
print('total %+d' % total)
for name, _ in groups:
    print('%-24s %+7d' % (name, sums[name]))
print('%-24s %+7d  (%s)' % ('rest', sum(rest.values()), ', '.join('%s %+d' % kv for kv in sorted(rest.items(), key=lambda x: -abs(x[1])) if kv[1])))
if show:
    for d, key in sorted(members[show], key=lambda x: -abs(x[0])):
        print('%+6d %s' % (d, key[:160]))
