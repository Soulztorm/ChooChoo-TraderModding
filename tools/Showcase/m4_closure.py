import sys, os
sys.path.insert(0, os.path.dirname(__file__))
from part_sources import *
db = Db(SPT); src = load_sources(db)
root = sys.argv[1] if len(sys.argv) > 1 else "5447a9cd4bdc2dbd208b4567"
seen, todo = set(), [root]
parent_of = {}
while todo:
    t = todo.pop()
    for s in db.props(t).get("Slots", []):
        for c in db.compatible(t, s["_name"]):
            if c not in seen:
                seen.add(c); parent_of[c] = (t, s["_name"]); todo.append(c)
def kinds(t):
    ks = {k for k, *_ in src.get(t, [])}
    return ks
cats = {"EUR": [], "BARTER_ONLY": [], "NOTHING": [], "FLEA_ONLY": []}
for t in seen:
    ks = kinds(t); flea = db.props(t).get("CanSellOnRagfair", False)
    money = ks & {"RUB", "USD", "EUR"}
    if "EUR" in ks: cats["EUR"].append(t)
    if not money and "BARTER" in ks: cats["BARTER_ONLY"].append(t)
    if not ks and flea: cats["FLEA_ONLY"].append(t)
    if not ks and not flea: cats["NOTHING"].append(t)
for k in ("EUR", "BARTER_ONLY", "NOTHING"):
    print("==", k, len(cats[k]))
    for t in sorted(cats[k], key=db.name):
        p = parent_of[t]
        print(f"  {t} {db.name(t):20s} | {db.full_name(t)[:55]:55s} | slot {p[1]} of {db.name(p[0])} | {describe(db, src, t)[:110]}")
print("== FLEA_ONLY", len(cats["FLEA_ONLY"]))
