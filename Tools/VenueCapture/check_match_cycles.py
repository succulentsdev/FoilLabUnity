"""Count cross-pass bridge cycles whose four keypoints agree in all six pairwise checks."""

import itertools
import json
import sqlite3
import sys
from collections import Counter, defaultdict
from pathlib import Path

import numpy as np

db = Path(sys.argv[1]).resolve()
c = sqlite3.connect(db.as_uri() + "?mode=ro", uri=True)
names = dict(c.execute("select image_id,name from images"))
cross = defaultdict(set)
same = set()
for p, b in c.execute("select pair_id,data from two_view_geometries where rows>0"):
    i, j = divmod(p, 2147483647)
    for x, y in np.frombuffer(b, np.uint32).reshape(-1, 2):
        a, b = (i, int(x)), (j, int(y))
        if names[i].split("/")[0] == names[j].split("/")[0]:
            same.add((a, b))
            same.add((b, a))
        elif names[i].startswith("move/"):
            cross[a].add(b)
        else:
            cross[b].add(a)
by_pair = defaultdict(set)
for a, targets in cross.items():
    for b, d in itertools.combinations(sorted(targets), 2):
        if (b, d) in same:
            by_pair[b, d].add(a)
cycles = []
for (b, d), src in by_pair.items():
    for a, e in itertools.combinations(sorted(src), 2):
        if (a, e) in same:
            cycles.append([a, e, b, d])
support = set(pt for cycle in cycles for pt in cycle)
info = dict(
    total_cycles=len(cycles),
    distinct_keypoints=len(support),
    by_image=dict(Counter(names[i] for i, x in support)),
    cycles=cycles,
)
print(len(cycles), len(support), info["by_image"])
(db.parent / "cycle_support.json").write_text(json.dumps(info, indent=2))
