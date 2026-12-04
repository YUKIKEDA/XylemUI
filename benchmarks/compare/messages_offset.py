# Reads the JSON lines of messages-offset.ps1 and prints, for each case and build, the median of the runs' medians, their range, and
# the range of the batches; whether a run had all four selections slow; and how the slow batches (over 1.1 times the case's median
# batch) sit against the multiplication chain timed beside them.
#   python benchmarks/compare/messages_offset.py <file.jsonl>
import json
import statistics
import sys

BATCHES = range(7)
SLOW = 1.10
CHAIN = 0.69  # between the chain's two states of 0.65 to 0.68 and of 0.69 and up, in nanoseconds a step
SELECTIONS = ('select_long', 'select_decimal', 'select_ordinal_long', 'select_ordinal_decimal')

with open(sys.argv[1], encoding='utf-8-sig') as lines:
    runs = [json.loads(line) for line in lines if line.strip()]
names = [key[: -len('_ns_p50')] for key in runs[0]['result'] if key.endswith('_ns_p50')]
builds = {build: [r['result'] for r in runs if r['build'] == build] for build in ('base', 'head')}

print('case | build | runs | median | runs min-max | batches min-max')
batches = []
for name in names:
    for build, results in builds.items():
        medians = [r[f'{name}_ns_p50'] for r in results]
        times = [r[f'{name}_ns_{i}'] for r in results for i in BATCHES]
        middle = statistics.median(times)
        batches += [(r[f'{name}_ns_{i}'] / middle, r[f'{name}_chain_{i}'], name) for r in results for i in BATCHES]
        print(f'{name} | {build} | {len(results)} | {statistics.median(medians):.1f} | {min(medians):.1f}-{max(medians):.1f}'
              f' | {min(times):.1f}-{max(times):.1f}')

for key in ('bytes', 'gc', 'jit'):
    print(key, sorted({r['result'][f'{name}_{key}'] for r in runs for name in names}))

for run in runs:
    middle = {n: statistics.median(r[f'{n}_ns_p50'] for r in builds[run['build']]) for n in SELECTIONS}
    ratios = [run['result'][f'{n}_ns_p50'] / middle[n] for n in SELECTIONS]
    if min(ratios) > 1.02:
        print('all four selections over 2 % slow: run', run['run'], run['build'], [round(r, 2) for r in ratios])

slow = [b for b in batches if b[0] > SLOW]
rest = [b for b in batches if b[0] <= SLOW]
print(f'slow batches {len(slow)} of {len(batches)}, the slowest {max(b[0] for b in batches):.2f} times the median;'
      f' chain at {CHAIN} ns or over: {sum(b[1] >= CHAIN for b in slow)} of {len(slow)} slow,'
      f' {sum(b[1] >= CHAIN for b in rest)} of {len(rest)} others')
print('busiest other process in a run, CPU s:', max((r['busiest_during'][0]['cpu_s'], r['busiest_during'][0]['name'], r['run']) for r in runs))
