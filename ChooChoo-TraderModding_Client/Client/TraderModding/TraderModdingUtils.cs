using System.Threading.Tasks;
using SPTushonka.Common.Http;
using EFT;
using EFT.InventoryLogic;
using System.Text.Json;
using UnityEngine.UI;
using UnityEngine;
using UnityEngine.EventSystems;
using System.Linq;
using EFT.UI;
using System;
using EFT.UI.DragAndDrop;
using TMPro;
using System.Collections.Generic;
using System.Globalization;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using TraderModding.Config;

namespace TraderModding
{
    internal class TraderModdingUtils
    {
        public static CultureInfo cultureInfo = CultureInfo.CreateSpecificCulture("de-de");

        public const string ruble_colorstring = "<color=#c4bc89> ₽</color>";
        public const string dollar_colorstring = "<color=#03d100> $</color>";
        public const string euro_colorstring = "<color=#0073de> €</color>";

        // The panel has its own caption bar now, the text only holds the prices
        public const string build_cost_header = "";
        public const string build_cost_footer = "";

        // The response classes use plain fields
        static readonly JsonSerializerOptions jsonOptions = new JsonSerializerOptions { IncludeFields = true };

        // new GameObject(name, types) needs the game's own type objects, adding the components does the same
        public static GameObject NewUIObject(string name)
        {
            GameObject go = new GameObject(name);
            go.AddComponent<RectTransform>();
            return go;
        }

        public static GameObject NewUIImage(string name)
        {
            GameObject go = NewUIObject(name);
            go.AddComponent<Image>();
            return go;
        }

        public static TraderData GetTraderMods(bool flea)
        {
            string json = flea ? RequestHandler.GetJson("/choochoo-trader-modding/json-flea") : RequestHandler.GetJson("/choochoo-trader-modding/json");
            return JsonSerializer.Deserialize<TraderData>(json, jsonOptions);
        }

        public static TraderData GetData(bool flea)
        {
            TraderData traderData = null;
            Task task = Task.Run(delegate
            {
                traderData = TraderModdingUtils.GetTraderMods(flea);
            });

            try { task.Wait(); }
            catch (Exception e) { ModLog.Error("[TraderModding] Failed to get trader data: " + e.InnerException?.Message); }

            return traderData;
        }

        public static BarterResponse GetBarters()
        {
            BarterResponse barters = null;
            Task task = Task.Run(delegate
            {
                barters = JsonSerializer.Deserialize<BarterResponse>(RequestHandler.GetJson("/choochoo-trader-modding/barters"), jsonOptions);
            });

            try { task.Wait(); }
            catch (Exception e) { ModLog.Error("[TraderModding] Failed to get barters (server mod outdated?): " + e.InnerException?.Message); }

            return barters;
        }

        public static bool CanAffordBarter(BarterInfo barter, Dictionary<MongoID, int> stock)
        {
            foreach (var req in barter.requirements)
                if (!stock.TryGetValue(req.Key, out int have) || have < req.Value)
                    return false;
            return true;
        }

        /// <summary>
        /// The one place that decides which offer a part uses:
        /// trader money offer > barter the stash can pay > flea > barter the stash can't pay (tag only) > flea tag only.
        /// The trader only checkbox doesn't matter here, it only filters the dropdown lists.
        /// </summary>
        public static ResolvedOffer ResolveOffer(MongoID tpl)
        {
            Globals.traderModInfo.TryGetValue(tpl, out ModInfo money);
            if (money != null && !money.IsFlea)
                return new ResolvedOffer { kind = EOfferKind.Trader, money = money, quickBuyable = true, affordable = true };

            BarterInfo bestBarter = null;
            bool barterAffordable = false;
            if (TraderModdingConfig.ShowBarterOffers.Value && Globals.barterInfo.TryGetValue(tpl, out var barters))
            {
                foreach (var barter in barters)
                {
                    bool usable = !barter.noQuickBuy && !barter.LimitReached && CanAffordBarter(barter, Globals.barterStock);
                    if (usable) { bestBarter = barter; barterAffordable = true; break; }
                    if (bestBarter == null) bestBarter = barter;
                }
            }

            if (bestBarter != null && barterAffordable)
                return new ResolvedOffer { kind = EOfferKind.Barter, barter = bestBarter, quickBuyable = TraderModdingConfig.QuickBuyBarters.Value, affordable = true };

            bool fleaVisible = money != null;
            if (fleaVisible && money.IsQuickBuyable)
                return new ResolvedOffer { kind = EOfferKind.Flea, money = money, quickBuyable = true, affordable = true };

            if (bestBarter != null)
                return new ResolvedOffer { kind = EOfferKind.Barter, barter = bestBarter, quickBuyable = false, affordable = false };

            if (fleaVisible)
                return new ResolvedOffer { kind = EOfferKind.Flea, money = money, quickBuyable = false, affordable = true };

            return new ResolvedOffer { kind = EOfferKind.None };
        }

        // "2x Bolts +1": first requirement, and how many other ones there are
        static string GetBarterTagText(BarterInfo barter)
        {
            if (barter.requirements.Count == 0)
                return "Barter";
            var first = barter.requirements[0];
            string text = first.Value + "x " + first.Key.LocalizedShortName();
            if (barter.requirements.Count > 1)
                text += " +" + (barter.requirements.Count - 1);
            return text;
        }

        public static async Task<Dictionary<string, FleaOfferData>> GetFleaOffersAsync(List<string> tpls)
        {
            var result = new Dictionary<string, FleaOfferData>();
            try
            {
                string body = JsonSerializer.Serialize(new { tpls });
                string json = await Task.Run(() => RequestHandler.PostJson("/choochoo-trader-modding/flea-offers", body));
                var response = JsonSerializer.Deserialize<FleaOffersResponse>(json, jsonOptions);
                if (response?.offers != null)
                    foreach (var offer in response.offers)
                        if (!string.IsNullOrEmpty(offer.tpl))
                            result[offer.tpl] = offer;
            }
            catch (Exception e)
            {
                ModLog.Error("[TraderModding] Failed to get flea offers: " + e.Message);
            }
            return result;
        }

        // Cost strings look like "12345r" / "678d" / "90e". Flea prices are prefixed with a 0, f.e. "012345r"
        public static bool TryParseCost(string costString, out int amount)
        {
            amount = 0;
            if (string.IsNullOrEmpty(costString) || costString.Length < 2)
                return false;
            return Int32.TryParse(costString.Substring(0, costString.Length - 1), NumberStyles.Integer, CultureInfo.InvariantCulture, out amount);
        }

        // Length check so a (theoretical) free trader item "0r" isn't mistaken for a flea price
        public static bool IsFleaCost(string costString)
        {
            return costString != null && costString.Length > 2 && costString[0] == '0';
        }

        // Price tag on the bottom of the item view. While Alt is held, dropdown entries get a second row above it
        // with the stat change, so price and stat can be compared at once. Build slot views never get a stat row
        // (the part in the slot is what the dropdown compares against).
        public static void AddItemPriceTag(ModdingSelectableItemView modItemView, Item item, bool addToGlobalList = true)
        {
            TextMeshProUGUI caption = modItemView.Caption;
            ItemViewStats itemViewStats = modItemView.ItemViewStats;
            if (itemViewStats == null) { ModLog.Error("Couldn't add price tag (itemViewStats == null)"); return; }

            Image modTypeIcon = itemViewStats._modTypeIcon;
            if (caption == null || modTypeIcon == null)
                return;

            // Remember the view, the Alt stat labels redo the dropdown tags when Alt is pressed / released
            Globals.taggedViews[modItemView] = (item, addToGlobalList);

            bool showStat = addToGlobalList && Globals.statLabel != null;
            // Dropdown entries: price tag setting. Slot views: see ShouldShowSlotPriceTag.
            bool showPrice = addToGlobalList ? TraderModdingConfig.ShowPriceTags.Value : ShouldShowSlotPriceTag(item);
            if (!showPrice && !showStat)
                return;

            // Nudge the icon a bit 
            modTypeIcon.transform.localPosition = new Vector3(-8, -8, 0);

            bool addedAny = false;

            if (showPrice && TryGetPriceTagText(item, out string costText, out Color priceBG, addToGlobalList))
            {
                CreateTagRow(modItemView, modTypeIcon, caption, costText, priceBG, 0, addToGlobalList);
                addedAny = true;
            }

            if (showStat)
            {
                // Change compared to the part in the slot, same as Modding Stats Helper's comparison
                Item compareTo = Globals.openDropdown?.ItemContext?.Slot?.ContainedItem;
                string statText = ModStats.GetStatLabel(item, Globals.statLabel.Value, compareTo);
                CreateTagRow(modItemView, modTypeIcon, caption, statText, ModStats.StatTagBackground, 1, addToGlobalList, ModStats.StatLetter(Globals.statLabel.Value));
                addedAny = true;
            }

            if (!addedAny)
                return;

            MoveVanillaValueAboveTags(modItemView, modTypeIcon, showStat ? 2 : 1);

            // Disable the not in eq icon (remember the vanilla state first, see RefreshAllTags)
            if (!Globals.hiddenVanillaIcons.ContainsKey(modItemView))
                Globals.hiddenVanillaIcons[modItemView] = (modItemView._notAvailable != null && modItemView._notAvailable.activeSelf,
                                                           modItemView._availableFromMerchants != null && modItemView._availableFromMerchants.activeSelf);
            if (modItemView._notAvailable != null)
                modItemView._notAvailable.SetActive(false);
            if (modItemView._availableFromMerchants != null)
                modItemView._availableFromMerchants.SetActive(false);
        }

        // Trader only view (not inverted): the dropdown lists what traders sell, so its tags don't fall back to the flea
        static bool IsTraderOnlyView()
        {
            return Globals.checkbox_traderOnly_toggle != null && Globals.checkbox_traderOnly_toggle.isOn
                && !TraderModdingConfig.InvertTraderSelection.Value;
        }

        // Offer for a dropdown tag: in the trader only view a flea price is replaced by the trader's barter (greyed out
        // if you can't pay it), or no tag at all. Slot tags and the cost panel keep the real offer, quick buy uses that.
        public static ResolvedOffer ResolveTagOffer(MongoID tpl, bool dropdownEntry)
        {
            ResolvedOffer offer = ResolveOffer(tpl);
            if (!dropdownEntry || offer.kind != EOfferKind.Flea || !IsTraderOnlyView())
                return offer;

            if (TraderModdingConfig.ShowBarterOffers.Value && Globals.barterInfo.TryGetValue(tpl, out var barters) && barters.Count > 0)
                return new ResolvedOffer { kind = EOfferKind.Barter, barter = barters[0], quickBuyable = false, affordable = false };
            return new ResolvedOffer { kind = EOfferKind.None };
        }

        internal static bool TryGetPriceTagText(Item item, out string costText, out Color background, bool dropdownEntry)
        {
            costText = null;
            background = Color.black;

            ResolvedOffer offer = ResolveTagOffer(item.TemplateId, dropdownEntry);
            if (offer.kind == EOfferKind.None)
                return false;

            bool isFleaItem = offer.kind == EOfferKind.Flea;
            bool isBarter = offer.kind == EOfferKind.Barter;

            if (isBarter)
            {
                costText = GetBarterTagText(offer.barter);
                if (!offer.affordable)
                    costText = ColorText(costText, "8a8a8a");
            }
            else
            {
                costText = offer.money.cost_string;
                if (!TryParseCost(costText, out _))
                    return false;

                if (isFleaItem)
                    costText = costText.Substring(1);

                if (TraderModdingConfig.AbbreviatePrices.Value)
                    TransformPriceTextToAbbreviated(ref costText);

                TransformPriceTextToColored(ref costText);
            }

            background = isFleaItem ? new Color(0.33f, 0.0f, 0.0f) :
                         isBarter ? new Color(0.0f, 0.12f, 0.3f) : Color.black;
            return true;
        }

        // One tag row (background + text) next to the mod type icon. Row 0 = the usual price spot, row 1 = one line above.
        // prefix: optional short text in the spot the mod type icon has in the price row (the stat letter)
        static void CreateTagRow(ModdingSelectableItemView modItemView, Image modTypeIcon, TextMeshProUGUI caption, string text, Color background, int row, bool addToGlobalList, string prefix = null)
        {
            float rowOffset = row * 1.1f;

            // Background
            Image colorPanel = modItemView.ColorPanel;
            GameObject tagBackground = GameObject.Instantiate(colorPanel.gameObject, modTypeIcon.transform, false);
            tagBackground.name = row == 0 ? "ItemPriceTagBG2" : "ItemStatTagBG";
            RectTransform bgRect = tagBackground.GetComponent<RectTransform>();
            PlaceTagBackground(modItemView, modTypeIcon, bgRect, row);
            // On a dropdown's first open the game lays the icon out after we get here, so keep the size in sync
            TagBackgroundFitter fitter = tagBackground.AddComponent<TagBackgroundFitter>();
            fitter.view = modItemView;
            fitter.icon = modTypeIcon;
            fitter.row = row;
            tagBackground.GetComponent<Image>().color = background;

            // Create a copy of the name for the text
            GameObject tag = GameObject.Instantiate(caption.gameObject);
            tag.transform.SetParent(modTypeIcon.transform, false);
            tag.name = row == 0 ? "ItemPriceTag" : "ItemStatTag";
            tag.transform.SetSiblingIndex(tagBackground.transform.GetSiblingIndex() + 1);

            RectTransform tagRect = tag.GetComponent<RectTransform>();
            tagRect.anchoredPosition = new Vector2(0, 0);
            tagRect.anchorMin = new Vector2(1.2f, rowOffset);
            tagRect.anchorMax = new Vector2(50, 1 + rowOffset);
            tagRect.offsetMin = tagRect.offsetMax = tagRect.pivot = Vector2.zero;

            tag.GetComponent<TextMeshProUGUI>().text = text;

            if (addToGlobalList)
            {
                Globals.itemsInUseOverlays.Add(tag);
                Globals.itemsInUseOverlays.Add(tagBackground);
            }
            // Per view as well (dropdown entries too), so a single view's tags can be redone
            AddPriceTagNoGlobalCleanup(modItemView, tag, tagBackground);

            if (prefix != null)
            {
                GameObject prefixTag = GameObject.Instantiate(caption.gameObject);
                prefixTag.transform.SetParent(modTypeIcon.transform, false);
                prefixTag.name = "ItemStatLetter";
                prefixTag.transform.SetSiblingIndex(tag.transform.GetSiblingIndex() + 1);

                RectTransform prefixRect = prefixTag.GetComponent<RectTransform>();
                prefixRect.anchoredPosition = Vector2.zero;
                prefixRect.anchorMin = new Vector2(-0.2f, rowOffset);
                prefixRect.anchorMax = new Vector2(1.1f, 1 + rowOffset);
                prefixRect.offsetMin = prefixRect.offsetMax = prefixRect.pivot = Vector2.zero;

                TextMeshProUGUI prefixText = prefixTag.GetComponent<TextMeshProUGUI>();
                prefixText.alignment = TextAlignmentOptions.Center;
                prefixText.enableWordWrapping = false;
                prefixText.overflowMode = TextOverflowModes.Overflow;
                prefixText.text = prefix;

                if (addToGlobalList)
                    Globals.itemsInUseOverlays.Add(prefixTag);
                Globals.addedPriceTags[modItemView].Add(prefixTag);
            }
        }

        // Lays the tag background out in pixels, inside the item view's border: the view's edges are measured in the
        // icon's local space (the tag is parented to the icon), so it doesn't matter where the icon sits or how it's scaled.
        // Price row: from the icon's right edge, stat row: the full width. One icon height per row.
        const float tagBorderInset = 2f;
        // Reused, this runs every frame per tag. The game's own array type, a C# array would be copied and stay empty.
        static readonly Il2CppStructArray<Vector3> corners = new Il2CppStructArray<Vector3>(4);
        public static void PlaceTagBackground(ModdingSelectableItemView modItemView, Image modTypeIcon, RectTransform bgRect, int row)
        {
            RectTransform iconRect = modTypeIcon.rectTransform;
            RectTransform viewRect = modItemView.transform as RectTransform;
            Rect icon = iconRect.rect;

            float left = row == 0 ? icon.xMax : icon.xMin;
            float right = icon.xMin + icon.width * 4.5f;
            float bottom = icon.yMin + icon.height * (-0.1f + row * 1.1f);
            float top = icon.yMin + icon.height * (1f + row * 1.1f);

            if (viewRect != null)
            {
                viewRect.GetWorldCorners(corners);
                Vector3 viewMin = iconRect.InverseTransformPoint(corners[0]);
                Vector3 viewMax = iconRect.InverseTransformPoint(corners[2]);

                right = viewMax.x - tagBorderInset;
                if (row != 0) left = viewMin.x + tagBorderInset;
                bottom = Mathf.Max(bottom, viewMin.y + tagBorderInset);
            }

            // Anchor to the icon's bottom left corner, position and size in the icon's local units.
            // Only touch the rect when something changed, this runs every frame via TagBackgroundFitter.
            Vector2 position = new Vector2(left - icon.xMin, bottom - icon.yMin);
            Vector2 size = new Vector2(Mathf.Max(0f, right - left), Mathf.Max(0f, top - bottom));
            if (bgRect.anchorMin != Vector2.zero || bgRect.anchorMax != Vector2.zero || bgRect.pivot != Vector2.zero)
            {
                bgRect.anchorMin = bgRect.anchorMax = Vector2.zero;
                bgRect.pivot = Vector2.zero;
            }
            if ((bgRect.anchoredPosition - position).sqrMagnitude > 0.0001f)
                bgRect.anchoredPosition = position;
            if ((bgRect.sizeDelta - size).sqrMagnitude > 0.0001f)
                bgRect.sizeDelta = size;
        }

        private static void AddPriceTagNoGlobalCleanup(ModdingSelectableItemView modItemView, GameObject itemPriceTag, GameObject itemPriceTagBG)
        {
            if (!Globals.addedPriceTags.TryGetValue(modItemView, out List<GameObject> list))
            {
                list = new List<GameObject>();
                Globals.addedPriceTags[modItemView] = list;
            }
            list.Add(itemPriceTag);
            list.Add(itemPriceTagBG);
        }

        // The vanilla value text (mag ammo count, durability...) sits where the price tag goes, lift it above our tag rows.
        // The original spot is remembered so pooled views get it back.
        static void MoveVanillaValueAboveTags(ModdingSelectableItemView modItemView, Image modTypeIcon, int rows)
        {
            TextMeshProUGUI value = modItemView.ItemValue;
            if (value == null)
                return;
            ValueTextLifter lifter = value.GetComponent<ValueTextLifter>() ?? value.gameObject.AddComponent<ValueTextLifter>();
            lifter.icon = modTypeIcon.rectTransform;
            lifter.rows = rows;
            lifter.enabled = true;
        }

        static void RestoreVanillaValue(ModdingSelectableItemView modItemView)
        {
            TextMeshProUGUI value = modItemView.ItemValue;
            if (value == null)
                return;
            ValueTextLifter lifter = value.GetComponent<ValueTextLifter>();
            if (lifter != null)
                lifter.enabled = false;
        }

        public static void RemoveExistingPriceTag(ModdingSelectableItemView modItemView)
        {
            RestoreVanillaValue(modItemView);

            if (Globals.addedPriceTags.TryGetValue(modItemView, out var priceTagGOs))
            {
                foreach (GameObject priceTag in priceTagGOs)
                    if (priceTag != null)
                        GameObject.Destroy(priceTag);

                Globals.addedPriceTags.Remove(modItemView);
            }
        }

        // Item views are pooled and reused by the normal inventory modding screen, so don't leave our stuff on them
        public static void RemoveAllPriceTags()
        {
            foreach (ValueTextLifter lifter in ValueTextLifter.all.ToList())
                if (lifter != null)
                    lifter.enabled = false;
            Globals.taggedViews.Clear();
            Globals.hiddenVanillaIcons.Clear();

            foreach (var priceTagGOs in Globals.addedPriceTags.Values)
                foreach (GameObject priceTag in priceTagGOs)
                    if (priceTag != null)
                        GameObject.Destroy(priceTag);

            Globals.addedPriceTags.Clear();
        }

        // Slot views (the parts in the build): price only if the part actually gets bought, same rule as the build cost.
        // Parts on the gun or owned loose (green) don't show one, a price next to a green border read as "needs buying".
        public static bool ShouldShowSlotPriceTag(Item item)
        {
            if (TraderModdingConfig.ShowPriceTagsOnWeaponItems.Value)
                return true;
            if (!TraderModdingConfig.ShowPriceTags.Value)
                return false;

            Color unused = default;
            bool needsBuying = false, needsDetaching = false;
            GetColorForItem(item, ref unused, ref needsBuying, ref needsDetaching);
            return needsBuying;
        }

        // Moves the open dropdown's entries into "best first" order for the stat. Only sibling order changes,
        // the grid layout repositions them, nothing gets rebuilt. Ties keep the name order.
        public static void SortOpenDropdown(EStat stat)
        {
            EFT.UI.WeaponModding.DropDownMenu menu = Globals.openDropdown;
            if (menu == null || !menu.Open || menu._itemsContainer == null)
                return;

            Transform container = menu._itemsContainer;
            var entries = new List<(Transform t, float key, string name)>();
            for (int i = 0; i < container.childCount; i++)
            {
                Transform child = container.GetChild(i);
                ModdingSelectableItemView view = child.GetComponent<ModdingSelectableItemView>();
                if (view == null || view.Item == null)
                    continue;
                entries.Add((child, ModStats.SortKey(view.Item, stat), view.Item.LocalizedShortName() ?? ""));
            }

            entries.Sort((a, b) =>
            {
                int byKey = a.key.CompareTo(b.key);
                return byKey != 0 ? byKey : string.Compare(a.name, b.name, StringComparison.InvariantCultureIgnoreCase);
            });

            for (int i = 0; i < entries.Count; i++)
                entries[i].t.SetSiblingIndex(i);
        }

        // Put a freshly created dropdown entry (always the last child) where the sort mode wants it
        public static void InsertSortedDropdownEntry(Transform container, Transform entry, Item item)
        {
            ESortMode mode = TraderModdingConfig.SortMode.Value;
            int rank = ModSorting.DisplayRank(mode, item.TemplateId);
            for (int i = 0; i < container.childCount; i++)
            {
                Transform child = container.GetChild(i);
                if (child == entry) break;
                ModdingSelectableItemView view = child.GetComponent<ModdingSelectableItemView>();
                if (view == null || view.Item == null) continue;
                if (ModSorting.DisplayRank(mode, view.Item.TemplateId) > rank)
                {
                    entry.SetSiblingIndex(i);
                    return;
                }
            }
        }

        public static void ApplySortModeToOpenDropdown()
        {
            if (TraderModdingConfig.SortMode.Value == ESortMode.Price)
                ModSorting.InvalidatePrices();
            if (Globals.dropdownSortStat == null)
                SortOpenDropdownByMode();
            UpdateDropdownHint();
        }

        // Re-sort the whole open dropdown by the sort mode (sort mode switched while it's open)
        public static void SortOpenDropdownByMode()
        {
            EFT.UI.WeaponModding.DropDownMenu menu = Globals.openDropdown;
            if (menu == null || !menu.Open || menu._itemsContainer == null)
                return;

            ESortMode mode = TraderModdingConfig.SortMode.Value;
            Transform container = menu._itemsContainer;
            var entries = new List<(Transform t, int rank)>();
            for (int i = 0; i < container.childCount; i++)
            {
                Transform child = container.GetChild(i);
                ModdingSelectableItemView view = child.GetComponent<ModdingSelectableItemView>();
                if (view == null || view.Item == null) continue;
                entries.Add((child, ModSorting.DisplayRank(mode, view.Item.TemplateId)));
            }
            // Stable, equal ranks keep their order
            entries = entries.OrderBy(e => e.rank).ToList();
            for (int i = 0; i < entries.Count; i++)
                entries[i].t.SetSiblingIndex(i);
        }

        // Bar at the open dropdown: sort mode buttons, below what Alt does / which stat it's sorted by
        public static void EnsureDropdownHint(EFT.UI.WeaponModding.DropDownMenu menu, ModdingSelectableItemView fontSource)
        {
            if (menu == null || fontSource == null || fontSource.Caption == null)
                return;

            if (Globals.dropdownHint == null)
            {
                GameObject hintBG = NewUIImage("TraderModdingDropdownHint");
                hintBG.transform.SetParent(menu.transform, false);
                RectTransform bgRect = hintBG.GetComponent<RectTransform>();
                bgRect.anchorMin = bgRect.anchorMax = new Vector2(0f, 1f);
                bgRect.pivot = new Vector2(0f, 0f);
                bgRect.anchoredPosition = new Vector2(0f, 2f);
                hintBG.GetComponent<Image>().color = new Color(0f, 0f, 0f, 0.85f);

                VerticalLayoutGroup layout = hintBG.AddComponent<VerticalLayoutGroup>();
                layout.padding = new RectOffset(6, 6, 4, 3);
                layout.spacing = 3f;
                layout.childAlignment = TextAnchor.UpperLeft;
                layout.childControlWidth = layout.childControlHeight = true;
                layout.childForceExpandWidth = layout.childForceExpandHeight = false;
                ContentSizeFitter fitter = hintBG.AddComponent<ContentSizeFitter>();
                fitter.horizontalFit = fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

                // Sort  [NAME] [PRICE] [GAME]
                GameObject sortRow = NewUIObject("SortRow");
                sortRow.transform.SetParent(hintBG.transform, false);
                HorizontalLayoutGroup rowLayout = sortRow.AddComponent<HorizontalLayoutGroup>();
                rowLayout.spacing = 3f;
                rowLayout.childAlignment = TextAnchor.MiddleLeft;
                rowLayout.childControlWidth = rowLayout.childControlHeight = true;
                rowLayout.childForceExpandWidth = rowLayout.childForceExpandHeight = false;

                TextMeshProUGUI sortLabel = CreateHintText(fontSource, sortRow.transform, "Label");
                sortLabel.text = "Sort";
                sortLabel.color = new Color(0.49f, 0.51f, 0.52f, 1f);
                sortLabel.margin = new Vector4(0f, 0f, 3f, 0f);

                SortModeButton.buttons.Clear();
                foreach (ESortMode mode in ModStats.SortModes)
                {
                    GameObject button = NewUIImage("Sort" + mode);
                    button.transform.SetParent(sortRow.transform, false);
                    HorizontalLayoutGroup buttonLayout = button.AddComponent<HorizontalLayoutGroup>();
                    buttonLayout.padding = new RectOffset(7, 7, 1, 1);
                    buttonLayout.childControlWidth = buttonLayout.childControlHeight = true;
                    buttonLayout.childForceExpandWidth = buttonLayout.childForceExpandHeight = false;

                    TextMeshProUGUI buttonText = CreateHintText(fontSource, button.transform, "Text");
                    buttonText.text = ModStats.SortModeName(mode);
                    buttonText.fontSize = 12;
                    buttonText.alignment = TextAlignmentOptions.Center;

                    SortModeButton sortButton = button.AddComponent<SortModeButton>();
                    sortButton.mode = mode;
                    sortButton.background = button.GetComponent<Image>();
                    sortButton.label = buttonText;
                    SortModeButton.buttons.Add(sortButton);
                }

                TextMeshProUGUI tmp = CreateHintText(fontSource, hintBG.transform, "Text");
                Globals.dropdownHint = tmp;
                // Destroyed together with the other dropdown overlays when it closes
                Globals.itemsInUseOverlays.Add(hintBG);
            }

            UpdateDropdownHint();
        }

        static TextMeshProUGUI CreateHintText(ModdingSelectableItemView fontSource, Transform parent, string name)
        {
            GameObject textGO = GameObject.Instantiate(fontSource.Caption.gameObject, parent, false);
            textGO.name = name;
            foreach (var childFitter in textGO.GetComponents<ContentSizeFitter>())
                GameObject.Destroy(childFitter);
            TextMeshProUGUI tmp = textGO.GetComponent<TextMeshProUGUI>();
            tmp.enableWordWrapping = false;
            tmp.overflowMode = TextOverflowModes.Overflow;
            tmp.alignment = TextAlignmentOptions.Left;
            tmp.fontSize = 13;
            tmp.color = Color.white;
            tmp.raycastTarget = false;
            return tmp;
        }

        public static void UpdateDropdownHint()
        {
            if (Globals.dropdownHint != null)
            {
                string text = ModStats.HintText();
                Globals.dropdownHint.text = text;
                Globals.dropdownHint.gameObject.SetActive(!string.IsNullOrEmpty(text));
            }
            SortModeButton.RefreshAll();
        }

        // Dropdown closed: its entries go back to the pool
        public static void ForgetDropdownViews()
        {
            Globals.openDropdown = null;
            Globals.dropdownParts = null;
            Globals.dropdownSortStat = null;
            Globals.dropdownNeedsSort = false;
            Globals.dropdownHint = null;

            foreach (var view in Globals.taggedViews.Where(kv => kv.Value.isDropdownEntry).Select(kv => kv.Key).ToList())
            {
                Globals.taggedViews.Remove(view);
                Globals.addedPriceTags.Remove(view);
                Globals.hiddenVanillaIcons.Remove(view);
            }
        }

        // Alt pressed / released or stat switched: redo the tags of every view that is still on screen
        public static void RefreshAllTags()
        {
            foreach (var entry in Globals.taggedViews.ToList())
            {
                ModdingSelectableItemView view = entry.Key;
                if (view == null || !view.gameObject.activeInHierarchy)
                {
                    Globals.taggedViews.Remove(view);
                    continue;
                }

                // Only dropdown entries get stat rows, build slot views stay as they are
                if (!entry.Value.isDropdownEntry)
                    continue;

                RemoveExistingPriceTag(view);
                if (Globals.hiddenVanillaIcons.TryGetValue(view, out var icons))
                {
                    if (view._notAvailable != null) view._notAvailable.SetActive(icons.notAvailable);
                    if (view._availableFromMerchants != null) view._availableFromMerchants.SetActive(icons.fromMerchants);
                    Globals.hiddenVanillaIcons.Remove(view);
                }
                AddItemPriceTag(view, entry.Value.item, entry.Value.isDropdownEntry);
            }
        }

        public static void RemoveAllOverlays()
        {
            foreach (var go in Globals.itemsInUseOverlays)
                if (go != null)
                    GameObject.Destroy(go);

            Globals.itemsInUseOverlays.Clear();
        }

        // Slots of the build know which part they get. Dropdown entries: is there one left for this slot?
        static EPartSource GetPartSource(Item item)
        {
            if (Globals.buildParts == null)
                return EPartSource.None;
            if (Globals.buildParts.TryGetSource(item, out EPartSource source))
                return source;

            if (Globals.dropdownParts == null && Globals.script != null)
            {
                Item inSlot = Globals.openDropdown?.ItemContext?.Slot?.ContainedItem;
                Globals.dropdownParts = inSlot != null ? Globals.script.CountParts(inSlot) : Globals.buildParts;
            }
            return (Globals.dropdownParts ?? Globals.buildParts).SpareSource(item.TemplateId);
        }

        // Classifies the item (needs buying / needs detaching) and returns whether it should get a highlight color.
        // Classification must not depend on the highlight settings, otherwise turning a highlight off
        // made owned parts fall through to "needs buying" and Quick Buy bought duplicates.
        public static bool GetColorForItem(Item item, ref Color color, ref bool needsBuying, ref bool itemNeedsToBeDetached)
        {
            MongoID tpl = item.TemplateId;
            EPartSource source = GetPartSource(item);

            if (source == EPartSource.OnGun)
            {
                if (!TraderModdingConfig.HighlightOnWeaponItems.Value) return false;
                color = TraderModdingConfig.ColorOnWeapon.Value;
                return true;
            }

            if (source == EPartSource.Loose)
            {
                if (!TraderModdingConfig.HighlightUsableItems.Value) return false;
                color = TraderModdingConfig.ColorUsable.Value;
                return true;
            }

            if (source == EPartSource.InUse)
            {
                bool buyable = ResolveOffer(tpl).quickBuyable;
                needsBuying = buyable;
                itemNeedsToBeDetached = true;

                if (!TraderModdingConfig.HighlightAttachedItems.Value) return false;
                color = buyable ? TraderModdingConfig.ColorAttached.Value : TraderModdingConfig.ColorAttachedNonBuyable.Value;
                return true;
            }

            needsBuying = true;
            return false;
        }

        public static void TransformPriceTextToAbbreviated(ref string priceText)
        {
            if (!TryParseCost(priceText, out int amount) || amount < 1000)
                return;

            bool isFleaItem = IsFleaCost(priceText);
            char currency = priceText[priceText.Length - 1];

            float amountInK = amount / 1000.0f;

            string finalString = isFleaItem ? "0" : "";
            finalString += amountInK.ToString("F1", cultureInfo) + 'k' + currency;
            priceText = finalString;
        }

        public static void TransformPriceTextToColored(ref string priceText)
        {
            string priceTextNoCurrency = priceText.Substring(0, priceText.Length - 1);

            char currency = priceText.Last<char>();

            if (currency == 'r')
                priceText = priceTextNoCurrency + ruble_colorstring;
            else if (currency == 'd')
                priceText = priceTextNoCurrency + dollar_colorstring;
            else if (currency == 'e')
                priceText = priceTextNoCurrency + euro_colorstring;
        }

        public static string ColorText(string text, string hexcode)
        {
            return "<color=#" + hexcode + ">" + text + "</color>";
        }

        public static void UpdateBuildCost()
        {
            if (!Globals.isOnModdingScreen || Globals.buildCostTextGO == null)
                return;

            // Sum up all prices
            int amount_rubles = 0;
            int amount_dollars = 0;
            int amount_euros = 0;
            int flea_items = 0;
            int flea_rubles = 0;

            // Items traded away for barters, summed up per template
            Dictionary<MongoID, int> barterItems = new Dictionary<MongoID, int>();

            foreach (var itemToBuy in Globals.itemsToBuy)
            {
                ResolvedOffer offer = ResolveOffer(itemToBuy);
                if (!offer.quickBuyable)
                    continue;

                if (offer.kind == EOfferKind.Barter)
                {
                    foreach (var req in offer.barter.requirements)
                    {
                        barterItems.TryGetValue(req.Key, out int count);
                        barterItems[req.Key] = count + req.Value;
                    }
                    continue;
                }

                ModInfo modInfo = offer.money;
                string costString = modInfo.cost_string;
                if (!TryParseCost(costString, out int amount))
                    continue;

                if (modInfo.IsFlea)
                {
                    flea_items++;
                    char fleaCurrency = costString[costString.Length - 1];
                    flea_rubles += fleaCurrency == 'd' ? amount * Globals.dollars_to_rubles :
                                   fleaCurrency == 'e' ? amount * Globals.euros_to_rubles : amount;
                    // Flea gets its own row, the currency rows are trader money only
                    continue;
                }

                char currency = costString.Last<char>();
                if (currency == 'r')
                    amount_rubles += amount;
                else if (currency == 'd')
                    amount_dollars += amount;
                else if (currency == 'e')
                    amount_euros += amount;
            }


            // Rows: label left, value right, read as a sum. Trader money per currency, the flea share in roubles,
            // a separator and the total in roubles. Only trader roubles -> just the total. Barters and parts that
            // can't be bought below, they aren't money.
            var rows = new List<BuildCostRow>();
            int amount_total_rubles = amount_rubles + amount_dollars * Globals.dollars_to_rubles + amount_euros * Globals.euros_to_rubles + flea_rubles;

            if (amount_dollars > 0 || amount_euros > 0 || flea_items > 0)
            {
                if (amount_dollars > 0) rows.Add(BuildCostRow.Value("", FormatMoney(amount_dollars, 'd')));
                if (amount_euros > 0) rows.Add(BuildCostRow.Value("", FormatMoney(amount_euros, 'e')));
                if (amount_rubles > 0) rows.Add(BuildCostRow.Value("", FormatMoney(amount_rubles, 'r')));
                // Flea prices move around, so make it obvious how much of the total depends on them
                if (flea_items > 0)
                    rows.Add(BuildCostRow.Value(ColorText("Flea (" + flea_items + ")", "d46a6a"), FormatMoney(flea_rubles, 'r')));
                rows.Add(BuildCostRow.Separator());
            }
            if (amount_total_rubles > 0)
                rows.Add(BuildCostRow.Total("Total", FormatMoney(amount_total_rubles, 'r')));

            // Make it obvious what quick buy trades away
            if (barterItems.Count > 0)
            {
                if (rows.Count > 0) rows.Add(BuildCostRow.Divider());
                rows.Add(BuildCostRow.Small(ColorText("Barter", "6a9ad4"), ""));
                foreach (var kv in barterItems)
                    rows.Add(BuildCostRow.Small(ColorText(kv.Key.LocalizedShortName(), "9fb8d8"), ColorText(kv.Value + "x", "9fb8d8")));
            }

            // Missing parts that quick buy can't get, so the total isn't the full story
            // listed by name, they're rare and you want to know which ones
            int notBuyable = Globals.itemsNotBuyable.Count;
            if (notBuyable > 0)
            {
                if (rows.Count > 0) rows.Add(BuildCostRow.Divider());
                rows.Add(BuildCostRow.Small(ColorText("+ " + notBuyable + (notBuyable == 1 ? " part" : " parts") + " not buyable", "8a8a8a"), ""));
                foreach (var group in Globals.itemsNotBuyable.GroupBy(id => id))
                    rows.Add(BuildCostRow.Small(ColorText("  " + group.Key.LocalizedShortName(), "a0a0a0"), group.Count() > 1 ? ColorText(group.Count() + "x", "a0a0a0") : ""));
            }

            RenderBuildCostRows(rows);

            // The buy list is final now, button look follows it
            UpdateQuickBuyLabel();
        }

        // "3.686 ₽" with the colored currency sign
        static string FormatMoney(int amount, char currency)
        {
            string text = amount.ToString("N0", cultureInfo) + currency;
            TransformPriceTextToColored(ref text);
            return text;
        }

        internal struct BuildCostRow
        {
            public string left, right;
            public bool separator, subtle, total, small;

            public static BuildCostRow Value(string left, string right) => new BuildCostRow { left = left, right = right };
            public static BuildCostRow Total(string left, string right) => new BuildCostRow { left = left, right = right, total = true };
            public static BuildCostRow Small(string left, string right) => new BuildCostRow { left = left, right = right, small = true };
            public static BuildCostRow Separator() => new BuildCostRow { separator = true };
            // Faint line between the sections below the total (barters, not buyable)
            public static BuildCostRow Divider() => new BuildCostRow { separator = true, subtle = true };
        }

        public static void ClearBuildCostRows()
        {
            if (Globals.buildCostTextGO == null)
                return;
            Transform container = Globals.buildCostTextGO.transform;
            for (int i = 0; i < container.childCount; i++)
            {
                Transform child = container.GetChild(i);
                // Inactive right away so the layout doesn't count it until Destroy happens at the end of the frame
                child.gameObject.SetActive(false);
                GameObject.Destroy(child.gameObject);
            }
        }

        static void RenderBuildCostRows(List<BuildCostRow> rows)
        {
            ClearBuildCostRows();
            Transform container = Globals.buildCostTextGO.transform;
            float size = TraderModdingConfig.BuildCostFontSize.Value;

            foreach (var row in rows)
            {
                if (row.separator)
                {
                    GameObject line = NewUIImage("Separator");
                    line.transform.SetParent(container, false);
                    Image lineImage = line.GetComponent<Image>();
                    lineImage.color = row.subtle ? new Color(0.36f, 0.38f, 0.39f, 0.35f) : new Color(0.36f, 0.38f, 0.39f, 1f);
                    lineImage.raycastTarget = false;
                    LayoutElement lineLayout = line.AddComponent<LayoutElement>();
                    lineLayout.minHeight = lineLayout.preferredHeight = 1f;
                    continue;
                }

                GameObject rowGO = NewUIObject("Row");
                rowGO.transform.SetParent(container, false);
                HorizontalLayoutGroup layout = rowGO.AddComponent<HorizontalLayoutGroup>();
                layout.childControlWidth = layout.childControlHeight = true;
                layout.childForceExpandWidth = true;
                layout.childForceExpandHeight = false;
                layout.spacing = 4f;

                float rowSize = row.small ? size * 0.75f : size;
                CreateRowText(rowGO.transform, row.left, TextAlignmentOptions.Left, rowSize * (row.small ? 1f : 0.75f), new Color(0.6f, 0.62f, 0.63f, 1f));
                CreateRowText(rowGO.transform, row.right, TextAlignmentOptions.Right, rowSize, row.total ? Color.white : new Color(0.8f, 0.8f, 0.8f, 1f));
            }
        }

        static void CreateRowText(Transform parent, string text, TextAlignmentOptions alignment, float fontSize, Color color)
        {
            GameObject textGO = NewUIObject("Text");
            textGO.transform.SetParent(parent, false);
            TextMeshProUGUI tmp = textGO.AddComponent<TextMeshProUGUI>();
            if (Globals.buildCostFont != null)
            {
                tmp.font = Globals.buildCostFont;
                if (Globals.buildCostFontMaterial != null) tmp.fontSharedMaterial = Globals.buildCostFontMaterial;
            }
            tmp.fontSize = fontSize;
            tmp.alignment = alignment == TextAlignmentOptions.Left ? TextAlignmentOptions.MidlineLeft : TextAlignmentOptions.MidlineRight;
            tmp.color = color;
            tmp.enableWordWrapping = false;
            tmp.overflowMode = TextOverflowModes.Overflow;
            tmp.raycastTarget = false;
            tmp.text = text ?? "";
        }

        // Same as the game does it for its own (MyExtensions.SetUnlockStatus). Not interactable also makes the background darker.
        static void Enable(CanvasGroup button, bool enabled)
        {
            if (button == null) return;
            button.alpha = enabled ? 1f : 0.3f;
            button.interactable = enabled;
        }

        // Yellow like the slots with something to detach, otherwise it looks like the game's own buttons when they're disabled
        public static void SetDetachButton(bool somethingToDetach)
        {
            Enable(Globals.detachButtonCanvasGroup, somethingToDetach);
            if (Globals.detachButtonIcon != null)
            {
                Color attached = TraderModdingConfig.ColorAttached.Value;
                Globals.detachButtonIcon.color = somethingToDetach ? new Color(attached.r, attached.g, attached.b, 1f) : Globals.vanillaIconColor;
            }
        }

        // Green, or the same disabled look
        public static void SetQuickBuyButton(bool clickable)
        {
            Enable(Globals.quickbuyButtonCanvasGroup, clickable);
            if (Globals.quickbuyButtonBackground != null)
                Globals.quickbuyButtonBackground.color = clickable ? new Color(0.5f, 0.7f, 0.4f, 1f) : Globals.vanillaButtonColor;
            if (Globals.quickbuyButtonIcon != null)
                Globals.quickbuyButtonIcon.color = clickable ? new Color(0.5f, 1f, 0.3f, 1f) : Globals.vanillaIconColor;
        }

        public static void ClearBuyAndDetachItems()
        {
            Globals.itemsToBuy.Clear();
            Globals.itemsToDetach.Clear();
            Globals.itemsNotBuyable.Clear();

            SetDetachButton(false);
            
            SetQuickBuyButton(false);
        }

        // Label and look of the quick buy button. With assembling on, a click always does something (assemble, or the
        // game's missing parts window), so it's only dimmed when it would really do nothing: buy only and nothing to buy.
        public static void UpdateQuickBuyLabel()
        {
            bool hasBuild = Globals.script != null && Globals.script.HasBuild;
            bool hasBody = Globals.script != null && Globals.script.HasWeaponBody;
            // Assembling needs a weapon body that fits the build, like vanilla's Assemble button
            bool assembles = TraderModdingConfig.QuickBuyAlsoAssembles.Value && hasBody;
            bool somethingToBuy = Globals.itemsToBuy.Count > 0;
            // The body already carries exactly this build, nothing left to do
            bool built = hasBody && !somethingToBuy && Globals.script.IsBuilt;

            if (Globals.quickbuyLabel != null)
            {
                bool clickable = (assembles && !built) || somethingToBuy;
                string top, bottom;
                if (!hasBuild)
                {
                    top = "QUICK BUY ITEMS";
                    bottom = "NO BUILD SELECTED";
                }
                else if (!hasBody)
                {
                    top = somethingToBuy ? "QUICK BUY ITEMS" : "NOTHING TO BUY";
                    bottom = "NO WEAPON TO ASSEMBLE";
                }
                else if (built)
                {
                    top = "NOTHING TO DO";
                    bottom = "WEAPON IS BUILT";
                }
                else
                {
                    top = assembles ? (somethingToBuy ? "BUY + ASSEMBLE" : "ASSEMBLE") : "QUICK BUY ITEMS";
                    bottom = assembles ? (somethingToBuy ? "SHIFT + CLICK: ONLY BUY" : "NOTHING TO BUY") : "SHIFT + CLICK: ALSO ASSEMBLE";
                }

                // Top line: dim when a click does nothing, bright when it does, white while hovered. Bottom line always grey.
                string topColor = !clickable ? "6f7376" : Globals.quickbuyHovered ? "ffffff" : "c9cbcc";
                Globals.quickbuyLabel.color = Color.white;
                Globals.quickbuyLabel.text = ColorText(top, topColor) + "\n<size=75%>" + ColorText(bottom, "7d8285") + "</size>";
            }

            SetQuickBuyButton((assembles && !built) || somethingToBuy);

            // The game only sets this text when the button turns on or off, and has none for a finished gun
            if (Globals.script?.__instance != null && Globals.script.__instance._assembleHoverArea != null)
                Globals.script.__instance._assembleHoverArea.SetMessageText(
                    built ? "Weapon has been built" : Globals.script.__instance.AssembleHoverErrorText, false);
        }
    }
    // Keeps the vanilla value text (mag ammo count...) one tag row per row above its spot while our tags are shown.
    // The text sits at the bottom of its own layout group, so padding below it does the lifting and the game's layout
    // keeps placing it. Everything restored on disable.
    internal class ValueTextLifter : MonoBehaviour
    {
        public ValueTextLifter(System.IntPtr pointer) : base(pointer) { }

        // Every lifter, also the ones on inactive (pooled) views, so leaving the screen can switch them all off
        public static readonly HashSet<ValueTextLifter> all = new HashSet<ValueTextLifter>();

        public RectTransform icon;
        public int rows = 1;
        LayoutGroup group;
        RectOffset original;

        void Awake() { all.Add(this); }
        void OnDestroy() { all.Remove(this); }

        void LateUpdate()
        {
            if (icon == null || transform.parent == null) return;
            if (group == null)
            {
                group = transform.parent.GetComponent<LayoutGroup>();
                if (group == null) return;
                original = group.padding;
            }

            float groupScale = group.transform.lossyScale.y;
            float scale = groupScale != 0f ? icon.lossyScale.y / groupScale : 1f;
            int bottom = original.bottom + Mathf.RoundToInt(icon.rect.height * (1.1f * rows + 0.35f) * scale);
            if (group.padding.bottom != bottom)
                group.padding = new RectOffset(original.left, original.right, original.top, bottom);
        }

        void OnDisable()
        {
            if (group != null)
                group.padding = original;
            group = null;
        }
    }

    // Keeps a tag background fitted to its item view (the game lays the views out after we add the tags)
    internal class TagBackgroundFitter : MonoBehaviour
    {
        public TagBackgroundFitter(System.IntPtr pointer) : base(pointer) { }

        public ModdingSelectableItemView view;
        public Image icon;
        public int row;

        void LateUpdate()
        {
            if (view == null || icon == null) return;
            TraderModdingUtils.PlaceTagBackground(view, icon, (RectTransform)transform, row);
        }
    }
    // NAME / PRICE / GAME at the open dropdown: switch the sort mode, the list re-sorts in place
    internal class SortModeButton : MonoBehaviour, IPointerClickHandler, IPointerEnterHandler, IPointerExitHandler
    {
        public SortModeButton(System.IntPtr pointer) : base(pointer) { }

        public static readonly List<SortModeButton> buttons = new List<SortModeButton>();

        public ESortMode mode;
        public Image background;
        public TextMeshProUGUI label;
        bool hovered;

        // Colors of the left buttons (NEW BUILD, OPEN...), the active mode is the light "selected" look
        static readonly Color idleColor = new Color(0.169f, 0.176f, 0.18f, 1f);
        static readonly Color hoverColor = new Color(0.27f, 0.285f, 0.29f, 1f);
        static readonly Color activeColor = new Color(0.78f, 0.8f, 0.81f, 1f);

        bool Active => Globals.dropdownSortStat == null && Globals.statLabel == null && TraderModdingConfig.SortMode.Value == mode;

        public static void RefreshAll()
        {
            buttons.RemoveAll(b => b == null);
            foreach (var b in buttons) b.Refresh();
        }

        public void Refresh()
        {
            if (background == null || label == null) return;
            bool active = Active;
            background.color = active ? activeColor : hovered ? hoverColor : idleColor;
            label.color = active ? new Color(0.08f, 0.08f, 0.08f, 1f) : hovered ? Color.white : new Color(0.79f, 0.8f, 0.8f, 1f);
        }

        public void OnPointerEnter(PointerEventData eventData) { hovered = true; Refresh(); }
        public void OnPointerExit(PointerEventData eventData) { hovered = false; Refresh(); }

        public void OnPointerClick(PointerEventData eventData)
        {
            if (eventData.button != PointerEventData.InputButton.Left) return;
            if (TraderModdingConfig.SortMode.Value == mode && Globals.dropdownSortStat == null) return;

            // Drops a stat sort from Alt, the open list follows the new mode right away (SettingChanged does the rest)
            Globals.dropdownSortStat = null;
            if (TraderModdingConfig.SortMode.Value != mode)
                TraderModdingConfig.SortMode.Value = mode;
            else
                TraderModdingUtils.ApplySortModeToOpenDropdown();
        }
    }
}
