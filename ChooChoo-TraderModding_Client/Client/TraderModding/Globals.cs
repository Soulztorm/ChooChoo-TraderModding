using System;
using EFT;
using EFT.InventoryLogic;
using EFT.UI;
using EFT.UI.DragAndDrop;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace TraderModding
{
    internal class ModInfoData
    {
        public string tpl;
        public string cost;
        public int tidx;
        public string id;
        public int lp;
        public int lm;
    }
    internal class TraderData
    {
        public int dollar_to_ruble;
        public int euro_to_ruble;
        public string[] traderIDs;
        public ModInfoData[] modInfoData;

        // Older server versions don't send these, null = allowed
        public bool? flea_allowed;
        public bool? trading_banned;
    }
    internal class FleaOfferData
    {
        public string tpl;
        public string id;
        public string cost;
        public int count;
    }
    internal class FleaOffersResponse
    {
        public FleaOfferData[] offers;
    }
    internal class BarterReqData
    {
        public string tpl;
        public int count;
    }
    internal class BarterOfferData
    {
        public string tpl;
        public int tidx;
        public string id;
        public int lp;
        public int lm;
        public BarterReqData[] req;
        public bool nq;
    }
    internal class BarterResponse
    {
        public string[] traderIDs;
        public BarterOfferData[] offers;
    }
    internal class BarterInfo
    {
        public string trader_id;
        public string trader_inventory_itemid;
        public int limit_current;
        public int limit_max;
        public List<KeyValuePair<MongoID, int>> requirements = new List<KeyValuePair<MongoID, int>>();
        // Dogtags, weapons... needs picking the right item by hand
        public bool noQuickBuy;

        public bool LimitReached => limit_max > 0 && limit_current >= limit_max;
    }

    internal enum EOfferKind { None, Trader, Flea, Barter }

    // What the mod would actually do for a part: which offer it shows and whether quick buy may use it
    internal struct ResolvedOffer
    {
        public EOfferKind kind;
        public ModInfo money;
        public BarterInfo barter;
        public bool quickBuyable;
        public bool affordable;
    }

    internal class ModInfo
    {
        public bool IsFlea => string.IsNullOrEmpty(trader_id);

        // Trader offers always, flea offers if enabled and usable. The trader only checkbox just filters the
        // dropdown lists: flea parts already picked for the build stay tagged and buyable (mix and match).
        public bool IsQuickBuyable => !IsFlea || (Config.TraderModdingConfig.QuickBuyFleaItems.Value && Globals.fleaAvailable);

        public string trader_inventory_itemid;
        public string trader_id;
        public string cost_string;
        public int limit_current;
        public int limit_max;
    }
    internal static class Globals
    {
        public static bool isOnModdingScreen = false;

        // Flea usable right now (client ragfair status + server rules). Refreshed with the trader data.
        public static bool fleaAvailable = false;
        public static bool tradingBanned = false;
        public static bool onlyAvailableWasOn = false;

        // Item barters (expert option): all barter offers per part, and what the stash has to pay with
        public static Dictionary<MongoID, List<BarterInfo>> barterInfo = new Dictionary<MongoID, List<BarterInfo>>();
        public static Dictionary<MongoID, int> barterStock = new Dictionary<MongoID, int>();

        // Parts of the current build that need buying but can't be quick bought (for the cost panel)
        public static List<MongoID> itemsNotBuyable = new List<MongoID>();

        // The main script
        public static TraderModdingScript script = null;
        
        // Profile
        public static Profile profile = null;

        // Trader data
        public static Dictionary<MongoID, ModInfo> traderModInfo = new Dictionary<MongoID, ModInfo>();
        public static int dollars_to_rubles = 0;
        public static int euros_to_rubles = 0;

        // Items in use etc.
        // All mods that exist, in the order picked by the sort mode (see ModSorting)
        public static Item[] allmods => ModSorting.Get(Config.TraderModdingConfig.SortMode.Value);
        // Your parts that can go onto the gun right away (without the ones on it), and the ones attached to something
        public static List<Item> looseParts = new List<Item>();
        public static List<Item> partsInUse = new List<Item>();
        public static HashSet<MongoID> itemsOnGun = new HashSet<MongoID>();

        // Which slots of the build are covered by them
        public static BuildParts buildParts = null;
        // Same without the part in the slot of the open dropdown, that one gets free when another one is picked
        public static BuildParts dropdownParts = null;

        public static List<MongoID> itemsToBuy = new List<MongoID>();
        public static List<MongoID> itemsToDetach = new List<MongoID>();

        // Guards against double clicks while a buy / detach is still awaiting the backend
        public static bool buyInProgress = false;
        public static bool detachInProgress = false;
        
        // Fake stash for the available items when modding
        public static Stash fakestash = null;
        public static ItemController fakestashTraderController = null;

        // Gameobjects
        public static Toggle checkbox_availableOnly_toggle = null;
        public static Toggle checkbox_traderOnly_toggle = null;
        public static LocalizedText checkbox_traderOnly_text = null;
       
        public static Dictionary<ModdingSelectableItemView, List<GameObject>> addedPriceTags = new Dictionary<ModdingSelectableItemView, List<GameObject>>();

        public static List<GameObject> itemsInUseOverlays = new List<GameObject>();

        // Every item view that got a price tag (dropdown entries and slot views), so the Alt stat labels can redo them
        public static Dictionary<ModdingSelectableItemView, (Item item, bool isDropdownEntry)> taggedViews = new Dictionary<ModdingSelectableItemView, (Item, bool)>();
        // Vanilla "not in stash" / "from merchants" icons we hid under a tag, so a tag redo can bring them back
        public static Dictionary<ModdingSelectableItemView, (bool notAvailable, bool fromMerchants)> hiddenVanillaIcons = new Dictionary<ModdingSelectableItemView, (bool, bool)>();
        // Stat shown instead of the price while Alt is held, null = prices
        public static EStat? statLabel = null;

        // Open dropdown: Alt sorts it by a stat, the order stays until it closes
        public static EFT.UI.WeaponModding.DropDownMenu openDropdown = null;
        public static EStat? dropdownSortStat = null;
        public static bool dropdownNeedsSort = false;
        public static TMPro.TextMeshProUGUI dropdownHint = null;

        public static GameObject buildCostPanelGO = null;
        // Container of the build cost rows (see TraderModdingUtils.UpdateBuildCost) and the font of the screen's buttons
        public static GameObject buildCostTextGO = null;
        public static TMPro.TMP_FontAsset buildCostFont = null;
        public static Material buildCostFontMaterial = null;

        public static CanvasGroup detachButtonCanvasGroup = null;
        public static Image detachButtonIcon = null;
        // What the game's own buttons have
        public static Color vanillaIconColor = Color.white, vanillaButtonColor = Color.white;
        public static CanvasGroup quickbuyButtonCanvasGroup = null;
        public static Image quickbuyButtonIcon = null, quickbuyButtonBackground = null;
        public static TMPro.TextMeshProUGUI quickbuyLabel = null;
        public static bool quickbuyHovered = false;
    }
}