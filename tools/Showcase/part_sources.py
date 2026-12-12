"""Lists how each mod can be bought (trader money by currency, trader barter, flea, nothing) for showcase planning.
    python part_sources.py <name substring> [...]      print matching mods with their sources
"""
import json, os, sys
sys.path.insert(0, os.path.join(os.path.dirname(__file__), "..", "TestProfile"))
from make_test_profile import Db, TPL_ROUBLES, TPL_DOLLARS, TPL_EUROS, CLS_MOD

SPT = "T:/SPT-4.1/SPT_Runtime"
CUR = {TPL_ROUBLES: "RUB", TPL_DOLLARS: "USD", TPL_EUROS: "EUR"}


def load_sources(db, ll=4):
    tdir = os.path.join(SPT, "SPT_Data", "database", "traders")
    src = {}
    for tid in os.listdir(tdir):
        af = os.path.join(tdir, tid, "assort.json")
        if not os.path.exists(af):
            continue
        assort = json.load(open(af, encoding="utf-8"))
        ql = set()
        qf = os.path.join(tdir, tid, "questassort.json")
        if os.path.exists(qf):
            for g in json.load(open(qf, encoding="utf-8")).values():
                ql.update(g.keys())
        for it in assort.get("items", []):
            if it.get("parentId") != "hideout":
                continue
            lvl = assort.get("loyal_level_items", {}).get(it["_id"], 1)
            for scheme in assort.get("barter_scheme", {}).get(it["_id"], []):
                if len(scheme) == 1 and scheme[0]["_tpl"] in CUR:
                    kind = CUR[scheme[0]["_tpl"]]
                    desc = f"{kind} {int(scheme[0]['count'])}"
                else:
                    kind = "BARTER"
                    desc = ", ".join(f"{int(r['count'])}x {db.name(r['_tpl'])}" for r in scheme)
                src.setdefault(it["_tpl"], []).append((kind, db.trader_name(tid), lvl, it["_id"] in ql, desc, scheme))
    return src


def describe(db, src, tpl):
    out = []
    for kind, trader, lvl, quest, desc, _ in src.get(tpl, []):
        out.append(f"{kind}:{trader} LL{lvl}{' QUEST' if quest else ''} [{desc}]")
    flea = db.props(tpl).get("CanSellOnRagfair", False)
    out.append("flea" if flea else "NO-FLEA")
    return "; ".join(out)


if __name__ == "__main__":
    db = Db(SPT)
    src = load_sources(db)
    for q in sys.argv[1:]:
        for tpl in db.real_items():
            if not db.is_a(tpl, CLS_MOD):
                continue
            if q.lower() in db.full_name(tpl).lower() or q.lower() in db.name(tpl).lower():
                print(f"{tpl}  {db.name(tpl):22s} | {db.full_name(tpl)[:60]:60s} | {describe(db, src, tpl)}")
