# TraderModding test profile `TraderModTest`

Profile id `7e57000000000000000000a1`, cloned from `6ac7ece1e297fc44ac68a1fa.json`. Regenerate with `python tools/TestProfile/make_test_profile.py` (server stopped) to reset.

Weapon builds: TEST M4 big preset, TEST M4 default, TEST AK-74N default

Restrictions: none (use --level / --disable-trader / --ban)

## S1 Equipped M4A1 (FirstPrimaryWeapon)
**Expect:** Parts are 'attached' and only detached when 'Also detach from equipped guns' is on. Lowest detach priority.

- Colt M4A1 5.56x45 assault rifle [A2, STANAG, M4A1, Carbine, AR-15, M4SS, AR-15 14.5", M4 Carbine, CHandle, M4 Carbine, USGI A2, M4A1]

## S2 Fully built M4A1 in stash (M4A1 2017 New year)
**Expect:** Its parts show as attached (yellow if a trader sells them, orange if not). Detach takes them from here before the equipped gun.

- Colt M4A1 5.56x45 assault rifle [GRAL-S, PMAG D60, MUR-1S, UBR GEN2, BOTL, BRAVO4, AR-15 10.3", LVOA-S, MPR45, CASV 6", CASV 2", CASV 4", CASV 4", AN/PEQ-15, X400U, Shift, AMM, T-1, DT Hybrid, MK12, Hybrid 46, FMJ]

## S3 Default M4A1 in stash (2nd body)
**Expect:** Use 'Select item' to switch between S2 and S3 as body: blue 'on weapon' highlights must follow the body. Same default parts exist on S1 + S3: detaching a part used twice must pick two different items.

- Colt M4A1 5.56x45 assault rifle [A2, STANAG, M4A1, Carbine, AR-15, M4SS, AR-15 14.5", M4 Carbine, CHandle, M4 Carbine, USGI A2, M4A1]

## S4 Loose muzzle device + suppressor combo (suppressor exists nowhere else)
**Expect:** Put BOTH on the build: suppressor must be green (vanilla assemble takes the combo), not yellow/orange, and must not end up in Quick Buy / Detach. Put only the suppressor on a different muzzle: then it's 'attached'.

- AR-15 Thunder Beast Arms 223CB 5.56x45 muzzle brake [Ultra 5]

## S5 Suppressor both loose and on a loose muzzle device
**Expect:** Template is usable (green) no matter what. Detach should prefer the one on the muzzle device (attached to 'anything').

- AR-15 AAC Blackout 51T 5.56x45 flash hider [SDN-6]
- AAC 762-SDN-6 multi-caliber sound suppressor

## S6 Sight inside a loose mount
**Expect:** Sight alone on the build: attached, detach takes it out of the mount (priority 0). Mount + sight together: both green.

- KMZ 1P69 Weaver mount [1P59]

## S7 Loose M4 parts in stash
**Expect:** Green 'usable', never in Quick Buy. Also visible with 'only available' toggle.

- AR-15 ADAR 2-15 wooden stock
- AR-15 HK Battle Grip Beavertail pistol grip
- AR-15 DoubleStar ACE SOCOM Gen.4 stock
- AR-15 ADAR 2-15 buffer tube
- AR-15 AB Arms MOD1 handguard
- AR-15 Strike Industries Viper carbine length M-LOK handguard
- AR-15 Geissele ACH charging handle (DDC)
- AR-15 Rainier Arms Avalanche MOD2 charging handle

## S8 Locked loose pistol grip
**Expect:** Locked items are skipped by vanilla assemble, so the mod must NOT show it green. (If the lock didn't stick, lock it in game.)

- AR-15 Hera Arms CQR pistol grip/buttstock

## S9 AK-74N inside a weapon case
**Expect:** Different weapon family, nested in a container. Its parts are 'attached'. Open the AK build to check switching weapons.

- Weapon case [AK-74N, AK-74 gas, AK-74, AK-74 bak., AK-74 DC, AK-74 RS, AK-74 wood, 6L20, AK-74 wood]

## S10 Loose M4 parts inside the equipped backpack (6Sh118)
**Expect:** Known quirk: the mod counts these as usable (green), vanilla assemble only takes parts from the stash and will report them missing.

- AR-15 DLG Tactical DLG-123 pistol grip
- AR-15 Strike Industries Advanced Receiver Extension buffer tube

## S11 Equipped helmet with TATM + 10T adpt + PNV-10T
**Expect:** Equipped, but the parent isn't a weapon. With 'Also detach from equipped guns' off these must NOT be ripped off.

- Wilcox Skull Lock head mount [TATM, 10T adpt, PNV-10T]

## S12 Barter only parts (F12 > '8. Barters' > 'Use trader barters')
**Expect:** Option off: these parts have no tag and are hidden in the trader only view. Option on: blue barter tag, listed in the trader only view. Stash pays for: AK-74 5.45x39 6L18 45-round magazine (Prapor: 1x Xeno); AK AK-EVO stock (Prapor: 1x Vodka); Rotor 43 9x19 sound suppressor (Skier: 1x Majaica). Dimmed tag, not quick buyable (items not in stash): Hexagon 12K 12ga sound suppressor (Skier: 1x Clock). Cost panel lists the barter items, Quick Buy trades them away. The items below are the payment.

- Xenomorph sealing foam
- Bottle of Tarkovskaya vodka
- Can of Majaica coffee beans
