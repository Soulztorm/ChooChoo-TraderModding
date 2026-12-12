using System.Threading.Tasks;
using SPT.Common.Http;
using EFT;
using EFT.InventoryLogic;
using Newtonsoft.Json;
using UnityEngine.UI;
using UnityEngine;
using System.Linq;
using EFT.UI;
using System;
using EFT.UI.DragAndDrop;
using TMPro;
using System.Collections.Generic;
using System.Globalization;
using TraderModding.Config;

namespace TraderModding
{
    internal class TraderModdingUtils
    {
        public static CultureInfo cultureInfo = CultureInfo.CreateSpecificCulture("de-de");

        public const string ruble_colorstring = "<color=#c4bc89> ₽</color>";
        public const string dollar_colorstring = "<color=#03d100> $</color>";
        public const string euro_colorstring = "<color=#0073de> €</color>";

        public const string build_cost_header = "-  Build Cost  -\n‾‾‾‾‾‾‾‾‾‾‾‾‾‾‾‾‾‾‾";
        public const string build_cost_footer = "\n‾‾‾‾‾‾‾‾‾‾‾‾‾‾‾‾‾‾‾";

        public static TraderData GetTraderMods(bool flea)
        {
            string json = flea ? RequestHandler.GetJson("/choochoo-trader-modding/json-flea") : RequestHandler.GetJson("/choochoo-trader-modding/json");
            return JsonConvert.DeserializeObject<TraderData>(json);
        }

        public static TraderData GetData(bool flea)
        {
            TraderData traderData = null;
            Task task = Task.Run(delegate
            {
                traderData = TraderModdingUtils.GetTraderMods(flea);
            });

            try { task.Wait(); }
            catch (Exception e) { ConsoleScreen.LogError("[TraderModding] Failed to get trader data: " + e.InnerException?.Message); }

            return traderData;
        }

        public static BarterResponse GetBarters()
        {
            BarterResponse barters = null;
            Task task = Task.Run(delegate
            {
                barters = JsonConvert.DeserializeObject<BarterResponse>(RequestHandler.GetJson("/choochoo-trader-modding/barters"));
            });

            try { task.Wait(); }
            catch (Exception e) { ConsoleScreen.LogError("[TraderModding] Failed to get barters (server mod outdated?): " + e.InnerException?.Message); }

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
                string body = JsonConvert.SerializeObject(new { tpls });
                string json = await Task.Run(() => RequestHandler.PostJson("/choochoo-trader-modding/flea-offers", body));
                var response = JsonConvert.DeserializeObject<FleaOffersResponse>(json);
                if (response?.offers != null)
                    foreach (var offer in response.offers)
                        if (!string.IsNullOrEmpty(offer.tpl))
                            result[offer.tpl] = offer;
            }
            catch (Exception e)
            {
                ConsoleScreen.LogError("[TraderModding] Failed to get flea offers: " + e.Message);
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

        public static void AddItemPriceTag(ModdingSelectableItemView modItemView, Item item, bool addToGlobalList = true)
        {
            TextMeshProUGUI caption = modItemView.Caption;
            ItemViewStats itemViewStats = modItemView.ItemViewStats;
            if (itemViewStats == null) { ConsoleScreen.LogError("Couldn't add price tag (itemViewStats == null)"); return; }

           Image modTypeIcon = itemViewStats._modTypeIcon;

            if (caption != null && modTypeIcon != null)
            {
                // Nudge the icon a bit 
                modTypeIcon.transform.localPosition = new Vector3(-8, -8, 0);
                
                ResolvedOffer offer = ResolveOffer(item.TemplateId);
                if (offer.kind != EOfferKind.None)
                {
                    bool isFleaItem = offer.kind == EOfferKind.Flea;
                    bool isBarter = offer.kind == EOfferKind.Barter;
                    string costText;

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
                            return;

                        if (isFleaItem)
                            costText = costText.Substring(1);

                        if (TraderModdingConfig.AbbreviatePrices.Value)
                            TransformPriceTextToAbbreviated(ref costText);

                        TransformPriceTextToColored(ref costText);
                    }

                    // Add a black background
                    Image colorPanel = modItemView.ColorPanel;

                    GameObject itemPriceTagBackground = GameObject.Instantiate(colorPanel.gameObject, modTypeIcon.transform, false);
                    itemPriceTagBackground.name = "ItemPriceTagBG2";
                    RectTransform bgRect = itemPriceTagBackground.GetComponent<RectTransform>();
                    bgRect.anchoredPosition = Vector2.zero;
                    bgRect.anchorMax = new Vector2(4.5f, 1f);
                    bgRect.anchorMin = new Vector2(1f, -0.1f);
                    bgRect.pivot = new Vector2(0.5f, 0.5f);
                    bgRect.sizeDelta = new Vector2(0.5f, 0.5f);
                    Image bgImage = itemPriceTagBackground.GetComponent<Image>();
                    bgImage.color = isFleaItem ? new Color(0.33f, 0.0f, 0.0f) :
                                    isBarter ? new Color(0.0f, 0.12f, 0.3f) : Color.black;

                    // Create a copy of the name for the price tag
                    GameObject itemPriceTag = GameObject.Instantiate(caption.gameObject);
                    itemPriceTag.transform.SetParent(modTypeIcon.transform, false);
                    itemPriceTag.name = "ItemPriceTag";
                    itemPriceTag.transform.SetSiblingIndex(itemPriceTagBackground.transform.GetSiblingIndex() + 1);

                    RectTransform priceTagRect = itemPriceTag.GetComponent<RectTransform>();
                    priceTagRect.anchoredPosition = new Vector2(0, 0);
                    priceTagRect.anchorMin = new Vector2(1.2f, 0);
                    priceTagRect.anchorMax = new Vector2(50, 1);
                    priceTagRect.offsetMin = priceTagRect.offsetMax = priceTagRect.pivot = Vector2.zero;

                    // Finally set the price
                    TextMeshProUGUI itemPriceText = itemPriceTag.GetComponent<TextMeshProUGUI>();
                    itemPriceText.text = costText;

                    if (addToGlobalList)
                    {
                        Globals.itemsInUseOverlays.Add(itemPriceTag);
                        Globals.itemsInUseOverlays.Add(itemPriceTagBackground);
                    }
                    else
                    {
                        AddPriceTagNoGlobalCleanup(modItemView, itemPriceTag, itemPriceTagBackground);
                    }


                    // Disable the not in eq icon
                    if (modItemView._notAvailable != null)
                        modItemView._notAvailable.SetActive(false);
                    if (modItemView._availableFromMerchants != null)
                        modItemView._availableFromMerchants.SetActive(false);
                }
            }
        }

        private static void AddPriceTagNoGlobalCleanup(ModdingSelectableItemView modItemView, GameObject itemPriceTag, GameObject itemPriceTagBG)
        {
            List<GameObject> list = new List<GameObject>();
            list.Add(itemPriceTag);
            list.Add(itemPriceTagBG);
            Globals.addedPriceTags[modItemView] = list;
        }

        public static void RemoveExistingPriceTag(ModdingSelectableItemView modItemView)
        {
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
            foreach (var priceTagGOs in Globals.addedPriceTags.Values)
                foreach (GameObject priceTag in priceTagGOs)
                    if (priceTag != null)
                        GameObject.Destroy(priceTag);

            Globals.addedPriceTags.Clear();
        }

        public static void RemoveAllOverlays()
        {
            foreach (var go in Globals.itemsInUseOverlays)
                if (go != null)
                    GameObject.Destroy(go);

            Globals.itemsInUseOverlays.Clear();
        }

        // Classifies the item (needs buying / needs detaching) and returns whether it should get a highlight color.
        // Classification must not depend on the highlight settings, otherwise turning a highlight off
        // made owned parts fall through to "needs buying" and Quick Buy bought duplicates.
        public static bool GetColorForItem(Item item, ref Color color, ref bool needsBuying, ref bool itemNeedsToBeDetached)
        {
            MongoID tpl = item.TemplateId;

            if (Globals.itemsOnGun.Contains(tpl))
            {
                if (!TraderModdingConfig.HighlightOnWeaponItems.Value) return false;
                color = TraderModdingConfig.ColorOnWeapon.Value;
                return true;
            }

            // Usable: loose in stash, or attached to a loose part that is itself part of this build
            // (vanilla assembler takes f.e. a muzzle brake + suppressor combo out of the stash as a whole)
            if (Globals.itemsAvailable.Contains(tpl) || Globals.itemsAvailableViaLooseParent.Contains(tpl))
            {
                if (!TraderModdingConfig.HighlightUsableItems.Value) return false;
                color = TraderModdingConfig.ColorUsable.Value;
                return true;
            }

            if (Globals.itemsInUseTemplates.Contains(tpl))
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
                }

                char currency = costString.Last<char>();
                if (currency == 'r')
                    amount_rubles += amount;
                else if (currency == 'd')
                    amount_dollars += amount;
                else if (currency == 'e')
                    amount_euros += amount;
            }


            string final_text = build_cost_header;

            if (amount_dollars > 0)
            {
                string dollars_text = amount_dollars.ToString() + "d";
                TransformPriceTextToColored(ref dollars_text);
                final_text += "\n" + dollars_text;
            }
            if (amount_euros > 0)
            {
                string euros_text = amount_euros.ToString() + "e";
                TransformPriceTextToColored(ref euros_text);
                final_text += (amount_dollars == 0 ? "\n" : "\n+ ") + euros_text;
            }
            if (amount_rubles > 0)
            {
                string rubles_text = amount_rubles.ToString() + "r";
                TransformPriceTextToColored(ref rubles_text);
                final_text += ((amount_dollars == 0 && amount_euros == 0) ? "\n" : "\n+ ") + rubles_text;
            }



            int amount_total_rubles = amount_rubles + amount_dollars * Globals.dollars_to_rubles + amount_euros * Globals.euros_to_rubles;
            if (amount_total_rubles > 0)
            {
                if (amount_dollars > 0 || amount_euros > 0)
                {
                    string total_rubles_text = amount_total_rubles.ToString() + "r";
                    TransformPriceTextToColored(ref total_rubles_text);
                    final_text += "\n‾‾‾‾‾‾‾‾‾‾‾‾‾‾‾‾‾‾‾\n" + "= " + total_rubles_text;
                }
                final_text += build_cost_footer;
            }

            // Flea prices move around, so make it obvious how much of the total depends on them
            if (flea_items > 0)
            {
                string flea_text = flea_rubles.ToString() + "r";
                TransformPriceTextToColored(ref flea_text);
                final_text += "\n" + ColorText("incl. " + flea_items + " flea: ", "d46a6a") + flea_text;
            }

            // Make it obvious what quick buy trades away
            if (barterItems.Count > 0)
            {
                final_text += "\n" + ColorText("Barter:", "6a9ad4");
                foreach (var kv in barterItems)
                    final_text += "\n" + ColorText(kv.Value + "x " + kv.Key.LocalizedShortName(), "6a9ad4");
            }

            // Missing parts that quick buy can't get, so the total isn't the full story
            if (Globals.itemsNotBuyableCount > 0)
                final_text += "\n" + ColorText("+ " + Globals.itemsNotBuyableCount + (Globals.itemsNotBuyableCount == 1 ? " part" : " parts") + " not buyable", "8a8a8a");

            var buildCostText = Globals.buildCostTextGO.GetComponent<TextMeshProUGUI>();
            buildCostText.text = final_text;
        }

        public static void ClearBuyAndDetachItems()
        {
            Globals.itemsToBuy.Clear();
            Globals.itemsToDetach.Clear();
            Globals.itemsNotBuyableCount = 0;

            if (Globals.detachButtonCanvasGroup != null)
                Globals.detachButtonCanvasGroup.alpha = 0.5f;
            
            if (Globals.quickbuyButtonCanvasGroup != null)
                Globals.quickbuyButtonCanvasGroup.alpha = 0.4f;
        }

        // Hover hint of the quick buy button (only visible while hovering), follows the assemble setting
        public static void UpdateQuickBuyLabel()
        {
            if (Globals.quickbuyLabel == null)
                return;

            Globals.quickbuyLabel.text = TraderModdingConfig.QuickBuyAlsoAssembles.Value
                ? "BUY + ASSEMBLE\n<size=75%>SHIFT + CLICK: ONLY BUY</size>"
                : "QUICK BUY ITEMS\n<size=75%>SHIFT + CLICK: ALSO ASSEMBLE</size>";
        }
    }
}
