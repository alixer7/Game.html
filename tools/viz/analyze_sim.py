"""Quick tactical statistics from a sim_test.gd dump (JSON frames every 15 ticks).

usage: python analyze_sim.py dump.json
"""
import json
import sys

frames = json.load(open(sys.argv[1]))
HL, HW = 52.5, 34.0


def team_x(x, d):
    return x * d / HL


hist = {0: [0] * 10, 1: [0] * 10}
shape = {0: {"att": [], "def": []}, 1: {"att": [], "def": []}}
final_third = {0: 0, 1: 0}
prev_ft = {0: False, 1: False}
for f in frames:
    if f["ph"] != 1:
        continue
    o = f["o"]
    dirs = f["dir"]
    bx = f["b"][0]
    for t in (0, 1):
        outf = [p for p in f["p"] if p[0] == t and p[6] != "GK"]
        xs = sorted(team_x(p[2], dirs[t]) for p in outf)
        if not xs:
            continue
        bt = team_x(bx, dirs[t])
        rec = (bt, xs[0], sum(xs) / len(xs), xs[-1], xs[-1] - xs[0])
        if o is not None and o[0] == t:
            hist[t][min(9, max(0, int((bt + 1) * 5)))] += 1
            shape[t]["att"].append(rec)
            inft = bt > 0.33
            if inft and not prev_ft[t]:
                final_third[t] += 1
            prev_ft[t] = inft
        elif o is not None:
            shape[t]["def"].append(rec)
            prev_ft[t] = False


def avg(rows, i):
    return sum(r[i] for r in rows) / max(1, len(rows))


for t in (0, 1):
    print("team", t, "ball zone hist (own goal -> opp goal):", hist[t])
    print("   final third entries:", final_third[t])
    for k in ("att", "def"):
        rows = shape[t][k]
        print("   %s n=%d ball %.2f  deepest %.2f  mean %.2f  highest %.2f  length %.1f m" % (
            k, len(rows), avg(rows, 0), avg(rows, 1), avg(rows, 2), avg(rows, 3), avg(rows, 4) * HL))
