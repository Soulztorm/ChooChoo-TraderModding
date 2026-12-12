"""
Generates (or resets) the "Showcase" profile used for the mod page screenshots.

Mid game: level 28, Prapor / Therapist / Skier / Jaeger LL3, Peacekeeper / Mechanic / Ragman LL2,
so the trader only view actually hides a good part of the M4 parts.

    python make_showcase_profile.py            (SPT server stopped)

Log into "Showcase", Character > right click the M4A1 > Edit build, then Open > a build:

"Meta M4" (hero, highlights, detach, quick buy): the M4A1 in the stash already carries most of it (blue).
    KAC front sight   -> $ trader            GF MOD3 foregrip -> ₽ trader
    Specter SS mount  -> flea (PK LL3)       CompM4           -> loose in the stash (green)
    LRP mount         -> on the HK416, trader sells it (yellow), Detach pulls it
    CTR FDE stock     -> on the HK416, no trader sells it (orange), Detach pulls it
  Magazine dropdown has all four highlight colors: GEN M3 on the gun (blue), loose STANAG (green),
  HK Steel on the HK416s (yellow), MAG5-60 on the second HK416 (orange: no flea, only PK LL3 sells it).
  Grip dropdown (trader only view) is short and good for Alt + ergo.

"Meta M4 (all sources)" (build cost panel with every row, barters): Meta M4 plus
    TD120001 grip     -> barter (Skier LL3: 3x Chainlet + Vase, both in the stash)
    Beta C-Mag        -> barter you can't pay -> "+1 part not buyable"
  (no € part: at these loyalty levels every M4 part sold for euros is cheaper in dollars)
"""

import copy
import json
import os
import sys

sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "TestProfile"))
from make_test_profile import Builder, Grid, IdGen, prepare_profile, TPL_ROUBLES, TPL_DOLLARS, TPL_EUROS

PROFILE_ID = "7e57000000000000000000b1"
SCAV_ID = "7e57000000000000000000b2"
PROFILE_AID = 7357002
PROFILE_NAME = "Showcase"

PLAYER_LEVEL = 28
TRADER_LL = {"Prapor": 3, "Therapist": 3, "Skier": 3, "Jaeger": 3, "Peacekeeper": 2, "Mechanic": 2, "Ragman": 2}

TD_GRIP = "5b07db875acfc40dc528a5f6"      # barter only (Skier LL3)
C_MAG = "6761765f1f08ed5e8800b7a6"        # barter only, payment not in the stash -> not buyable
MAG5_60 = "544a37c44bdc2d25388b4567"      # on HK416 #2: no flea, only Peacekeeper LL3 (we are LL2) -> orange
STANAG = "55d4887d4bdc2d962f8b4570"       # loose -> green magazine
A2_GRIP = "55d4b9964bdc2d1d4e8b456e"      # loose -> green
GRAL_S = "59db3a1d86f77429e05b4e92"       # on HK416 #2, PK LL4 -> orange


def preset_by_name(db, name):
    for p in db.presets.values():
        if p.get("_name") == name:
            return p
    sys.exit(f"Preset {name} not found")


def main():
    spt = os.path.normpath(os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "..", "..", "..", "SPT_Runtime"))
    if len(sys.argv) > 1:
        spt = sys.argv[1]
    db, prof, pmc, inv, stash_id, equipment_id, by_id, profiles_dir, base_path = prepare_profile(
        spt, None, PROFILE_ID, SCAV_ID, PROFILE_AID, PROFILE_NAME)

    def check(parent_tpl, slot, tpl):
        if not db.accepts(parent_tpl, slot, tpl):
            sys.exit(f"{db.name(tpl)} doesn't fit {db.name(parent_tpl)}/{slot}")

    # ---------- mid game player ----------
    exp_table = db.globals["config"]["exp"]["level"]["exp_table"]
    pmc["Info"]["Level"] = PLAYER_LEVEL
    # exp_table[i] is the exp needed to go from level i to i + 1, the server derives the level from this
    pmc["Info"]["Experience"] = sum(x["exp"] for x in exp_table[:PLAYER_LEVEL])
    tdir = os.path.join(spt, "SPT_Data", "database", "traders")
    for tid in os.listdir(tdir):
        bf = os.path.join(tdir, tid, "base.json")
        if not os.path.exists(bf):
            continue
        base = json.load(open(bf, encoding="utf-8"))
        ll = TRADER_LL.get(base.get("nickname"))
        if ll is None or tid not in pmc["TradersInfo"]:
            continue
        req = base["loyaltyLevels"][ll - 1]
        # Exactly the requirements of the wanted level, so a server side recalculation lands on the same level
        pmc["TradersInfo"][tid].update({"loyaltyLevel": ll, "standing": float(req["minStanding"]),
                                        "salesSum": int(req["minSalesSum"]), "unlocked": True, "disabled": False})

    # ---------- builds ----------
    meta = copy.deepcopy(preset_by_name(db, "birdeye_m4")["_items"])

    def tpl_of(items, slot_id, parent_slot=None):
        by = {i["_id"]: i for i in items}
        for i in items:
            if i.get("slotId") == slot_id and (parent_slot is None or by.get(i.get("parentId"), {}).get("slotId") == parent_slot):
                return i
        sys.exit(f"No {slot_id} in build")

    def swap(items, slot_id, new_tpl, parent_slot=None):
        i = tpl_of(items, slot_id, parent_slot)
        parent = next(p for p in items if p["_id"] == i["parentId"])
        check(parent["_tpl"], slot_id, new_tpl)
        for c in [c for c in items if c.get("parentId") == i["_id"]]:
            items.remove(c)
        i["_tpl"] = new_tpl
        i.pop("upd", None)
        return i

    all_sources = copy.deepcopy(meta)
    swap(all_sources, "mod_pistol_grip", TD_GRIP)
    swap(all_sources, "mod_magazine", C_MAG)

    names = {i["_tpl"]: db.name(i["_tpl"]) for i in meta}
    KAC_FS = tpl_of(meta, "mod_sight_front")["_tpl"]
    GF_MOD3 = next(i["_tpl"] for i in meta if names[i["_tpl"]] == "GF MOD3")
    LRP = next(i["_tpl"] for i in meta if names[i["_tpl"]] == "LRP")
    COMPM4 = next(i["_tpl"] for i in meta if names[i["_tpl"]] == "CompM4")
    CTR_FDE = tpl_of(meta, "mod_stock_000")["_tpl"]

    # ---------- stash ----------
    b = Builder(db, IdGen(start=0x90000))
    stash_props = db.props(by_id[stash_id]["_tpl"])["Grids"][0]
    grid = Grid(stash_props["_props"]["cellsH"], stash_props["_props"]["cellsV"])

    def place(root):
        b.put_in_grid(root, grid, "hideout", stash_id)
        return root

    for tpl, count in ((TPL_ROUBLES, 5_000_000), (TPL_DOLLARS, 50_000), (TPL_EUROS, 50_000)):
        place(b.item(tpl, stash_id, "hideout", upd={"StackObjectsCount": count}))

    # Weapon body: the meta build minus the parts that should show up as something else
    body_items = copy.deepcopy(meta)
    drop = set()
    for i in body_items:
        if i["_tpl"] in (KAC_FS, GF_MOD3, LRP, CTR_FDE):
            drop.add(i["_id"])
    changed = True
    while changed:
        changed = False
        for i in body_items:
            if i.get("parentId") in drop and i["_id"] not in drop:
                drop.add(i["_id"]); changed = True
    body_preset = {"_items": [i for i in body_items if i["_id"] not in drop]}
    body = place(b.from_preset(body_preset, stash_id, "hideout"))

    # HK416 #1: LRP (yellow) + CTR FDE (orange), its own Battle Grip is the yellow grip
    def hk416():
        hk = b.from_preset(preset_by_name(db, "HK416 default"), stash_id, "hideout")
        return hk, [hk] + b.descendants(hk["_id"])

    def put_on(items, slot_id, tpl):
        part = next((i for i in items if i.get("slotId") == slot_id), None)
        if part is not None:
            parent = next(i for i in items if i["_id"] == part["parentId"])
            check(parent["_tpl"], slot_id, tpl)
            for c in b.descendants(part["_id"]):
                b.items.remove(c)
            part["_tpl"] = tpl
            return part
        host = next(i for i in items if db.slot(i["_tpl"], slot_id) is not None)
        return b.attach(host, slot_id, tpl)

    hk1, hk1_items = hk416()
    put_on(hk1_items, "mod_scope", LRP)
    put_on(hk1_items, "mod_stock_000", CTR_FDE)
    place(hk1)

    # HK416 #2: GRAL-S grip, Peacekeeper only sells it at LL4 -> orange
    hk2, hk2_items = hk416()
    put_on(hk2_items, "mod_pistol_grip", GRAL_S)
    put_on(hk2_items, "mod_magazine", MAG5_60)
    place(hk2)

    # Loose parts (green)
    for tpl in (COMPM4, A2_GRIP, STANAG):
        place(b.item(tpl, stash_id, "hideout"))

    # Barter payment for the TD grip
    sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
    from part_sources import load_sources
    td_barter = next(s for k, *_r, s in load_sources(db)[TD_GRIP] if k == "BARTER")
    for req in td_barter:
        n = int(req["count"])
        max_stack = int(db.props(req["_tpl"]).get("StackMaxSize", 1) or 1)
        while n > 0:
            c = min(n, max_stack)
            place(b.item(req["_tpl"], stash_id, "hideout", upd={"StackObjectsCount": c} if max_stack > 1 else None))
            n -= c

    inv["items"].extend(b.items)

    # ---------- saved builds ----------
    def saved(name, items):
        idmap = {i["_id"]: b.ids() for i in items}
        out = []
        for i in items:
            n = copy.deepcopy(i)
            n["_id"] = idmap[i["_id"]]
            if "parentId" in i:
                n["parentId"] = idmap[i["parentId"]]
            out.append(n)
        return {"Id": b.ids(), "Name": name, "Root": out[0]["_id"], "Items": out}

    prof["userbuilds"] = {"weaponBuilds": [saved("Meta M4", meta), saved("Meta M4 (all sources)", all_sources)],
                          "equipmentBuilds": [], "magazineBuilds": []}

    out_path = os.path.join(profiles_dir, PROFILE_ID + ".json")
    with open(out_path, "w", encoding="utf-8") as f:
        json.dump(prof, f, indent="\t", ensure_ascii=False)

    print(f"Wrote {out_path} (base {os.path.basename(base_path)}), level {PLAYER_LEVEL}")
    print("Meta M4:", ", ".join(db.name(i["_tpl"]) for i in meta))
    print("All sources:", ", ".join(db.name(i["_tpl"]) for i in all_sources))
    print("Stash:", "\n  ".join(b.describe(r) for r in b.items if r.get("parentId") == stash_id))


if __name__ == "__main__":
    main()
