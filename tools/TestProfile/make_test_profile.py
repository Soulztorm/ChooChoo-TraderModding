"""
Generates (or resets) a test profile for the TraderModding mod.

Clones an existing profile (default: the first "SPT Developer" one: lvl 69, all traders LL4, tons of money),
gives it fixed fresh ids, wipes stash + equipment and fills them with named scenarios that exercise the mod.
Every slot attachment is validated against the SPT item database, so it fails loudly instead of producing junk.

Run it again any time to reset the profile (stop the SPT server first, it would overwrite the file otherwise).

    python make_test_profile.py                 # uses ../../../SPT_Runtime relative to the repo
    python make_test_profile.py --spt T:/SPT-4.1/SPT_Runtime --base <profileId>
"""

import argparse
import copy
import json
import os
import subprocess
import sys

# Fixed ids, so regenerating resets the same profile instead of creating a new one every time
PROFILE_ID = "7e57000000000000000000a1"
SCAV_ID = "7e57000000000000000000a2"
PROFILE_AID = 7357001
PROFILE_NAME = "TraderModTest"

# Templates / base classes
TPL_M4A1 = "5447a9cd4bdc2dbd208b4567"
TPL_AK74N = "5644bd2b4bdc2d3b4c8b4572"
TPL_ROUBLES = "5449016a4bdc2d6f028b456f"
TPL_DOLLARS = "5696686a4bdc2da3298b456a"
TPL_EUROS = "569668774bdc2da2298b4568"
TPL_WEAPON_CASE = "59fb023c86f7746d0d4b423c"
CLS_SILENCER = "550aa4cd4bdc2dd8348b456c"
CLS_MOUNT = "55818b224bdc2dde698b456f"
CLS_SIGHTS = ("55818ae44bdc2dde698b456c", "55818acf4bdc2dde698b456b", "55818ad54bdc2ddc698b4569")  # optic, collimator, compact collimator
CLS_HEADWEAR = "5a341c4086f77401f2541505"
CLS_BACKPACK = "5448e53e4bdc2d60728b4567"
CLS_WEAPON = "5422acb9af1c889c16000029"
CLS_MOD = "5448fe124bdc2da5018b4567"
CLS_NVG = "5a2c3a9486f774688b05e574"
CLS_THERMAL = "5d21f59b6dbe99052b54ef83"


class Db:
    def __init__(self, spt_root):
        data = os.path.join(spt_root, "SPT_Data", "database")
        with open(os.path.join(data, "templates", "items.json"), encoding="utf-8") as f:
            self.items = json.load(f)
        with open(os.path.join(data, "globals.json"), encoding="utf-8") as f:
            self.globals = json.load(f)
        self.presets = self.globals["ItemPresets"]
        self.traders = {}
        traders_dir = os.path.join(data, "traders")
        for tid in os.listdir(traders_dir):
            base_file = os.path.join(traders_dir, tid, "base.json")
            if os.path.exists(base_file):
                with open(base_file, encoding="utf-8") as f:
                    self.traders[tid] = json.load(f).get("nickname", tid)
        try:
            with open(os.path.join(data, "locales", "global", "en.json"), encoding="utf-8") as f:
                self.locale = json.load(f)
        except OSError:
            self.locale = {}

    def name(self, tpl):
        return self.locale.get(f"{tpl} ShortName") or self.locale.get(f"{tpl} Name") or self.items.get(tpl, {}).get("_name", tpl)

    def full_name(self, tpl):
        return self.locale.get(f"{tpl} Name") or self.name(tpl)

    def trader_id(self, name_or_id):
        for tid, nick in self.traders.items():
            if name_or_id.lower() in (tid.lower(), str(nick).lower()):
                return tid
        return None

    def trader_name(self, tid):
        return self.traders.get(tid, tid)

    def props(self, tpl):
        return self.items[tpl].get("_props", {})

    def ancestors(self, tpl):
        chain = []
        cur = tpl
        while cur and cur in self.items:
            chain.append(cur)
            cur = self.items[cur].get("_parent")
        return chain

    def is_a(self, tpl, cls):
        return cls in self.ancestors(tpl)

    def real_items(self):
        return [t for t, v in self.items.items() if v.get("_type") == "Item"]

    def slot(self, parent_tpl, slot_name):
        for s in self.props(parent_tpl).get("Slots", []):
            if s["_name"] == slot_name:
                return s
        return None

    def accepts(self, parent_tpl, slot_name, child_tpl):
        s = self.slot(parent_tpl, slot_name)
        if s is None:
            return False
        filters = s["_props"].get("filters") or [{}]
        include = set(filters[0].get("Filter", []))
        exclude = set(filters[0].get("ExcludedFilter", []))
        chain = self.ancestors(child_tpl)
        return any(c in include for c in chain) and not any(c in exclude for c in chain)

    def compatible(self, parent_tpl, slot_name, cls=None):
        s = self.slot(parent_tpl, slot_name)
        if s is None:
            return []
        filters = s["_props"].get("filters") or [{}]
        include = set(filters[0].get("Filter", []))
        out = []
        for t in self.real_items():
            if cls and not any(self.is_a(t, c) for c in (cls if isinstance(cls, tuple) else (cls,))):
                continue
            chain = self.ancestors(t)
            if any(c in include for c in chain) and self.accepts(parent_tpl, slot_name, t):
                if not self.props(t).get("QuestItem") and not self.props(t).get("IsUnbuyable"):
                    out.append(t)
        return sorted(out, key=self.name)

    def default_preset(self, tpl):
        for p in self.presets.values():
            if p.get("_encyclopedia") == tpl:
                return p
        return None

    def presets_for(self, tpl):
        return [p for p in self.presets.values() if p["_items"] and p["_items"][0]["_tpl"] == tpl]


class IdGen:
    def __init__(self, prefix="7e57", start=0x1000):
        self.prefix = prefix
        self.counter = start

    def __call__(self):
        self.counter += 1
        return f"{self.prefix}{self.counter:020x}"


class Grid:
    """First fit packer with a 1 cell margin (clipped at the borders) so a slightly off size calc can't overlap."""

    def __init__(self, w, h):
        self.w, self.h = w, h
        self.cells = [[False] * w for _ in range(h)]

    def place(self, iw, ih):
        if iw > self.w:
            return None
        for y in range(self.h - ih + 1):
            for x in range(self.w - iw + 1):
                mw, mh = min(iw + 1, self.w - x), min(ih + 1, self.h - y)
                if all(not self.cells[y + dy][x + dx] for dy in range(mh) for dx in range(mw)):
                    for dy in range(mh):
                        for dx in range(mw):
                            self.cells[y + dy][x + dx] = True
                    return x, y
        return None


class Builder:
    def __init__(self, db, ids):
        self.db = db
        self.ids = ids
        self.items = []          # all new inventory items
        self.scenarios = []      # (title, expected, [names])

    # ---------- item creation ----------
    def item(self, tpl, parent_id, slot_id, location=None, upd=None):
        if tpl not in self.db.items:
            raise ValueError(f"Unknown template {tpl}")
        it = {"_id": self.ids(), "_tpl": tpl, "parentId": parent_id, "slotId": slot_id}
        if location is not None:
            it["location"] = location
        u = {"SpawnedInSession": False}
        if self.db.props(tpl).get("MaxDurability"):
            md = self.db.props(tpl)["MaxDurability"]
            u["Repairable"] = {"Durability": md, "MaxDurability": md}
        if upd:
            u.update(upd)
        it["upd"] = u
        self.items.append(it)
        return it

    def attach(self, parent, slot_name, tpl):
        if not self.db.accepts(parent["_tpl"], slot_name, tpl):
            raise ValueError(f"{self.db.name(tpl)} doesn't fit {self.db.name(parent['_tpl'])}/{slot_name}")
        return self.item(tpl, parent["_id"], slot_name)

    def from_preset(self, preset, parent_id, slot_id, location=None, upd=None):
        idmap = {}
        root = None
        for pi in preset["_items"]:
            new = copy.deepcopy(pi)
            idmap[pi["_id"]] = self.ids()
            new["_id"] = idmap[pi["_id"]]
            if "parentId" in pi:
                new["parentId"] = idmap[pi["parentId"]]
                new.setdefault("upd", {})["SpawnedInSession"] = False
            else:
                root = new
                new["parentId"] = parent_id
                new["slotId"] = slot_id
                if location is not None:
                    new["location"] = location
                u = new.get("upd", {})
                u.update({"StackObjectsCount": 1, "SpawnedInSession": False})
                md = self.db.props(new["_tpl"]).get("MaxDurability")
                if md:
                    u["Repairable"] = {"Durability": md, "MaxDurability": md}
                if upd:
                    u.update(upd)
                new["upd"] = u
            self.items.append(new)
        return root

    def children(self, item_id):
        return [i for i in self.items if i.get("parentId") == item_id]

    def descendants(self, item_id):
        out = []
        stack = [item_id]
        while stack:
            cur = stack.pop()
            for c in self.children(cur):
                out.append(c)
                stack.append(c["_id"])
        return out

    def find_child(self, root, slot_name):
        for d in [root] + self.descendants(root["_id"]):
            if self.db.slot(d["_tpl"], slot_name) is not None:
                return d
        return None

    # ---------- size + placement ----------
    def size(self, root):
        p = self.db.props(root["_tpl"])
        w, h = p.get("Width", 1), p.get("Height", 1)
        l = r = u = d = 0
        fl = fr = fu = fd = 0
        for c in self.descendants(root["_id"]):
            cp = self.db.props(c["_tpl"])
            if cp.get("ExtraSizeForceAdd"):
                fl += cp.get("ExtraSizeLeft", 0); fr += cp.get("ExtraSizeRight", 0)
                fu += cp.get("ExtraSizeUp", 0); fd += cp.get("ExtraSizeDown", 0)
            else:
                l = max(l, cp.get("ExtraSizeLeft", 0)); r = max(r, cp.get("ExtraSizeRight", 0))
                u = max(u, cp.get("ExtraSizeUp", 0)); d = max(d, cp.get("ExtraSizeDown", 0))
        return w + l + r + fl + fr, h + u + d + fu + fd

    def put_in_grid(self, root, grid, grid_name, container_id):
        w, h = self.size(root)
        pos = grid.place(w, h)
        if pos is None:
            raise RuntimeError(f"No room for {self.db.name(root['_tpl'])} ({w}x{h})")
        root["parentId"] = container_id
        root["slotId"] = grid_name
        root["location"] = {"x": pos[0], "y": pos[1], "r": "Horizontal", "isSearched": True}

    def scenario(self, title, expected, roots):
        self.scenarios.append((title, expected, [self.describe(r) for r in roots]))

    def describe(self, root):
        parts = [self.db.name(c["_tpl"]) for c in self.descendants(root["_id"])]
        s = self.db.full_name(root["_tpl"])
        return s + (f" [{', '.join(parts)}]" if parts else "")


def server_running():
    try:
        out = subprocess.run(["tasklist", "/FI", "IMAGENAME eq SPT.Server.exe"], capture_output=True, text=True).stdout
        return "SPT.Server.exe" in out
    except OSError:
        return False


def find_barter_only_parts(db, spt_root, pmc):
    """[(trader_id, part_tpl, [(req_tpl, count)])] for mods no trader sells for money, but one barters
    for plain items (no dogtags / weapons / money), within the profile's loyalty levels and not quest locked."""
    money = {TPL_ROUBLES, TPL_DOLLARS, TPL_EUROS}
    traders_dir = os.path.join(spt_root, "SPT_Data", "database", "traders")
    money_tpls, candidates = set(), []
    for tid in sorted(os.listdir(traders_dir)):
        assort_file = os.path.join(traders_dir, tid, "assort.json")
        info = pmc.get("TradersInfo", {}).get(tid)
        if not os.path.exists(assort_file) or not info or not info.get("unlocked") or info.get("disabled"):
            continue
        with open(assort_file, encoding="utf-8") as f:
            assort = json.load(f)
        quest_locked = set()
        qa_file = os.path.join(traders_dir, tid, "questassort.json")
        if os.path.exists(qa_file):
            with open(qa_file, encoding="utf-8") as f:
                for group in json.load(f).values():
                    quest_locked.update(group.keys())
        ll = int(info.get("loyaltyLevel", 1) or 1)
        for it in assort.get("items", []):
            if it.get("parentId") != "hideout" or not db.is_a(it["_tpl"], CLS_MOD):
                continue
            if it["_id"] in quest_locked or assort.get("loyal_level_items", {}).get(it["_id"], 1) > ll:
                continue
            for scheme in assort.get("barter_scheme", {}).get(it["_id"], []):
                if len(scheme) == 1 and scheme[0]["_tpl"] in money:
                    money_tpls.add(it["_tpl"])
                elif all(r["_tpl"] not in money and not r.get("level") and not r.get("side")
                         and not db.is_a(r["_tpl"], CLS_WEAPON) and not db.is_a(r["_tpl"], CLS_MOD)
                         and r["_tpl"] in db.items for r in scheme):
                    candidates.append((tid, it["_tpl"], [(r["_tpl"], int(r["count"])) for r in scheme]))
    seen, result = set(), []
    for tid, tpl, reqs in candidates:
        if tpl in money_tpls or tpl in seen or db.name(tpl) in seen:
            continue
        seen.update((tpl, db.name(tpl)))
        result.append((tid, tpl, reqs))
    # Cheap ones first (few items to place)
    result.sort(key=lambda o: sum(c for _, c in o[2]))
    return result


def prepare_profile(spt, base_id, profile_id, scav_id, aid, name, force=False):
    """Clones the base profile under fixed ids/name, clears dialogues etc. and wipes stash + equipment
    (keeps pockets + secure container). Returns (db, prof, pmc, inv, stash_id, equipment_id, by_id, profiles_dir, base_path)."""
    profiles_dir = os.path.join(spt, "user", "profiles")
    if server_running() and not force:
        sys.exit("SPT.Server.exe is running. Stop it first (it keeps profiles in memory and would overwrite ours), or pass --force.")

    db = Db(spt)

    # ---------- base profile ----------
    base_path = None
    for fn in sorted(os.listdir(profiles_dir)):
        if not fn.endswith(".json") or fn.startswith(profile_id):
            continue
        with open(os.path.join(profiles_dir, fn), encoding="utf-8") as f:
            d = json.load(f)
        if base_id and d["info"]["id"] == base_id or not base_id and d["info"].get("edition") == "SPT Developer":
            base_path = os.path.join(profiles_dir, fn)
            break
    if base_path is None:
        sys.exit("No base profile found (need an 'SPT Developer' profile or --base <id>)")
    print(f"Base profile: {base_path}")

    with open(base_path, encoding="utf-8") as f:
        base = json.load(f)

    # ---------- fresh ids everywhere (profile, scav, every item) ----------
    old_pid, old_sid = base["info"]["id"], base["info"]["scavId"]
    remap = {old_pid: profile_id, old_sid: scav_id}
    ids = IdGen()
    for char in ("pmc", "scav"):
        for it in base["characters"].get(char, {}).get("Inventory", {}).get("items", []):
            remap.setdefault(it["_id"], ids())
    text = json.dumps(base)
    for old, new in remap.items():
        text = text.replace(f'"{old}"', f'"{new}"')
    prof = json.loads(text)

    prof["info"].update({"id": profile_id, "scavId": scav_id, "aid": aid, "username": name})
    for char in ("pmc", "scav"):
        c = prof["characters"].get(char)
        if not c:
            continue
        c["aid"] = aid
        c["sessionId"] = profile_id
        if "Info" in c and char == "pmc":
            c["Info"]["Nickname"] = name
            c["Info"]["LowerNickname"] = name.lower()

    # Clean slate for anything that references old items / state
    prof["dialogues"] = {}
    prof["insurance"] = []
    prof["traderPurchases"] = {}
    pmc = prof["characters"]["pmc"]
    pmc["InsuredItems"] = []
    if isinstance(pmc.get("RagfairInfo"), dict):
        pmc["RagfairInfo"]["offers"] = []

    # Everything examined, otherwise the build screen hides unexamined parts
    for t in db.real_items():
        pmc["Encyclopedia"].setdefault(t, False)

    # ---------- wipe stash + equipment ----------
    inv = pmc["Inventory"]
    stash_id, equipment_id = inv["stash"], inv["equipment"]
    by_id = {i["_id"]: i for i in inv["items"]}
    keep_equipment_slots = {"Pockets", "SecuredContainer"}

    def root_chain(item):
        chain = []
        cur = item
        while cur is not None:
            chain.append(cur)
            cur = by_id.get(cur.get("parentId"))
        return chain

    kept = []
    for it in inv["items"]:
        chain = root_chain(it)
        ids_in_chain = [c["_id"] for c in chain]
        if stash_id in ids_in_chain[1:] or inv.get("sortingTable") in ids_in_chain[1:]:
            continue  # stash / sorting table content
        if equipment_id in ids_in_chain[1:]:
            top = chain[-2]  # direct child of equipment
            if top["slotId"] not in keep_equipment_slots or it is not top:
                continue  # remove other equipment, and anything inside pockets / secure container
        kept.append(it)
    inv["items"] = kept
    inv["fastPanel"] = {}
    inv["favoriteItems"] = []

    return db, prof, pmc, inv, stash_id, equipment_id, by_id, profiles_dir, base_path


def main():
    repo = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
    ap = argparse.ArgumentParser()
    ap.add_argument("--spt", default=os.path.normpath(os.path.join(repo, "..", "..", "SPT_Runtime")))
    ap.add_argument("--base", help="profile id to clone, defaults to the first SPT Developer profile")
    ap.add_argument("--force", action="store_true", help="write even if the SPT server seems to be running")
    # Hardcore / restriction testing
    ap.add_argument("--level", type=int, help="set PMC level (f.e. 10 to have the flea locked)")
    ap.add_argument("--disable-trader", action="append", default=[], metavar="NAME_OR_ID",
                    help="mark a trader as disabled (repeatable), f.e. --disable-trader Ragman")
    ap.add_argument("--ban", action="append", default=[], choices=["ragfair", "trading"],
                    help="add a permanent ban (repeatable)")
    args = ap.parse_args()

    db, prof, pmc, inv, stash_id, equipment_id, by_id, profiles_dir, base_path = prepare_profile(
        args.spt, args.base, PROFILE_ID, SCAV_ID, PROFILE_AID, PROFILE_NAME, args.force)

    # ---------- restriction switches ----------
    restrictions = []
    if args.level is not None:
        exp_table = db.globals["config"]["exp"]["level"]["exp_table"]
        lvl = max(1, min(args.level, len(exp_table)))
        pmc["Info"]["Level"] = lvl
        pmc["Info"]["Experience"] = sum(e["exp"] for e in exp_table[:lvl])
        restrictions.append(f"level {lvl} (flea needs {db.globals['config']['RagFair']['minUserLevel']})")
    for wanted in args.disable_trader:
        tid = db.trader_id(wanted)
        if tid is None or tid not in pmc["TradersInfo"]:
            sys.exit(f"Unknown trader '{wanted}'")
        pmc["TradersInfo"][tid]["disabled"] = True
        restrictions.append(f"trader {db.trader_name(tid)} disabled")
    ban_ids = {"ragfair": 1, "trading": 3}  # EBanType order, same on client and server
    pmc["Info"]["Bans"] = [{"banType": ban_ids[bn], "dateTime": 4102444800} for bn in args.ban]  # ends 2100
    restrictions += [f"{bn} ban" for bn in args.ban]

    # ---------- build scenarios ----------
    b = Builder(db, IdGen(start=0x80000))
    stash_props = db.props(by_id[stash_id]["_tpl"])["Grids"][0]
    stash_grid = Grid(stash_props["_props"]["cellsH"], stash_props["_props"]["cellsV"])

    def place_stash(root):
        b.put_in_grid(root, stash_grid, "hideout", stash_id)
        return root

    # Money (one huge stack each, plus a small extra rouble stack to exercise multi stack payments)
    for tpl, count in ((TPL_ROUBLES, 50_000_000), (TPL_DOLLARS, 5_000_000), (TPL_EUROS, 5_000_000), (TPL_ROUBLES, 25_000)):
        place_stash(b.item(tpl, stash_id, "hideout", upd={"StackObjectsCount": count}))

    m4_default = db.default_preset(TPL_M4A1)
    m4_presets = sorted(db.presets_for(TPL_M4A1), key=lambda p: -len(p["_items"]))
    m4_big = next(p for p in m4_presets if p is not m4_default)
    if m4_default is None:
        sys.exit("No default M4A1 preset in globals.json")

    # S1: equipped M4
    eq_m4 = b.from_preset(m4_default, equipment_id, "FirstPrimaryWeapon")
    b.scenario("S1 Equipped M4A1 (FirstPrimaryWeapon)",
               "Parts are 'attached' and only detached when 'Also detach from equipped guns' is on. Lowest detach priority.",
               [eq_m4])

    # S2: fully built M4 in stash
    st_m4_big = place_stash(b.from_preset(m4_big, stash_id, "hideout"))
    b.scenario("S2 Fully built M4A1 in stash (" + m4_big.get("_name", "") + ")",
               "Its parts show as attached (yellow if a trader sells them, orange if not). Detach takes them from here before the equipped gun.",
               [st_m4_big])

    # S3: second default M4 in stash -> second weapon body, duplicate parts with S1/S2
    st_m4_plain = place_stash(b.from_preset(m4_default, stash_id, "hideout"))
    b.scenario("S3 Default M4A1 in stash (2nd body)",
               "Use 'Select item' to switch between S2 and S3 as body: blue 'on weapon' highlights must follow the body. "
               "Same default parts exist on S1 + S3: detaching a part used twice must pick two different items.",
               [st_m4_plain])

    # Find the M4 barrel muzzle slot to build muzzle + suppressor combos for it
    barrel = b.find_child(eq_m4, "mod_muzzle")
    muzzle_candidates = []
    for muzzle in db.compatible(barrel["_tpl"], "mod_muzzle"):
        if db.is_a(muzzle, CLS_SILENCER) or db.slot(muzzle, "mod_muzzle") is None:
            continue
        sups = db.compatible(muzzle, "mod_muzzle", CLS_SILENCER)
        if sups:
            muzzle_candidates.append((muzzle, sups))
    used_tpls = {i["_tpl"] for i in b.items}
    used_names = set()

    def fresh(candidates):
        """Candidates not used yet, also by short name (color variants share names and are confusing in game)."""
        return [t for t in candidates if t not in used_tpls and db.name(t) not in used_names]

    def use(tpl):
        used_tpls.add(tpl)
        used_names.add(db.name(tpl))
    if len(muzzle_candidates) < 2:
        sys.exit("Couldn't find two muzzle devices with suppressors for the M4 barrel")

    # S4: suppressor ONLY exists attached to a loose muzzle device (the reported suppressor bug)
    mz1, sups1 = muzzle_candidates[0]
    sup1 = next((s for s in sups1 if s not in used_tpls), sups1[0])
    combo1 = b.item(mz1, stash_id, "hideout")
    b.attach(combo1, "mod_muzzle", sup1)
    place_stash(combo1)
    use(mz1); use(sup1)
    b.scenario("S4 Loose muzzle device + suppressor combo (suppressor exists nowhere else)",
               "Put BOTH on the build: suppressor must be green (vanilla assemble takes the combo), not yellow/orange, "
               "and must not end up in Quick Buy / Detach. Put only the suppressor on a different muzzle: then it's 'attached'.",
               [combo1])

    # S5: another suppressor that exists loose AND attached to a loose muzzle device
    mz2, sups2 = next(((m, s) for m, s in muzzle_candidates[1:] if m not in used_tpls), muzzle_candidates[1])
    sup2 = next((s for s in sups2 if s not in used_tpls), sups2[-1])
    combo2 = b.item(mz2, stash_id, "hideout")
    b.attach(combo2, "mod_muzzle", sup2)
    place_stash(combo2)
    loose_sup2 = place_stash(b.item(sup2, stash_id, "hideout"))
    use(mz2); use(sup2)
    b.scenario("S5 Suppressor both loose and on a loose muzzle device",
               "Template is usable (green) no matter what. Detach should prefer the one on the muzzle device (attached to 'anything').",
               [combo2, loose_sup2])

    # S6: scope in a loose mount
    upper = b.find_child(eq_m4, "mod_scope")
    scope_pair = None
    for mount in db.compatible(upper["_tpl"], "mod_scope", CLS_MOUNT):
        if db.slot(mount, "mod_scope") is None:
            continue
        sights = db.compatible(mount, "mod_scope", CLS_SIGHTS)
        if sights:
            scope_pair = (mount, sights[0])
            break
    if scope_pair:
        mount_item = b.item(scope_pair[0], stash_id, "hideout")
        b.attach(mount_item, "mod_scope", scope_pair[1])
        place_stash(mount_item)
        b.scenario("S6 Sight inside a loose mount",
                   "Sight alone on the build: attached, detach takes it out of the mount (priority 0). Mount + sight together: both green.",
                   [mount_item])

    # S7: loose M4 parts (usable / green), two alternatives per slot
    loose_roots = []
    for slot_name in ("mod_pistol_grip", "mod_stock", "mod_handguard", "mod_charge"):
        holder = b.find_child(eq_m4, slot_name)
        if holder is None:
            continue
        for tpl in fresh(db.compatible(holder["_tpl"], slot_name))[:2]:
            loose_roots.append(place_stash(b.item(tpl, stash_id, "hideout")))
            use(tpl)
    b.scenario("S7 Loose M4 parts in stash",
               "Green 'usable', never in Quick Buy. Also visible with 'only available' toggle.",
               loose_roots)

    # S8: locked loose part
    lock_holder = b.find_child(eq_m4, "mod_pistol_grip")
    lock_alts = fresh(db.compatible(lock_holder["_tpl"], "mod_pistol_grip"))
    if lock_alts:
        locked = place_stash(b.item(lock_alts[0], stash_id, "hideout", upd={"PinLockState": "Locked"}))
        use(lock_alts[0])
        b.scenario("S8 Locked loose pistol grip",
                   "Locked items are skipped by vanilla assemble, so the mod must NOT show it green. (If the lock didn't stick, lock it in game.)",
                   [locked])

    # S9: AK in a weapon case (container nested in stash)
    ak = db.default_preset(TPL_AK74N)
    if ak and TPL_WEAPON_CASE in db.items:
        case = place_stash(b.item(TPL_WEAPON_CASE, stash_id, "hideout"))
        case_grid_props = db.props(TPL_WEAPON_CASE)["Grids"][0]
        case_grid = Grid(case_grid_props["_props"]["cellsH"], case_grid_props["_props"]["cellsV"])
        ak_item = b.from_preset(ak, case["_id"], case_grid_props["_name"])
        b.put_in_grid(ak_item, case_grid, case_grid_props["_name"], case["_id"])
        b.scenario("S9 AK-74N inside a weapon case",
                   "Different weapon family, nested in a container. Its parts are 'attached'. Open the AK build to check switching weapons.",
                   [case])

    # S10: equipped backpack with loose M4 parts inside
    backpacks = sorted((t for t in db.real_items() if db.is_a(t, CLS_BACKPACK) and db.props(t).get("Grids")),
                       key=lambda t: -db.props(t)["Grids"][0]["_props"]["cellsH"] * db.props(t)["Grids"][0]["_props"]["cellsV"])
    bp_tpl = next(t for t in backpacks if db.props(t)["Grids"][0]["_props"]["cellsH"] * db.props(t)["Grids"][0]["_props"]["cellsV"] <= 48)
    bp = b.item(bp_tpl, equipment_id, "Backpack")
    bp_grid_props = db.props(bp_tpl)["Grids"][0]
    bp_grid = Grid(bp_grid_props["_props"]["cellsH"], bp_grid_props["_props"]["cellsV"])
    bp_roots = []
    for slot_name in ("mod_pistol_grip", "mod_stock"):
        holder = b.find_child(eq_m4, slot_name)
        alts = fresh(db.compatible(holder["_tpl"], slot_name))
        if alts:
            part = b.item(alts[0], bp["_id"], bp_grid_props["_name"])
            b.put_in_grid(part, bp_grid, bp_grid_props["_name"], bp["_id"])
            bp_roots.append(part)
            use(alts[0])
    b.scenario("S10 Loose M4 parts inside the equipped backpack (" + db.name(bp_tpl) + ")",
               "Known quirk: the mod counts these as usable (green), vanilla assemble only takes parts from the stash and will report them missing.",
               bp_roots)

    # S11: equipped helmet with a mount + device (equipped, but not a weapon)
    def find_device_chain(tpl, slot_name, depth):
        """[(slot, tpl), ...] from tpl/slot down to an NVG or thermal, through mounts/adapters."""
        for cand in db.compatible(tpl, slot_name, CLS_MOD):
            if db.is_a(cand, CLS_NVG) or db.is_a(cand, CLS_THERMAL):
                return [(slot_name, cand)]
        if depth <= 1:
            return None
        for cand in db.compatible(tpl, slot_name, CLS_MOD):
            for s in db.props(cand).get("Slots", []):
                rest = find_device_chain(cand, s["_name"], depth - 1)
                if rest:
                    return [(slot_name, cand)] + rest
        return None

    helmet_setup = None
    helmets = sorted((t for t in db.real_items() if db.is_a(t, CLS_HEADWEAR) and db.slot(t, "mod_nvg")),
                     key=lambda t: (0 if "FAST" in db.name(t) else 1, db.name(t)))
    for h in helmets:
        chain = find_device_chain(h, "mod_nvg", 3)
        if chain and len(chain) >= 2:  # want at least mount -> device
            helmet_setup = (h, chain)
            break
    if helmet_setup:
        h, chain = helmet_setup
        hp = db.default_preset(h)
        helmet = b.from_preset(hp, equipment_id, "Headwear") if hp else b.item(h, equipment_id, "Headwear")
        # Presets may already fill the nvg slot, replace it with ours
        for c in list(b.children(helmet["_id"])):
            if c["slotId"] == "mod_nvg":
                for dd in b.descendants(c["_id"]) + [c]:
                    b.items.remove(dd)
        parent = helmet
        for slot_name, tpl in chain:
            parent = b.attach(parent, slot_name, tpl)
        b.scenario("S11 Equipped helmet with " + " + ".join(db.name(t) for _, t in chain),
                   "Equipped, but the parent isn't a weapon. With 'Also detach from equipped guns' off these must NOT be ripped off.",
                   [helmet])

    # S12: barter only parts (expert option "Use trader barters"): pay items for some, not for one
    barter_offers = find_barter_only_parts(db, args.spt, pmc)
    if barter_offers:
        affordable, unaffordable = barter_offers[:3], barter_offers[3:4]
        pay_roots = []
        for tid, tpl, reqs in affordable:
            for rtpl, count in reqs:
                max_stack = int(db.props(rtpl).get("StackMaxSize", 1) or 1)
                left = count
                while left > 0:
                    n = min(left, max_stack)
                    upd = {"StackObjectsCount": n} if max_stack > 1 else None
                    pay_roots.append(place_stash(b.item(rtpl, stash_id, "hideout", upd=upd)))
                    left -= n

        def offer_text(o):
            tid, tpl, reqs = o
            return f"{db.full_name(tpl)} ({db.trader_name(tid)}: " + ", ".join(f"{c}x {db.name(r)}" for r, c in reqs) + ")"

        b.scenario("S12 Barter only parts (F12 > '8. Barters' > 'Use trader barters')",
                   "Option off: these parts have no tag and are hidden in the trader only view. Option on: blue barter tag, listed in the trader only view. "
                   "Stash pays for: " + "; ".join(offer_text(o) for o in affordable) + ". "
                   + ("Dimmed tag, not quick buyable (items not in stash): " + offer_text(unaffordable[0]) + ". " if unaffordable else "")
                   + "Cost panel lists the barter items, Quick Buy trades them away. The items below are the payment.",
                   pay_roots)

    # ---------- weapon builds (Edit build screen -> Open build) ----------
    builds = []
    for preset, name in ((m4_big, "TEST M4 big preset"), (m4_default, "TEST M4 default"), (ak, "TEST AK-74N default")):
        if not preset:
            continue
        idmap = {i["_id"]: b.ids() for i in preset["_items"]}
        bitems = []
        for pi in preset["_items"]:
            n = copy.deepcopy(pi)
            n["_id"] = idmap[pi["_id"]]
            if "parentId" in pi:
                n["parentId"] = idmap[pi["parentId"]]
            bitems.append(n)
        builds.append({"Id": b.ids(), "Name": name, "Root": bitems[0]["_id"], "Items": bitems})
    prof["userbuilds"] = {"weaponBuilds": builds, "equipmentBuilds": [], "magazineBuilds": []}

    inv["items"].extend(b.items)

    out_path = os.path.join(profiles_dir, PROFILE_ID + ".json")
    with open(out_path, "w", encoding="utf-8") as f:
        json.dump(prof, f, indent="\t", ensure_ascii=False)

    # ---------- manifest ----------
    lines = [f"# TraderModding test profile `{PROFILE_NAME}`", "",
             f"Profile id `{PROFILE_ID}`, cloned from `{os.path.basename(base_path)}`. Regenerate with "
             "`python tools/TestProfile/make_test_profile.py` (server stopped) to reset.", "",
             "Weapon builds: " + ", ".join(bld["Name"] for bld in builds), "",
             "Restrictions: " + (", ".join(restrictions) if restrictions else "none (use --level / --disable-trader / --ban)"), ""]
    for title, expected, descs in b.scenarios:
        lines.append(f"## {title}")
        lines.append(f"**Expect:** {expected}")
        lines.append("")
        for dsc in descs:
            lines.append(f"- {dsc}")
        lines.append("")
    manifest = os.path.join(os.path.dirname(os.path.abspath(__file__)), "TEST_SCENARIOS.md")
    with open(manifest, "w", encoding="utf-8") as f:
        f.write("\n".join(lines))

    print(f"Wrote {out_path} ({len(b.items)} items) and {manifest}")
    if restrictions:
        print("Restrictions:", ", ".join(restrictions))
    for title, _, descs in b.scenarios:
        print(" -", title)


if __name__ == "__main__":
    main()
