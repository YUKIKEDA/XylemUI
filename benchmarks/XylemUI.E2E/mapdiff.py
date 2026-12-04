"""Compares two ILC map files (*.map.xml, IlcGenerateMapFile=true): the total of each node kind, and the nodes that differ.
Usage: python -I mapdiff.py <a.map.xml> <b.map.xml> [top]"""
import collections
import io
import re
import sys

NODE = re.compile(r'<(\w+) Name="([^"]*)" Length="(\d+)"')


def load(path):
    nodes = collections.Counter()
    for m in NODE.finditer(io.open(path, encoding='utf-8', errors='replace').read()):
        nodes[(m.group(1), m.group(2))] += int(m.group(3))
    return nodes


a, b = load(sys.argv[1]), load(sys.argv[2])
top = int(sys.argv[3]) if len(sys.argv) > 3 else 40
kinds = collections.Counter()
for (kind, _), v in b.items():
    kinds[kind] += v
for (kind, _), v in a.items():
    kinds[kind] -= v
print('total %+d' % (sum(b.values()) - sum(a.values())))
print('by kind: ' + ', '.join('%s %+d' % kv for kv in sorted(kinds.items(), key=lambda x: -abs(x[1])) if kv[1]))
diff = [(key, b.get(key, 0) - a.get(key, 0)) for key in set(a) | set(b) if b.get(key, 0) != a.get(key, 0)]
diff.sort(key=lambda x: -abs(x[1]))
for (kind, name), d in diff[:top]:
    print('%+6d %-14s %s' % (d, kind, name[:150]))
print('nodes that differ: %d' % len(diff))
if len(sys.argv) > 5:
    # Several groups, each a name=regex; a node goes to the first that matches, else to the rest by kind.
    groups = [(g.split('=', 1)[0], re.compile(g.split('=', 1)[1])) for g in sys.argv[4:]]
    sums = collections.Counter()
    rest = collections.Counter()
    for (kind, name), d in diff:
        for label, pattern in groups:
            if pattern.search(name):
                sums[label] += d
                break
        else:
            rest[kind] += d
    for label, _ in groups:
        print('%-14s %+d' % (label, sums[label]))
    print('rest by kind   ' + ', '.join('%s %+d' % kv for kv in rest.most_common() if kv[1]))
elif len(sys.argv) > 4:
    # The difference split by a regular expression on the node's name: the nodes it matches, and the rest by kind.
    group = re.compile(sys.argv[4])
    matched = sum(d for (kind, name), d in diff if group.search(name))
    rest = collections.Counter()
    for (kind, name), d in diff:
        if not group.search(name):
            rest[kind] += d
    print('matching %r: %+d; the rest: %+d (%s)' % (sys.argv[4], matched, sum(rest.values()),
                                                   ', '.join('%s %+d' % kv for kv in rest.most_common() if kv[1])))
