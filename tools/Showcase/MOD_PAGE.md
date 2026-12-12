# Mod page draft (2.2.0)

Images in tools/Showcase/shots/final/ (built by compose.py). Old images marked KEEP stay as they are.

---

## Short description (the one-liner under the title)

Weapon modding 2.0: trader only view, trader/flea prices, build cost panel, one click buy + assemble, detach parts in use, stat sorting, highlights and more.

---

## Description

[shots/final/01_hero.png]

### Features

**Trader only view**
One checkbox in the weapon build screen: only parts your traders sell you at your current loyalty levels, plus the parts you already own. Custom traders are supported.

[shots/final/02_trader_only.png]

**Sorting and stats**
Name / Price / Game buttons at the bottom of every dropdown. Hold **Alt** to see how every part changes recoil, ergo or weight compared to your current one, sorted best first. Alt + mouse wheel switches the stat.

[shots/final/03_sorting.png]

**Build cost panel**
Everything the build still costs at a glance, as a plain sum: trader prices per currency, what the flea parts cost, and the total in roubles. Below it the barter items you'd hand over and the parts nobody sells you, by name. Drag it by its title to move it, double click the title to put it back.

[shots/final/04_build_cost.png]

**Quick buy + assemble**
One click buys every missing part (traders first, then the cheapest flea offer) and assembles the gun. Shift + click only buys.

[shots/final/05_quick_buy.png]

**Detach parts in use**
Parts you own that sit on your other guns get pulled off with one button, so you don't buy them twice. Equipped guns are left alone by default.

[shots/final/06_detach.png]

**Highlights and colored borders** (colors customizable in F12)

[shots/final/07_highlights.png]

**Trader barters** (opt-in in F12, for the hardcore folks)
Parts that traders only sell for items show the barter instead. Quick buy trades loose items from your stash, never weapon parts, weapons or locked items.

[shots/final/08_barter.png]

**Finds your stuff everywhere**: on your PMC, in rigs, backpacks and containers. [KEEP old image]

**QoL**: zoom in/out with the mouse wheel for those big chonkers. [KEEP old image]

**Everything is configurable in F12.** You can also flip the trader only view around to show NO trader items (flea and your own items only).

[shots/final/09_config.png]

**Respects your game rules**: locked or disabled traders, trading/flea bans, flea level locks (including SPT's tiered flea) and flea disabled. Hardcore setups are supported via the optional server `config.json` (FleaEnabled, IncludeFence, ExcludedTraders).

If you have any issues, let me know.

### Credit to wara for the awesome original mod, giving me the inspiration to push it to the next level.

---

## 2.2.0 patch notes

### Buy + assemble
Quick buy now also buys from the flea (cheapest offer, when no trader sells the part) and assembles the gun right away. Shift + click only buys.

[shots/final/05_quick_buy.png]

### Sorting and stats
Name / Price / Game sort buttons in every dropdown. Hold Alt to see what every part does to your recoil, ergo or weight compared to the current one, best first. Alt + mouse wheel switches the stat.

[shots/final/03_sorting.png]

### Reworked build cost panel
Reads as a plain sum now: trader prices per currency plus the parts from the flea add up to the total. Below it what you'd hand over for barters and the parts nobody sells you, listed by name.

[shots/final/04_build_cost.png]

### Also new
- Trader barters (opt-in in F12): blue tags, quick buy hands over loose stash items
- Clear button labels: "NO BUILD SELECTED", "NO WEAPON TO ASSEMBLE", "WEAPON IS BUILT"
- Respects locked/disabled traders, trading and flea bans, flea level (incl. SPT's tiered flea locks), flea disabled
- Optional server config.json (FleaEnabled, IncludeFence, ExcludedTraders), never written by the mod

### Fixed
- Vanilla bug: builds with two identical parts (f.e. two of the same rail) never counted as built, so the green "press Assemble" banner stayed up on a finished gun
- Quick buy doing nothing with color borders / highlights turned off
- Custom traders missing, or breaking the screen (traders missing from the profile, broken assorts)
- Barter-only trader offers shown as money prices, items from disabled traders shown
- Dollar prices converted with a fixed rate instead of your server's rate
- Locked items shown as usable, quick buy sometimes buying a part twice
- Detach pulling parts off your equipped helmet
- Suppressor on a loose muzzle device shown as attached to a gun
- Highlights stuck on the first weapon you opened
- Mouse wheel zooming the weapon while scrolling a dropdown
- Price tags running into the ammo count on mags
- Server console spam from other mods' broken item templates
