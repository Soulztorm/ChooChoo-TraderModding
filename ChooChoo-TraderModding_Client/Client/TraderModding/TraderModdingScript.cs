using System.Collections.Generic;
using System.Linq;
using System;
using EFT;
using EFT.UI;
using EFT.InventoryLogic;
using UnityEngine;
using TMPro;
using EFT.Trading;
using Diz.LanguageExtensions;
using Diz.Utils;
using EFT.Communications;
using Il2CppInterop.Runtime.Attributes;
using SPTushonka.Reflection.Il2Cpp;
using TraderModding.Config;

namespace TraderModding
{
    public class TraderModdingScript : MonoBehaviour
    {
        public TraderModdingScript(System.IntPtr pointer) : base(pointer) { }

        public EditBuildScreen __instance;
        public IEftSession __session;

        // The real weapon the build gets assembled onto. Read live from the screen, since it changes when
        // the user picks a different body or opens a build for another weapon.
        public Item weaponBody => __instance != null ? __instance._itemBody : null;
        // Vanilla's "Build can't be assembled. No suitable weapon": no fitting weapon body anywhere
        public bool HasBuild => __instance != null && __instance.Item != null;

        // The weapon body already has exactly the parts of the build (vanilla's own check)
        public bool IsBuilt => __instance != null && weaponBody is Weapon body
            && __instance.Item is Weapon build
            && WeaponAssembler.CheckIfAlreadyBuilt(body, build);
        public bool HasWeaponBody
        {
            get
            {
                if (!HasBuild) return false;
                // Edit build from the stash: that gun is the body, the candidate list stays empty
                if (weaponBody != null) return true;
                var bodies = __instance._acceptableWeaponBodies;
                return bodies != null && bodies.Length > 0;
            }
        }

        TraderData traderData;

        static readonly Dictionary<char, MongoID> map_currency = new Dictionary<char, MongoID>()
        {
            { 'r', "5449016a4bdc2d6f028b456f" },
            { 'd', "5696686a4bdc2da3298b456a" },
            { 'e', "569668774bdc2da2298b4568" }
        };

        // Fallback dollar rate if the server sent none, normally the server's rate (same one the cost panel uses) is taken
        const int bsg_dollars_to_rubles = 132;

        public void ToggleTradersOnlyView(bool tradersOnly)
        {
            TraderModdingUtils.ClearBuyAndDetachItems();

            if (tradersOnly && Globals.checkbox_availableOnly_toggle != null && Globals.checkbox_availableOnly_toggle.isOn)
            {
                Globals.checkbox_availableOnly_toggle.SetIsOnWithoutNotify(false);
            }

            UpdateModView();
        }

        public void ToggleOnlyAvailableView(bool onlyAvailable)
        {
            TraderModdingUtils.ClearBuyAndDetachItems();

            if (onlyAvailable && Globals.checkbox_traderOnly_toggle != null && Globals.checkbox_traderOnly_toggle.isOn)
            {
                Globals.checkbox_traderOnly_toggle.SetIsOnWithoutNotify(false);
            }

            UpdateModView();
        }

        // Same rule the vanilla build screen uses: sitting directly in a grid of a container (stash, backpack, case...)
        [HideFromIl2Cpp]
        internal static bool IsLooseItem(Item item)
        {
            return item.CurrentAddress is GridItemAddress && item.Parent.Container.ParentItem.IsContainer;
        }

        bool IsItemUsable(Item itemToCheck, Item body)
        {
            if (itemToCheck == null)
                return false;

            // Locked items are skipped by the vanilla assembler, so don't claim they're usable
            if (itemToCheck.PinLockState == EItemPinLockState.Locked)
                return false;

            if (__instance.InventoryController.IsItemEquipped(itemToCheck))
                return false;

            if (body != null && itemToCheck.IsChildOf(body))
                return true;

            if (itemToCheck is Weapon)
                return false;

            return IsLooseItem(itemToCheck);
        }

        // --- Alt stat labels ---
        // Holding Alt swaps every price tag for one stat and sorts the open dropdown best first, Alt + wheel
        // switches the stat. Releasing Alt brings the prices back, the dropdown keeps the stat order until it closes,
        // so you can pick by stat and then check what the top parts cost.
        EStat lastStat = EStat.Recoil;
        bool lastStatInitialized = false;
        readonly List<(UnityEngine.UI.ScrollRect rect, float sensitivity)> blockedScrollRects = new List<(UnityEngine.UI.ScrollRect, float)>();

        void Update()
        {
            if (!Globals.isOnModdingScreen || __instance == null)
            {
                if (Globals.statLabel != null) EndStatLabels();
                return;
            }

            bool altHeld = TraderModdingConfig.StatLabelsOnAlt.Value && (Input.GetKey(KeyCode.LeftAlt) || Input.GetKey(KeyCode.RightAlt));

            if (altHeld && Globals.statLabel == null)
            {
                if (!lastStatInitialized) { lastStat = TraderModdingConfig.StatLabelDefault.Value; lastStatInitialized = true; }
                // Continue with the stat the open dropdown is already sorted by
                SetStat(Globals.dropdownSortStat ?? lastStat);
            }
            else if (!altHeld && Globals.statLabel != null)
            {
                EndStatLabels();
            }
            else if (altHeld)
            {
                // A dropdown opened while Alt was already held: don't let the wheel scroll it either
                if (blockedScrollRects.Count == 0) BlockDropdownScrolling();

                float wheel = Input.mouseScrollDelta.y;
                if (wheel != 0f)
                {
                    int count = Enum.GetValues(typeof(EStat)).Length;
                    SetStat((EStat)(((int)Globals.statLabel.Value + (wheel < 0f ? 1 : count - 1)) % count));
                }
            }

            // Entries of a dropdown opened while Alt is held come in one by one, sort once they're all there
            if (Globals.dropdownNeedsSort && Globals.dropdownSortStat != null)
            {
                Globals.dropdownNeedsSort = false;
                TraderModdingUtils.SortOpenDropdown(Globals.dropdownSortStat.Value);
                TraderModdingUtils.UpdateDropdownHint();
            }
        }

        [HideFromIl2Cpp]
        void SetStat(EStat stat)
        {
            Globals.statLabel = lastStat = stat;
            BlockDropdownScrolling();
            TraderModdingUtils.RefreshAllTags();

            if (Globals.openDropdown != null && Globals.openDropdown.Open)
            {
                Globals.dropdownSortStat = stat;
                TraderModdingUtils.SortOpenDropdown(stat);
            }
            TraderModdingUtils.UpdateDropdownHint();
        }

        void EndStatLabels()
        {
            Globals.statLabel = null;
            RestoreDropdownScrolling();
            if (Globals.isOnModdingScreen)
            {
                TraderModdingUtils.RefreshAllTags();
                TraderModdingUtils.UpdateDropdownHint();
            }
        }

        void BlockDropdownScrolling()
        {
            var menu = __instance != null ? __instance._menu : null;
            if (menu == null || !menu.Open)
                return;

            foreach (var rect in menu.GetComponentsInChildren<UnityEngine.UI.ScrollRect>(true))
            {
                if (blockedScrollRects.Any(b => b.rect == rect)) continue;
                blockedScrollRects.Add((rect, rect.scrollSensitivity));
                rect.scrollSensitivity = 0f;
            }
        }

        void RestoreDropdownScrolling()
        {
            foreach (var (rect, sensitivity) in blockedScrollRects)
                if (rect != null)
                    rect.scrollSensitivity = sensitivity;
            blockedScrollRects.Clear();
        }

        void OnDisable()
        {
            if (Globals.statLabel != null)
            {
                Globals.statLabel = null;
                RestoreDropdownScrolling();
            }
        }

        public void UpdateModView()
        {
            if (__instance == null || !Globals.isOnModdingScreen)
                return;

            // Can't get the checkbox for some reason
            if (Globals.checkbox_traderOnly_toggle == null || Globals.fakestash == null)
                return;

            // Prices change with every trader data refresh, the price order is rebuilt on each view update (cheap)
            if (TraderModdingConfig.SortMode.Value == ESortMode.Price)
                ModSorting.InvalidatePrices();

            // Get all usable mods on the player and not on any weapon
            Item[] playeritems_usable_mods = GetItems_Player(TraderModdingConfig.ShowAttachedItems.Value);
            HashSet<MongoID> allmods_player = new HashSet<MongoID>(playeritems_usable_mods.Select(mod => mod.TemplateId));

            // Remove all items from fake stash to rebuild
            Globals.fakestash.Grid.RemoveAll();

            // Show only trader items
            if (Globals.checkbox_traderOnly_toggle.isOn)
            {
                bool invert = TraderModdingConfig.InvertTraderSelection.Value;
                foreach (Item item in Globals.allmods)
                {
                    bool traderHasMod = (Globals.traderModInfo.TryGetValue(item.TemplateId, out var info) && !TraderModdingUtils.IsFleaCost(info.cost_string)) ||
                                        (TraderModdingConfig.ShowBarterOffers.Value && Globals.barterInfo.ContainsKey(item.TemplateId));
                    if (!(
                            (invert ? !traderHasMod : traderHasMod) ||
                            Globals.itemsOnGun.Contains(item.TemplateId) ||
                            allmods_player.Contains(item.TemplateId)))
                        continue;

                    Globals.fakestash.Grid.AddAnywhere(item, EErrorHandlingType.Throw);
                }
            }
            // Show only available items
            else if (Globals.checkbox_availableOnly_toggle != null && Globals.checkbox_availableOnly_toggle.isOn)
            {
                foreach (Item item in Globals.allmods)
                {
                    if (!allmods_player.Contains(item.TemplateId))
                        continue;

                    Globals.fakestash.Grid.AddAnywhere(item, EErrorHandlingType.Throw);
                }
            }
            // Show all items
            else
            {
                foreach (Item item in Globals.allmods)
                    Globals.fakestash.Grid.AddAnywhere(item, EErrorHandlingType.Throw);
            }

            EditBuildManipulation manip = new EditBuildManipulation(__instance.InventoryController, new CompoundItem[] { (CompoundItem)Globals.fakestashTraderController.RootItem }, playeritems_usable_mods, Globals.profile, __session.RagFair.Available);
            __instance.UpdateManipulation(manip);
            __instance.RefreshWeapon();
        }

        [HideFromIl2Cpp]
        static int CostToRubles(string cost, int amount, int dollarToRuble, int euroToRuble)
        {
            switch (cost[cost.Length - 1])
            {
                case 'd': return amount * (dollarToRuble > 0 ? dollarToRuble : bsg_dollars_to_rubles);
                case 'e': return amount * euroToRuble;
                default: return amount;
            }
        }

        public void GetTraderItems()
        {
            // Client side flea status covers: flea disabled in globals, level too low, flea ban.
            // Don't even ask the server for flea data if it's not usable.
            bool fleaUsableClient = __session?.RagFair == null || __session.RagFair.Available;

            // Get all mods available from traders
            traderData = TraderModdingUtils.GetData(TraderModdingConfig.ShowFleaPriceTags.Value && fleaUsableClient);
            Globals.traderModInfo.Clear();

            if (traderData == null || traderData.modInfoData == null || traderData.traderIDs == null)
            {
                ModLog.Error("[TraderModding] Got no trader data from the server, is the server mod installed?");
                traderData = new TraderData { dollar_to_ruble = 0, euro_to_ruble = 0, traderIDs = Array.Empty<string>(), modInfoData = Array.Empty<ModInfoData>() };
            }

            Globals.dollars_to_rubles = traderData.dollar_to_ruble;
            Globals.euros_to_rubles = traderData.euro_to_ruble;
            Globals.fleaAvailable = fleaUsableClient && traderData.flea_allowed != false;
            Globals.tradingBanned = traderData.trading_banned == true;

            foreach (ModInfoData mod in traderData.modInfoData)
            {
                if (mod.tpl.IsNullOrEmpty() || !TraderModdingUtils.TryParseCost(mod.cost, out int newCostAmount))
                    continue;

                ModInfo modData = new ModInfo
                {
                    trader_inventory_itemid = mod.id,
                    trader_id = mod.tidx < 0 || mod.tidx >= traderData.traderIDs.Length ? "" : traderData.traderIDs[mod.tidx],
                    cost_string = mod.cost,
                    limit_current = mod.lp,
                    limit_max = mod.lm
                };

                if (!Globals.traderModInfo.TryGetValue(mod.tpl, out ModInfo currentMod))
                {
                    Globals.traderModInfo.Add(mod.tpl, modData);
                    continue;
                }

                // Check for personal limit
                bool oldLimitReached = currentMod.limit_max != 0 && currentMod.limit_current >= currentMod.limit_max;
                if (oldLimitReached)
                {
                    bool newLimitReached = mod.lm != 0 && mod.lp >= mod.lm;
                    // The current entry reached the current personal limit, but the new one doesn't. Replace the available offer with the new one
                    if (!newLimitReached)
                    {
                        Globals.traderModInfo[mod.tpl] = modData;
                        continue;
                    }
                }

                if (!TraderModdingUtils.TryParseCost(currentMod.cost_string, out int existingCostAmount))
                    continue;

                // Keep the cheaper offer
                if (CostToRubles(mod.cost, newCostAmount, traderData.dollar_to_ruble, traderData.euro_to_ruble) <
                    CostToRubles(currentMod.cost_string, existingCostAmount, traderData.dollar_to_ruble, traderData.euro_to_ruble))
                    Globals.traderModInfo[mod.tpl] = modData;
            }

            GetBarterItems();
        }

        void GetBarterItems()
        {
            Globals.barterInfo.Clear();
            if (!TraderModdingConfig.ShowBarterOffers.Value)
                return;

            BarterResponse barters = TraderModdingUtils.GetBarters();
            if (barters?.offers == null || barters.traderIDs == null)
                return;

            foreach (BarterOfferData offer in barters.offers)
            {
                if (offer.tpl.IsNullOrEmpty() || offer.req == null || offer.tidx < 0 || offer.tidx >= barters.traderIDs.Length)
                    continue;

                BarterInfo info = new BarterInfo
                {
                    trader_id = barters.traderIDs[offer.tidx],
                    trader_inventory_itemid = offer.id,
                    limit_current = offer.lp,
                    limit_max = offer.lm,
                    noQuickBuy = offer.nq
                };
                foreach (BarterReqData req in offer.req)
                {
                    if (req.tpl.IsNullOrEmpty() || req.count <= 0) { info.noQuickBuy = true; continue; }
                    info.requirements.Add(new KeyValuePair<MongoID, int>(new MongoID(req.tpl), req.count));
                }

                if (!Globals.barterInfo.TryGetValue(offer.tpl, out var list))
                    Globals.barterInfo[offer.tpl] = list = new List<BarterInfo>();
                list.Add(info);
            }

            // Fewer items to hand over first, that's what ResolveOffer picks if the stash can pay it
            foreach (var list in Globals.barterInfo.Values)
                list.Sort((a, b) => a.requirements.Sum(r => r.Value).CompareTo(b.requirements.Sum(r => r.Value)));
        }

        [HideFromIl2Cpp]
        Item[] GetItems_Player(bool showAttachedItems)
        {
            var items = __instance.InventoryController.Inventory.GetPlayerItems(EPlayerItems.NonQuestItemsExceptHideoutStashes);
            if (showAttachedItems)
                return items.ToArray();

            Item body = weaponBody;
            return items.Where(item => IsItemUsable(item, body)).ToArray();
        }

        public void GetItemsInUse()
        {
            Item body = weaponBody;
            var allPlayerItems = __instance.InventoryController.Inventory.GetPlayerItems(EPlayerItems.NonQuestItemsExceptHideoutStashes).ToList();

            // Only mods matter here, no need to drag every bullet and bandage in the stash along
            Globals.looseParts.Clear();
            Globals.partsInUse.Clear();
            foreach (Item item in allPlayerItems)
            {
                if (!(item is Mod) || body != null && item.IsChildOf(body)) continue;
                (IsItemUsable(item, body) ? Globals.looseParts : Globals.partsInUse).Add(item);
            }

            // What the stash could pay barters with
            Globals.barterStock.Clear();
            if (TraderModdingConfig.ShowBarterOffers.Value)
            {
                foreach (Item item in GetBarterSourceItems())
                {
                    Globals.barterStock.TryGetValue(item.TemplateId, out int count);
                    Globals.barterStock[item.TemplateId] = count + item.StackObjectsCount;
                }
            }
        }

        // Items that may be handed over for a barter: loose in the stash (or a case in it), not locked,
        // never weapon parts or weapons (don't eat builds), nothing with stuff attached / inside,
        // no encoded items. Same idea as vanilla's requisite matching, just conservative.
        [HideFromIl2Cpp]
        IEnumerable<Item> GetBarterSourceItems()
        {
            foreach (Item item in __instance.InventoryController.Inventory.GetPlayerItems(EPlayerItems.Stash))
            {
                if (!(item.CurrentAddress is GridItemAddress)) continue;
                if (item.PinLockState == EItemPinLockState.Locked) continue;
                if (item is Mod || item is Weapon || item is IRecodableItem) continue;
                if (item is CompoundItem compound && (compound.GetAllItems().Any(child => child != compound) || compound.MissingVitalParts.Any()))
                    continue;
                yield return item;
            }
        }

        // Which slots of the build are covered by parts you have. Has to run per build change, so it's called right
        // before the slot views get (re)created.
        public void UpdateBuildParts()
        {
            Globals.buildParts = CountParts(null);
            Globals.dropdownParts = null;
        }

        [HideFromIl2Cpp]
        internal BuildParts CountParts(Item without)
        {
            return __instance == null ? null : new BuildParts(__instance.Item, weaponBody, Globals.looseParts, Globals.partsInUse, without);
        }

        public void GetItemsOnGun()
        {
            // No body selected yet (f.e. opening a preset you don't own the weapon for), nothing on the gun then
            Item body = weaponBody;
            if (body == null) { Globals.itemsOnGun = new HashSet<MongoID>(); return; }

            // Get all mods that are already on the gun we are modding
            Globals.itemsOnGun = new HashSet<MongoID>(body.GetAllItems().OfType<Mod>().Select(mod => mod.TemplateId));
        }

        public void UpdateBuildCostPanel()
        {
            if (Globals.buildCostPanelGO != null)
            {
                Globals.buildCostPanelGO.SetActive(TraderModdingConfig.ShowBuildCost.Value);
            }

            // Rows are rebuilt with the current font size
            TraderModdingUtils.UpdateBuildCost();
        }

        public void RefreshEverything(bool getTraderData = true)
        {
            GetItemsOnGun();

            if (getTraderData || traderData == null)
            {
                // Get the trader items
                GetTraderItems();
            }

            // Get items in use
            GetItemsInUse();

            UpdateModView();

            UpdateBuildCostPanel();
        }

        public async void TryToBuyItems()
        {
            // Default: buy, then assemble in one go. Shift + click flips it (only buy, or buy + assemble if the option is off)
            bool shift = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
            if (TraderModdingConfig.QuickBuyAlsoAssembles.Value != shift)
            {
                TryToBuyAndAssemble();
                return;
            }

            await BuyItemsAsync();
        }

        // Quick buy, then hand over to the vanilla assemble logic (which shows its missing parts window if anything is still missing)
        public async void TryToBuyAndAssemble()
        {
            if (Globals.buyInProgress || Globals.detachInProgress || __instance == null)
                return;

            bool everythingBought = await BuyItemsAsync();

            if (!Globals.isOnModdingScreen || __instance == null)
                return;

            if (!everythingBought)
                NotificationManager.DisplayWarningNotification("Not everything could be bought, check the missing parts.", ENotificationDurationType.Long);

            // Nothing to put the parts on, the parts are in the stash now
            if (!HasWeaponBody)
            {
                if (everythingBought)
                    NotificationManager.DisplayMessageNotification("Parts bought. No fitting weapon to assemble them on.", ENotificationDurationType.Default);
                return;
            }

            __instance.TryToAssembleBuild();
        }

        bool IsTraderAvailable(string traderId)
        {
            // Same check the game uses (unlocked, not disabled, not banned). Unknown trader -> let the server decide.
            if (Globals.profile?.TradersInfo == null)
                return true;
            return !Globals.profile.TradersInfo.TryGetValue(traderId, out var info) || info.Available;
        }

        /// <summary>Buys everything in itemsToBuy. Returns true if nothing was skipped or failed.</summary>
        [HideFromIl2Cpp]
        public async System.Threading.Tasks.Task<bool> BuyItemsAsync()
        {
            if (Globals.buyInProgress || Globals.detachInProgress)
                return false;
            if (Globals.itemsToBuy.Count == 0)
                return true;

            bool everythingBought = true;
            Globals.buyInProgress = true;
            try
            {
                ITradingSession traderInteractions = __session;

                // Snapshot, the list gets rebuilt whenever slot views get recreated, which can happen while we await
                List<MongoID> toBuy = Globals.itemsToBuy.ToList();

                // Decide the offer for every part up front, same rules as the tags and the cost panel
                Dictionary<MongoID, ResolvedOffer> offers = new Dictionary<MongoID, ResolvedOffer>();
                foreach (var tpl in toBuy)
                    if (!offers.ContainsKey(tpl))
                        offers[tpl] = TraderModdingUtils.ResolveOffer(tpl);

                if (Globals.tradingBanned && offers.Values.Any(o => o.kind == EOfferKind.Trader || o.kind == EOfferKind.Barter))
                {
                    NotificationManager.DisplayWarningNotification("You are banned from trading, can not buy from traders.", ENotificationDurationType.Long);
                    everythingBought = false;
                }

                // Flea offers come and go, so get fresh cheapest offers for everything we want from the flea in one go
                Dictionary<string, FleaOfferData> fleaOffers = new Dictionary<string, FleaOfferData>();
                List<string> fleaTpls = offers
                    .Where(kv => kv.Value.kind == EOfferKind.Flea && kv.Value.quickBuyable)
                    .Select(kv => kv.Key.ToString())
                    .ToList();
                if (fleaTpls.Count > 0)
                    fleaOffers = await TraderModdingUtils.GetFleaOffersAsync(fleaTpls);

                // Barter items already handed over in this run (item id -> count), the inventory may not be updated yet
                Dictionary<string, int> barterUsed = new Dictionary<string, int>();

                foreach (var itemToBuyMongoID in toBuy)
                {
                    ResolvedOffer offer = offers[itemToBuyMongoID];
                    if (!offer.quickBuyable)
                    {
                        everythingBought = false;
                        continue;
                    }

                    if (offer.kind == EOfferKind.Flea)
                    {
                        everythingBought &= await TryToBuyFromFlea(itemToBuyMongoID, fleaOffers);
                        continue;
                    }

                    if (offer.kind == EOfferKind.Barter)
                    {
                        if (!Globals.tradingBanned)
                            everythingBought &= await TryToBuyWithBarter(itemToBuyMongoID, offer.barter, barterUsed, traderInteractions);
                        continue;
                    }

                    ModInfo modInfo = offer.money;

                    if (Globals.tradingBanned)
                        continue;

                    if (!IsTraderAvailable(modInfo.trader_id))
                    {
                        NotificationManager.DisplayWarningNotification("Trader not available for: " + itemToBuyMongoID.LocalizedShortName(), ENotificationDurationType.Long);
                        everythingBought = false;
                        continue;
                    }

                    // Check if limit reached
                    if (modInfo.limit_max > 0 && modInfo.limit_current >= modInfo.limit_max)
                    {
                        NotificationManager.DisplayWarningNotification(
                            itemToBuyMongoID.LocalizedShortName() + " limit reached (" + modInfo.limit_current + "/" + modInfo.limit_max + ")",
                            ENotificationDurationType.Long);
                        everythingBought = false;
                        continue;
                    }

                    // Get the cost of the item from the cost string
                    if (!TraderModdingUtils.TryParseCost(modInfo.cost_string, out int cost_amount) ||
                        !map_currency.TryGetValue(modInfo.cost_string[modInfo.cost_string.Length - 1], out MongoID currencyTpl))
                    {
                        everythingBought = false;
                        continue;
                    }

                    // Get the money to pay with
                    var money_stacks = __instance.InventoryController.Inventory.GetAllItemByTemplate(currencyTpl).ToList();
                    // If there is no stack of that currency, or not enough, you broke :)
                    if (money_stacks.Count == 0 || money_stacks.Sum(item => item.StackObjectsCount) < cost_amount)
                    {
                        NotificationManager.DisplayWarningNotification("Not enough money for: " + itemToBuyMongoID.LocalizedShortName(), ENotificationDurationType.Long);
                        everythingBought = false;
                        continue;
                    }

                    // Reference the money stacks (The backend seems to look for other stacks, so the first index is enough)
                    TradingItemReference[] refs = { new TradingItemReference { Item = money_stacks[0], Count = cost_amount } };

                    // Purchase from the selected trader with inventory item id, and the money references
                    var buyItemTask = traderInteractions.ConfirmPurchase(modInfo.trader_id, modInfo.trader_inventory_itemid, 1, 0, refs);
                    if ((await buyItemTask.AsManaged()).Succeed)
                    {
                        // Count up the purchased limit, because server refresh comes later, track this offline to prevent purchasing multiple items if the stock limit is reached
                        modInfo.limit_current++;
                        string costText = modInfo.cost_string;
                        TraderModdingUtils.TransformPriceTextToColored(ref costText);
                        NotificationManager.DisplayMessageNotification("Bought " + itemToBuyMongoID.LocalizedShortName() + " for " + costText, ENotificationDurationType.Long);
                    }
                    else
                    {
                        NotificationManager.DisplayWarningNotification("Buying " + itemToBuyMongoID.LocalizedShortName() + " failed!", ENotificationDurationType.Long);
                        everythingBought = false;
                    }
                }
            }
            catch (Exception e)
            {
                ModLog.Error("[TraderModding] Quick buy failed: " + e);
                everythingBought = false;
            }
            finally
            {
                Globals.buyInProgress = false;
            }

            TraderModdingUtils.ClearBuyAndDetachItems();

            // Screen got closed while we were waiting on the backend, nothing to refresh
            if (!Globals.isOnModdingScreen)
                return everythingBought;

            // Rebuilds vanilla's player item list, so Assemble sees the freshly bought parts
            __instance.CreateBuildManipulation();

            RefreshEverything(true);
            return everythingBought;
        }

        // Money references covering the cost, spread over as many stacks as needed
        [HideFromIl2Cpp]
        List<ItemReference> GetMoneyReferences(MongoID currencyTpl, int cost)
        {
            List<ItemReference> refs = new List<ItemReference>();
            int remaining = cost;
            foreach (Item stack in __instance.InventoryController.Inventory.GetAllItemByTemplate(currencyTpl))
            {
                if (remaining <= 0) break;
                int take = Math.Min(stack.StackObjectsCount, remaining);
                if (take <= 0) continue;
                refs.Add(new ItemReference { Id = stack.Id.ToString(), TemplateId = currencyTpl.ToString(), ExistingCount = take, RequiredCount = take });
                remaining -= take;
            }
            return remaining > 0 ? null : refs;
        }

        [HideFromIl2Cpp]
        async System.Threading.Tasks.Task<bool> TryToBuyWithBarter(MongoID tpl, BarterInfo barter, Dictionary<string, int> barterUsed, ITradingSession traderInteractions)
        {
            string itemName = tpl.LocalizedShortName();

            if (!IsTraderAvailable(barter.trader_id))
            {
                NotificationManager.DisplayWarningNotification("Trader not available for: " + itemName, ENotificationDurationType.Long);
                return false;
            }
            if (barter.LimitReached)
            {
                NotificationManager.DisplayWarningNotification(itemName + " limit reached (" + barter.limit_current + "/" + barter.limit_max + ")", ENotificationDurationType.Long);
                return false;
            }

            // Pick the actual items to hand over, from the live stash
            List<Item> sources = GetBarterSourceItems().ToList();
            List<TradingItemReference> refs = new List<TradingItemReference>();
            Dictionary<string, int> pickedNow = new Dictionary<string, int>();

            foreach (var req in barter.requirements)
            {
                int remaining = req.Value;
                foreach (Item source in sources)
                {
                    if (remaining <= 0) break;
                    if (source.TemplateId != req.Key) continue;

                    string id = source.Id.ToString();
                    barterUsed.TryGetValue(id, out int usedBefore);
                    pickedNow.TryGetValue(id, out int pickedBefore);
                    int left = source.StackObjectsCount - usedBefore - pickedBefore;
                    if (left <= 0) continue;

                    int take = Math.Min(left, remaining);
                    refs.Add(new TradingItemReference { Item = source, Count = take });
                    pickedNow[id] = pickedBefore + take;
                    remaining -= take;
                }

                if (remaining > 0)
                {
                    NotificationManager.DisplayWarningNotification("Not enough " + req.Key.LocalizedShortName() + " for the " + itemName + " barter", ENotificationDurationType.Long);
                    return false;
                }
            }

            var buyItemTask = traderInteractions.ConfirmPurchase(barter.trader_id, barter.trader_inventory_itemid, 1, 0, refs.ToArray());
            if ((await buyItemTask.AsManaged()).Succeed)
            {
                barter.limit_current++;
                foreach (var kv in pickedNow)
                {
                    barterUsed.TryGetValue(kv.Key, out int used);
                    barterUsed[kv.Key] = used + kv.Value;
                }
                // Keep the stock in sync so the next part doesn't count on items we just traded away
                foreach (var req in barter.requirements)
                    if (Globals.barterStock.TryGetValue(req.Key, out int have))
                        Globals.barterStock[req.Key] = have - req.Value;

                string paid = string.Join(", ", barter.requirements.Select(r => r.Value + "x " + r.Key.LocalizedShortName()));
                NotificationManager.DisplayMessageNotification("Bartered " + itemName + " for " + paid, ENotificationDurationType.Long);
                return true;
            }

            NotificationManager.DisplayWarningNotification("Bartering " + itemName + " failed!", ENotificationDurationType.Long);
            return false;
        }

        [HideFromIl2Cpp]
        async System.Threading.Tasks.Task<bool> TryToBuyFromFlea(MongoID tpl, Dictionary<string, FleaOfferData> fleaOffers)
        {
            string tplString = tpl.ToString();
            string itemName = tpl.LocalizedShortName();

            // Same part twice and the offer ran dry -> ask for the next cheapest one
            if (fleaOffers.TryGetValue(tplString, out var offer) && offer.count <= 0)
            {
                var refreshed = await TraderModdingUtils.GetFleaOffersAsync(new List<string> { tplString });
                fleaOffers.Remove(tplString);
                if (refreshed.TryGetValue(tplString, out var newOffer))
                    fleaOffers[tplString] = newOffer;
            }

            if (!fleaOffers.TryGetValue(tplString, out offer) || offer.id.IsNullOrEmpty())
            {
                NotificationManager.DisplayWarningNotification("No flea offer found for: " + itemName, ENotificationDurationType.Long);
                return false;
            }

            if (!TraderModdingUtils.TryParseCost(offer.cost, out int cost) ||
                !map_currency.TryGetValue(offer.cost[offer.cost.Length - 1], out MongoID currencyTpl))
                return false;

            List<ItemReference> moneyRefs = GetMoneyReferences(currencyTpl, cost);
            if (moneyRefs == null)
            {
                NotificationManager.DisplayWarningNotification("Not enough money for: " + itemName + " (flea)", ENotificationDurationType.Long);
                return false;
            }

            CommoditiesToPurchase commodities = new CommoditiesToPurchase();
            // The purchase only sends the offer id, the count and the money references, so a bare offer is enough
            EFT.UI.Ragfair.Offer fleaOffer = new EFT.UI.Ragfair.Offer { Id = offer.id, Quantity = 1, Requirements = Array.Empty<IExchangeRequirement>() };
            commodities.Add(new CommodityToPurchase(fleaOffer.Cast<IExchangeable>(), 1, moneyRefs.ToIl2CppList()));

            Comfort.Common.IResult purchaseResult = await __session.RagfairPurchaseOffers(commodities).AsManaged();

            string costText = offer.cost.Substring(1);
            TraderModdingUtils.TransformPriceTextToColored(ref costText);

            if (purchaseResult != null && purchaseResult.Succeed)
            {
                offer.count--;
                NotificationManager.DisplayMessageNotification("Bought " + itemName + " from flea for " + costText, ENotificationDurationType.Long);
                return true;
            }
            else
            {
                // Probably sold out in the meantime, next duplicate will refetch
                offer.count = 0;
                NotificationManager.DisplayWarningNotification("Buying " + itemName + " from flea failed! " + purchaseResult?.Error, ENotificationDurationType.Long);
                return false;
            }
        }

        // Everything of that kind that sits on something, best one to take first:
        // attached to anything that is not a gun (mounts etc.), then on a gun in the stash, then equipped
        [HideFromIl2Cpp]
        List<PlannedDetach> FindSources(MongoID tplID)
        {
            InventoryController inventoryController = __instance.InventoryController;
            List<PlannedDetach> sources = new List<PlannedDetach>();
            foreach (var item in Globals.partsInUse)
            {
                if (item.TemplateId != tplID || item.CurrentAddress == null)
                    continue;
                // On something loose that goes onto the gun, so it comes along anyway
                if (Globals.buildParts != null && Globals.buildParts.IsTaken(item))
                    continue;

                // Go through the parent hierarchy to find out if it is equipped, attached to weapons, or to something else.
                // Equipped is checked on every parent, so mods on an equipped helmet count as equipped too.
                bool equipped = inventoryController.IsItemEquipped(item);
                Item parentWeapon = null;
                foreach (var parent in item.GetAllParentItems(true))
                {
                    if (parentWeapon == null && parent is Weapon)
                        parentWeapon = parent;
                    if (!equipped && inventoryController.IsItemEquipped(parent))
                        equipped = true;
                }

                sources.Add(new PlannedDetach
                {
                    item = item,
                    equipped = equipped,
                    weaponName = parentWeapon != null ? parentWeapon.ShortName.Localized() : ""
                });
            }
            return sources.OrderBy(source => source.equipped ? 2 : source.weaponName != "" ? 1 : 0).ToList();
        }

        // Picks what to rip off for every part in itemsToDetach
        [HideFromIl2Cpp]
        List<PlannedDetach> PlanDetach()
        {
            List<PlannedDetach> plan = new List<PlannedDetach>();

            // The same template can be in the list multiple times (same mod in 2 slots), so remember what's already taken
            HashSet<MongoID> taken = new HashSet<MongoID>();

            foreach (MongoID tplID in Globals.itemsToDetach.ToList())
            {
                List<PlannedDetach> sources = FindSources(tplID);
                PlannedDetach best = sources.FirstOrDefault(source => !taken.Contains(source.item.Id));
                if (best == null)
                {
                    NotificationManager.DisplayWarningNotification("Could not find any appropriate item to detach!");
                    continue;
                }

                taken.Add(best.item.Id);
                PlannedDetach planned = new PlannedDetach();
                planned.TakeFrom(best);
                planned.sources = sources.Where(source => !source.equipped || TraderModdingConfig.DetachEquippedItems.Value).ToList();
                plan.Add(planned);
            }
            return plan;
        }

        public async void TryToDetachInUseItems()
        {
            // Nothing to detach.
            if (Globals.itemsToDetach.Count == 0 || Globals.detachInProgress || Globals.buyInProgress)
                return;

            Globals.detachInProgress = true;
            try
            {
                InventoryController inventoryController = __instance.InventoryController;
                List<PlannedDetach> plan = PlanDetach();

                List<PlannedDetach> skippedEquipped = new List<PlannedDetach>();
                if (!TraderModdingConfig.DetachEquippedItems.Value)
                {
                    skippedEquipped = plan.Where(planned => planned.equipped).ToList();
                    plan.RemoveAll(planned => planned.equipped);
                }

                if (plan.Count > 0 && TraderModdingConfig.AskBeforeDetaching.Value)
                {
                    // The window lists the skipped ones too. Nothing changed if the answer is no.
                    if (!await DetachWindow.Ask(plan, skippedEquipped) || !Globals.isOnModdingScreen)
                        return;
                    plan.RemoveAll(planned => !planned.wanted);
                    if (plan.Count == 0)
                        return;
                }
                else
                {
                    foreach (PlannedDetach skipped in skippedEquipped)
                        NotificationManager.DisplayWarningNotification("Did not detach " + skipped.item.ShortName.Localized() + ", because it is equipped!");
                    if (plan.Count == 0)
                        return;
                }

                foreach (PlannedDetach planned in plan)
                {
                    Item item = planned.item;
                    if (item.CurrentAddress == null)
                        continue;

                    string moveItemName = item.ShortName.Localized();
                    string parentName = item.Parent.Container.ParentItem.ShortName.Localized();

                    // Try to move the item to stash
                    bool moveSuccess = false;
                    OperationResult<IItemOperationResult> moveOperationSimulation = ItemManipulator.QuickFindAppropriatePlace(item, inventoryController, ((CompoundItem)inventoryController.Inventory.Stash).AsIl2CppEnumerable(), ItemManipulator.EMoveItemOrder.TryTransfer, true);
                    if (moveOperationSimulation.Succeeded)
                    {
                        var moveItemTask = inventoryController.TryRunNetworkTransaction(moveOperationSimulation, null);
                        moveSuccess = (await moveItemTask.AsManaged()).Succeed;
                    }

                    // Modify the parent string to indicate if the toplevel parent was a weapon
                    if (!planned.weaponName.IsNullOrEmpty() && parentName != planned.weaponName)
                        parentName += " (" + planned.weaponName + ")";

                    string detachText = TraderModdingUtils.ColorText(moveItemName, "c4bc89") + " from " +
                                        TraderModdingUtils.ColorText(parentName, "c4bc89");
                    if (moveSuccess)
                        NotificationManager.DisplayMessageNotification("Detached " + detachText);
                    else
                        NotificationManager.DisplayWarningNotification("Detaching of " + detachText + " failed!");
                }
            }
            catch (Exception e)
            {
                ModLog.Error("[TraderModding] Detaching failed: " + e);
            }
            finally
            {
                Globals.detachInProgress = false;
            }

            TraderModdingUtils.ClearBuyAndDetachItems();

            if (!Globals.isOnModdingScreen)
                return;

            // Don't know why I can't make the Assemble button see the changes in inventory without doing this...
            __instance.CreateBuildManipulation();

            // Overwrite the above manipulation with our own again, and update item states, at least dont get trader data again
            RefreshEverything(false);
        }
    }
}
