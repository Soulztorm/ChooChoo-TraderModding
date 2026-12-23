using System;
using System.Collections.Generic;
using System.Globalization;
using EFT;
using EFT.InventoryLogic;
using TraderModding.Config;

namespace TraderModding
{
    // Order of the dropdowns when they open. Stat sorting is done live with Alt (see TraderModdingScript.Update).
    public enum ESortMode
    {
        Game,
        Name,
        Price
    }

    public enum EStat
    {
        Recoil,
        Ergonomics,
        Weight
    }

    // Per part stats for sorting the dropdowns and the Alt stat labels.
    // The dropdown entries are bare parts (nothing attached), so the part's own template values are the right ones.
    internal static class ModStats
    {
        static readonly CultureInfo invariant = CultureInfo.InvariantCulture;

        // Same blue / red as the vanilla stat colors and Modding Stats Helper
        const string goodColor = "54c1ff";
        const string badColor = "e0453a";
        const string neutralColor = "9a9a9a";

        public static float GetStat(Item item, EStat stat)
        {
            switch (stat)
            {
                case EStat.Recoil: return item is Mod recoilMod ? recoilMod.Recoil : 0f;
                case EStat.Ergonomics: return item is Mod ergoMod ? ergoMod.Ergonomics : 0f;
                case EStat.Weight: return item.Template != null ? item.Template.Weight : 0f;
                default: return 0f;
            }
        }

        public static string StatName(EStat stat)
        {
            switch (stat)
            {
                case EStat.Recoil: return "Recoil";
                case EStat.Ergonomics: return "Ergo";
                default: return "Weight";
            }
        }

        // Short, colored label for the price tag spot: "-6%", "+3", "0.25kg".
        // With compareTo (dropdown entries, part currently in the slot) it's the change when swapping,
        // same as Modding Stats Helper's comparison tooltip. Without it the part's own value.
        public static string GetStatLabel(Item item, EStat stat, Item compareTo = null)
        {
            float value = GetStat(item, stat);
            if (compareTo != null)
                value -= GetStat(compareTo, stat);

            if (Math.Abs(value) < (stat == EStat.Weight ? 0.005f : 0.05f))
                return TraderModdingUtils.ColorText(stat == EStat.Weight && compareTo == null ? "0kg" : "0", neutralColor);

            // Recoil and weight: less is better. Ergo: more is better.
            bool good = stat == EStat.Ergonomics ? value > 0f : value < 0f;
            string number = stat == EStat.Weight ? value.ToString(Math.Abs(value) < 1f ? "0.00" : "0.0", invariant) : value.ToString("0.#", invariant);
            string text = (value > 0f && (compareTo != null || stat != EStat.Weight) ? "+" : "") + number +
                          (stat == EStat.Recoil ? "%" : stat == EStat.Weight ? "kg" : "");

            // A part's own weight isn't good or bad, only the change is
            if (stat == EStat.Weight && compareTo == null)
                return TraderModdingUtils.ColorText(text, "d8d8d8");
            return TraderModdingUtils.ColorText(text, good ? goodColor : badColor);
        }

        // One color per stat, so it's clear at a glance which stat the tags show while cycling
        public static string StatColorHex(EStat stat)
        {
            switch (stat)
            {
                case EStat.Recoil: return "c58bff";       // purple
                case EStat.Ergonomics: return "ffb347";   // amber
                default: return "ffffff";                 // weight: white
            }
        }

        // Very dark grey, a bit lighter than the black price row so the two rows read as separate
        public static readonly UnityEngine.Color StatTagBackground = new UnityEngine.Color(0.06f, 0.06f, 0.06f);

        // Colored letter in front of the stat value: R / E / W
        public static string StatLetter(EStat stat)
        {
            string letter = stat == EStat.Recoil ? "R" : stat == EStat.Ergonomics ? "E" : "W";
            return "<b>" + TraderModdingUtils.ColorText(letter, StatColorHex(stat)) + "</b>";
        }

        static string ColoredStatName(EStat stat)
        {
            return "<b>" + TraderModdingUtils.ColorText(StatName(stat).ToUpperInvariant(), StatColorHex(stat)) + "</b>";
        }

        // Sort key for "best first": least recoil, most ergo, least weight
        public static float SortKey(Item item, EStat stat)
        {
            float value = GetStat(item, stat);
            return stat == EStat.Ergonomics ? -value : value;
        }

        // Two short lines, small dropdowns are only two tiles wide
        // Line under the sort buttons, empty = hidden
        public static string HintText()
        {
            if (Globals.statLabel != null)
                return "Best " + ColoredStatName(Globals.statLabel.Value) + " first\n<color=#9a9a9a>vs current, wheel: next</color>";
            if (!TraderModdingConfig.StatLabelsOnAlt.Value)
                return "";
            if (Globals.dropdownSortStat != null)
                return "<color=#9a9a9a>now by</color> " + ColoredStatName(Globals.dropdownSortStat.Value) + "<color=#9a9a9a>, Alt: stats</color>";
            return "<color=#9a9a9a>hold <b>Alt</b>: sort by stats</color>";
        }

        public static readonly ESortMode[] SortModes = { ESortMode.Name, ESortMode.Price, ESortMode.Game };

        public static string SortModeName(ESortMode mode)
        {
            switch (mode)
            {
                case ESortMode.Name: return "NAME";
                case ESortMode.Price: return "PRICE";
                default: return "GAME";
            }
        }

    }

    // The dropdowns list the fake stash in reverse insertion order, so every array here is built in the
    // order the player should see and then reversed. The name order never changes and is cached,
    // the price order depends on the trader data and is rebuilt on demand (a few thousand parts, cheap).
    internal static class ModSorting
    {
        static Item[] gameOrder = Array.Empty<Item>();
        static readonly Dictionary<ESortMode, Item[]> cache = new Dictionary<ESortMode, Item[]>();
        static readonly Dictionary<ESortMode, Dictionary<MongoID, int>> rankCache = new Dictionary<ESortMode, Dictionary<MongoID, int>>();

        public static void SetAllMods(Item[] allModsGameOrder)
        {
            gameOrder = allModsGameOrder ?? Array.Empty<Item>();
            cache.Clear();
            rankCache.Clear();
        }

        public static Item[] AllModsGameOrder => gameOrder;

        public static void InvalidatePrices()
        {
            cache.Remove(ESortMode.Price);
            rankCache.Remove(ESortMode.Price);
        }

        public static Item[] Get(ESortMode mode)
        {
            if (mode == ESortMode.Game)
                return gameOrder;

            if (cache.TryGetValue(mode, out Item[] sorted))
                return sorted;

            sorted = Build(mode);
            cache[mode] = sorted;
            return sorted;
        }

        // Position of a part in the dropdown (0 = top left). The dropdown can't rely on the fake stash order:
        // its grid keeps items in a dictionary, which refills freed slots in reverse after a rebuild.
        public static int DisplayRank(ESortMode mode, MongoID tpl)
        {
            if (!rankCache.TryGetValue(mode, out var ranks))
            {
                Item[] items = Get(mode);
                int n = items.Length;
                ranks = new Dictionary<MongoID, int>(n);
                for (int i = 0; i < n; i++)
                {
                    // Game order is shown as is, the sorted arrays are stored reversed (see Build)
                    int rank = mode == ESortMode.Game ? i : n - 1 - i;
                    if (!ranks.ContainsKey(items[i].TemplateId))
                        ranks[items[i].TemplateId] = rank;
                }
                rankCache[mode] = ranks;
            }
            return ranks.TryGetValue(tpl, out int r) ? r : int.MaxValue;
        }

        static Item[] Build(ESortMode mode)
        {
            int n = gameOrder.Length;
            string[] names = new string[n];
            float[] keys = new float[n];
            int[] idx = new int[n];

            for (int i = 0; i < n; i++)
            {
                Item item = gameOrder[i];
                idx[i] = i;
                names[i] = item.LocalizedShortName() ?? "";

                if (mode == ESortMode.Price)
                    keys[i] = PriceKey(item);
            }

            Array.Sort(idx, (a, b) =>
            {
                if (mode != ESortMode.Name)
                {
                    int byKey = keys[a].CompareTo(keys[b]);
                    if (byKey != 0) return byKey;
                }
                return string.Compare(names[a], names[b], StringComparison.InvariantCultureIgnoreCase);
            });

            // Display order -> insertion order
            Item[] result = new Item[n];
            for (int i = 0; i < n; i++)
                result[n - 1 - i] = gameOrder[idx[i]];
            return result;
        }

        // Rubles of the offer the price tag shows. Barters (no ruble value) after money offers, nothing at all last.
        static float PriceKey(Item item)
        {
            // Same offer as the dropdown tag (the trader only view never shows flea prices)
            ResolvedOffer offer = TraderModdingUtils.ResolveTagOffer(item.TemplateId, true);
            if (offer.kind == EOfferKind.None)
                return float.MaxValue;
            if (offer.kind == EOfferKind.Barter || offer.money == null)
                return float.MaxValue / 2f;

            if (!TraderModdingUtils.TryParseCost(offer.money.cost_string, out int amount))
                return float.MaxValue / 2f;

            switch (offer.money.cost_string[offer.money.cost_string.Length - 1])
            {
                case 'd': return amount * (float)(Globals.dollars_to_rubles > 0 ? Globals.dollars_to_rubles : 132);
                case 'e': return amount * (float)(Globals.euros_to_rubles > 0 ? Globals.euros_to_rubles : 145);
                default: return amount;
            }
        }
    }
}
