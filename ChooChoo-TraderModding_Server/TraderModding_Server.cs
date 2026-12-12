using SPTarkov.Common.Models.Logging;
using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.DI;
using SPTarkov.Server.Core.Extensions;
using SPTarkov.Server.Core.Helpers.Items;
using SPTarkov.Server.Core.Helpers.Profile;
using SPTarkov.Server.Core.Helpers.Ragfair;
using SPTarkov.Server.Core.Helpers.Traders;
using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Models.Eft.Common;
using SPTarkov.Server.Core.Models.Eft.Common.Tables;
using SPTarkov.Server.Core.Models.Enums;
using SPTarkov.Server.Core.Models.Spt.Config;
using SPTarkov.Server.Core.Models.Spt.Tables;
using SPTarkov.Server.Core.Utils;
using SPTarkov.Server.Core.Services.Ragfair;
using SPTarkov.Server.Core.Models.Eft.Ragfair;
using SPTarkov.Server.Core.Models.Utils;
using System.Text.Json.Serialization;
using System.Text.Json;
using System.Reflection;
using SPTarkov.Server.Core.Helpers.Server;

namespace TraderModding;


class ModInfoData
{
    public string tpl { get; set; }
    public string cost { get; set; }
    public int tidx { get; set; }
    public string id { get; set; }
    public int lp { get; set; }
    public int lm { get; set; }
}

public record FleaOffersRequest : IRequestData
{
    [JsonPropertyName("tpls")]
    public List<string>? Tpls { get; set; }
}

class FleaOfferData
{
    public string tpl { get; set; } = "";
    public string id { get; set; } = "";
    public string cost { get; set; } = "";
    public int count { get; set; }
}

class FleaOffersResponse
{
    public List<FleaOfferData> offers { get; set; } = new();
}

class BarterReqData
{
    public string tpl { get; set; } = "";
    public int count { get; set; }
}

class BarterOfferData
{
    public string tpl { get; set; } = "";
    public int tidx { get; set; }
    public string id { get; set; } = "";
    public int lp { get; set; }
    public int lm { get; set; }
    public List<BarterReqData> req { get; set; } = new();
    // Dogtags / weapons etc. need picking the right item by hand: shown, but never quick bought
    public bool nq { get; set; }
}

class BarterResponse
{
    public List<string> traderIDs { get; set; } = new();
    public List<BarterOfferData> offers { get; set; } = new();
}

class TraderData
{
    public int dollar_to_ruble { get; set; } = 1;
    public int euro_to_ruble { get; set; } = 1;
    public List<string> traderIDs { get; set; } = new();
    public List<ModInfoData> modInfoData { get; set; } = new();

    // Lets the client know why things are missing (hardcore rules, bans, flea locked...)
    public bool flea_allowed { get; set; }
    public bool trading_banned { get; set; }
}

/// <summary>
/// Optional user/mods/ChooChoo-TraderModding/config.json. Not needed for normal play and never written by the mod.
/// Meant for hardcore / traders only playthroughs: create it once, forget about it.
/// </summary>
public class TraderModdingServerConfig
{
    /// <summary>false = the mod never touches the flea: no flea price tags, no flea quick buy, no matter the client settings</summary>
    public bool FleaEnabled { get; set; } = true;

    /// <summary>false = Fence's offers are ignored (price tags, trader only view, quick buy)</summary>
    public bool IncludeFence { get; set; } = true;

    /// <summary>Trader ids or nicknames (f.e. "Ragman") whose offers are ignored</summary>
    public List<string> ExcludedTraders { get; set; } = new();
}

[Injectable(TypePriority = Int32.MaxValue)]
public class TraderModding : IOnLoad
{
    public static ISptLogger<TraderModding> logger;
    public static TraderModdingServerConfig Config { get; private set; } = new();

    private readonly ModHelper modHelper;

    public TraderModding(ISptLogger<TraderModding> _logger, ModHelper modHelper)
    {
        logger = _logger;
        this.modHelper = modHelper;
    }

    public Task OnLoadAsync(CancellationToken cancellationToken)
    {
        try
        {
            string folder = modHelper.GetAbsolutePathToModFolder(Assembly.GetExecutingAssembly());
            string path = System.IO.Path.Combine(folder, "config.json");
            var options = new JsonSerializerOptions
            {
                WriteIndented = true,
                PropertyNameCaseInsensitive = true,
                ReadCommentHandling = JsonCommentHandling.Skip,
                AllowTrailingCommas = true
            };

            if (File.Exists(path))
            {
                Config = JsonSerializer.Deserialize<TraderModdingServerConfig>(File.ReadAllText(path), options) ?? new TraderModdingServerConfig();
            }

            if (!Config.FleaEnabled || !Config.IncludeFence || Config.ExcludedTraders.Count > 0)
                logger.Info($"[TraderModding] Rules: flea {(Config.FleaEnabled ? "on" : "OFF")}, fence {(Config.IncludeFence ? "on" : "OFF")}, excluded traders: {string.Join(", ", Config.ExcludedTraders)}");
        }
        catch (Exception e)
        {
            logger.Error($"[TraderModding] Could not load config.json, using defaults: {e.Message}");
            Config = new TraderModdingServerConfig();
        }

        return Task.CompletedTask;
    }
}


[Injectable]
public class TraderModdingRouter : StaticRouter
{

    private readonly TraderModdingCallback callback;

    public TraderModdingRouter(
        JsonUtil jsonUtil,
        TraderModdingCallback callback)
        : base(jsonUtil,
        [
            new RouteAction<EmptyRequestData>(
                "/choochoo-trader-modding/json",
                (url, info, sessionId, output, cancellationToken) =>
                    callback.GetTraderMods(sessionId, false)
            ),
            new RouteAction<EmptyRequestData>(
                "/choochoo-trader-modding/json-flea",
                (url, info, sessionId, output, cancellationToken) =>
                    callback.GetTraderMods(sessionId, true)
            ),
            // Fresh cheapest flea offers for a list of templates, used right before quick buying from the flea
            new RouteAction<FleaOffersRequest>(
                "/choochoo-trader-modding/flea-offers",
                (url, info, sessionId, output, cancellationToken) =>
                    callback.GetFleaOffers(sessionId, info)
            ),
            // Item barters, only asked for when the client's expert barter option is on
            new RouteAction<EmptyRequestData>(
                "/choochoo-trader-modding/barters",
                (url, info, sessionId, output, cancellationToken) =>
                    callback.GetBarters(sessionId)
            )
        ])
    {
        this.callback = callback;
    }
}

[Injectable]
public class TraderModdingCallback(
    GlobalTable globalTable,
    TradersTable tradersTable,
    TemplateTable templateTable,
    RagfairConfig ragfairConfig,
    ProfileHelper profileHelper,
    TraderAssortHelper traderAssortHelper,
    ItemHelper itemHelper,
    RagfairPriceService ragfairPriceService,
    RagfairServerHelper ragfairServerHelper,
    RagfairOfferService ragfairOfferService,
    TimeUtil timeUtil,
    JsonUtil jsonUtil)
{
    /// <summary>
    /// SPT's optional tiered flea (ragfair.json tieredFlea): items unlock by player level, per template or base class.
    /// SPT only flags the offers it hands out for flea searches, the raw offers and the buy path don't check it,
    /// so without this the mod showed and bought offers the player can't buy on the flea yet.
    /// </summary>
    private bool IsTieredFleaLocked(MongoId tpl, int playerLevel)
    {
        var tiered = ragfairConfig.TieredFlea;
        if (tiered == null || !tiered.Enabled) return false;

        if (tiered.UnlocksTpl != null && tiered.UnlocksTpl.TryGetValue(tpl, out int tplLevel))
            return playerLevel < tplLevel;

        if (tiered.UnlocksType == null) return false;
        int highest = 0;
        foreach (var (baseClass, level) in tiered.UnlocksType)
            if (level > highest && itemHelper.IsOfBaseclass(tpl, baseClass))
                highest = level;
        return playerLevel < highest;
    }

    private RagfairOffer? GetCheapestFleaOffer(MongoId tpl, MongoId sessionId, long now)
    {
        RagfairOffer? best = null;
        double bestRubles = double.MaxValue;

        IEnumerable<RagfairOffer>? offers;
        try { offers = ragfairOfferService.GetOffersOfType(tpl); }
        catch { return null; }
        if (offers == null) return null;

        foreach (var offer in offers)
        {
            if (!TryGetBuyableFleaCost(offer, sessionId, now, out MongoId offerTpl, out double rubles) || offerTpl != tpl) continue;
            if (rubles < bestRubles)
            {
                bestRubles = rubles;
                best = offer;
            }
        }

        return best;
    }

    /// <summary>
    /// Cheapest buyable offer per template, from one pass over all offers. Asking per template is slow on SPT before
    /// 4.1.6: its offers-by-template lookup scans every offer on the flea, and we'd ask for every mod in the game.
    /// </summary>
    private Dictionary<MongoId, RagfairOffer> GetCheapestFleaOffers(MongoId sessionId, long now)
    {
        var best = new Dictionary<MongoId, (RagfairOffer offer, double rubles)>();
        List<RagfairOffer> offers;
        try { offers = ragfairOfferService.GetOffers(); }
        catch { return new Dictionary<MongoId, RagfairOffer>(); }

        foreach (var offer in offers)
        {
            if (!TryGetBuyableFleaCost(offer, sessionId, now, out MongoId tpl, out double rubles)) continue;
            if (!best.TryGetValue(tpl, out var current) || rubles < current.rubles)
                best[tpl] = (offer, rubles);
        }

        return best.ToDictionary(kv => kv.Key, kv => kv.Value.offer);
    }

    /// <summary>A flea offer the player can buy a single piece of, for money only. Trader offers are handled by the trader path.</summary>
    private static bool TryGetBuyableFleaCost(RagfairOffer offer, MongoId sessionId, long now, out MongoId tpl, out double rubles)
    {
        tpl = default;
        rubles = double.MaxValue;
        if (offer.CreatedBy == OfferCreator.Trader) return false;
        if (offer.User?.Id == sessionId) return false;                                  // own offer
        if (offer.Locked == true) return false;
        if (offer.Quantity <= 0) return false;
        if (offer.EndTime.HasValue && offer.EndTime.Value <= now) return false;
        if (offer.SellInOnePiece == true && offer.Quantity > 1) return false;            // can't buy just one
        if (offer.Items == null || offer.Items.Count == 0) return false;

        var requirements = offer.Requirements?.ToList();
        if (requirements == null || requirements.Count != 1) return false;
        var requirement = requirements[0];
        if (!_money.ContainsKey(requirement.TemplateId) || requirement.Count is not > 0) return false;

        tpl = offer.Items[0].Template;
        // RequirementsCost is the rouble value, fall back to the raw count for roubles
        rubles = offer.RequirementsCost ?? (requirement.TemplateId == Money.ROUBLES ? requirement.Count.Value : double.MaxValue);
        return true;
    }

    private static string GetFleaCostString(RagfairOffer offer)
    {
        var requirement = offer.Requirements.First();
        // Leading 0 marks flea prices for the client
        return "0" + (int)Math.Ceiling(requirement.Count.GetValueOrDefault()) + _money[requirement.TemplateId];
    }

    private static bool HasBan(PmcData? pmcData, BanType type)
    {
        long nowSeconds = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        // Ban DateTime is when the ban ends, active only until then (same as SPT's PlayerIsFleaBanned and the client's ProfileBan.Expired)
        return pmcData?.Info?.Bans?.Any(b => b.BanType == type && b.DateTime > nowSeconds) == true;
    }

    /// <summary>Same rules as the client's RagFair status (enabled, level, ban) plus our own config switch</summary>
    private bool IsFleaUsable(PmcData? pmcData)
    {
        var ragfair = globalTable.Configuration.RagFair;
        return TraderModding.Config.FleaEnabled &&
               ragfair.Enabled &&
               pmcData?.Info?.Level != null && pmcData.Info.Level >= ragfair.MinUserLevel &&
               !HasBan(pmcData, BanType.RagFair);
    }

    private bool IsTraderExcludedByConfig(MongoId traderId, Trader trader)
    {
        var config = TraderModding.Config;
        if (!config.IncludeFence && traderId == Traders.FENCE) return true;
        if (config.ExcludedTraders.Count == 0) return false;

        string id = traderId.ToString();
        string? nickname = trader.Base?.Nickname;
        return config.ExcludedTraders.Any(x =>
            string.Equals(x, id, StringComparison.OrdinalIgnoreCase) ||
            (nickname != null && string.Equals(x, nickname, StringComparison.OrdinalIgnoreCase)));
    }

    public ValueTask<string> GetFleaOffers(MongoId sessionId, FleaOffersRequest request)
    {
        var result = new FleaOffersResponse();

        var pmcData = profileHelper.GetPmcProfile(sessionId);

        if (IsFleaUsable(pmcData) && request?.Tpls != null)
        {
            long now = timeUtil.GetTimeStamp();
            int playerLevel = pmcData!.Info!.Level!.Value;
            foreach (var tplString in request.Tpls.Distinct())
            {
                if (!MongoId.IsValidMongoId(tplString)) continue;
                if (IsTieredFleaLocked(new MongoId(tplString), playerLevel)) continue;
                var offer = GetCheapestFleaOffer(new MongoId(tplString), sessionId, now);
                if (offer == null) continue;

                result.offers.Add(new FleaOfferData
                {
                    tpl = tplString,
                    id = offer.Id,
                    cost = GetFleaCostString(offer),
                    count = offer.Quantity
                });
            }
        }

        return new ValueTask<string>(jsonUtil.Serialize(result) ?? "{\"offers\":[]}");
    }

    /// <summary>Real item (not a node) whose parent chain reaches the mod base class, without touching ItemHelper's cache</summary>
    private static bool IsModTemplate(TemplateItem titem, IReadOnlyDictionary<MongoId, TemplateItem> templates)
    {
        if (!string.Equals(titem.Type, "Item", StringComparison.OrdinalIgnoreCase)) return false;

        MongoId? parent = titem.Parent;
        for (int depth = 0; depth < 32 && parent.HasValue; depth++)
        {
            if (parent.Value == BaseClasses.MOD) return true;
            if (!templates.TryGetValue(parent.Value, out var parentItem)) return false;   // broken chain
            parent = parentItem.Parent;
        }
        return false;
    }

    private double GetBuyRestrictionBonus(PmcData pmcData)
    {
        // Buy restriction modifiers for the profiles game version
        if (pmcData.Info != null && pmcData.Info.GameVersion != null &&
            globalTable.Configuration.TradingSettings.BuyRestrictionMaxBonus.TryGetValue(pmcData.Info.GameVersion, out var buyMaxBonus))
            return buyMaxBonus.Multiplier;
        return 1.0;
    }

    private static bool IsInStock(Item item, double buyRestrictionMaxBonus, out int limitCurrent, out int limitMax)
    {
        limitCurrent = item.Upd?.BuyRestrictionCurrent.GetValueOrDefault(0) ?? 0;
        limitMax = (int)((item.Upd?.BuyRestrictionMax.GetValueOrDefault(0) ?? 0) * buyRestrictionMaxBonus);
        if (item.Upd == null) return false;

        bool buylimitReached = item.HasBuyRestrictions() && limitMax != 0 && limitCurrent >= limitMax;
        if (buylimitReached) return false;

        return (item.Upd.UnlimitedCount.HasValue && item.Upd.UnlimitedCount.Value) ||   // unlimited stock
               item.Upd.StackObjectsCount is > 0;                                       // OR limited stack, but still stock in trader
    }

    /// <summary>
    /// Assorts of every trader the player can buy from right now: no trading ban, not excluded by config.json,
    /// unlocked and not disabled (same as the client's TraderInfo.Available).
    /// Loyalty level and quest locked offers are stripped by GetAssort itself.
    /// </summary>
    private IEnumerable<(MongoId, TraderAssort)> GetAvailableTraderAssorts(MongoId sessionId, PmcData pmcData)
    {
        if (HasBan(pmcData, BanType.Trading)) yield break;

        foreach (var trader in tradersTable)
        {
            if (trader.Value.Assort == null) continue;
            if (IsTraderExcludedByConfig(trader.Key, trader.Value)) continue;

            // Custom traders added after profile creation may not be in TradersInfo at all
            if (pmcData.TradersInfo == null ||
                !pmcData.TradersInfo.TryGetValue(trader.Key, out var traderInfo) ||
                !traderInfo.Unlocked.GetValueOrDefault(false) ||
                traderInfo.Disabled.GetValueOrDefault(false)) continue;

            TraderAssort? traderAssort = null;
            try
            {
                traderAssort = traderAssortHelper.GetAssort(sessionId, trader.Key, false);
            }
            catch (Exception e)
            {
                TraderModding.logger.Warning($"Could not get assort for trader {trader.Key}, skipping: {e.Message}");
            }
            if (traderAssort?.Items == null || traderAssort.Items.Count == 0 || traderAssort.BarterScheme == null)
                continue;

            yield return (trader.Key, traderAssort);
        }
    }

    /// <summary>All item barters (anything that isn't a single money payment) for mods the player can buy right now</summary>
    public ValueTask<string> GetBarters(MongoId sessionId)
    {
        var result = new BarterResponse();
        var pmcData = profileHelper.GetPmcProfile(sessionId);
        if (pmcData == null)
            return new ValueTask<string>(jsonUtil.Serialize(result) ?? "{}");

        double buyRestrictionMaxBonus = GetBuyRestrictionBonus(pmcData);
        int traderIDX = -1;

        foreach (var (traderId, traderAssort) in GetAvailableTraderAssorts(sessionId, pmcData))
        {
            bool traderAdded = false;

            foreach (var item in traderAssort.Items)
            {
                // Root offers of mods only
                if (item.ParentId != "hideout" || !itemHelper.IsOfBaseclass(item.Template, BaseClasses.MOD)) continue;
                if (!traderAssort.BarterScheme.TryGetValue(item.Id, out var barters) || barters.Count == 0) continue;
                if (!IsInStock(item, buyRestrictionMaxBonus, out int limitCurrent, out int limitMax)) continue;

                foreach (var barter in barters)
                {
                    if (barter == null || barter.Count == 0) continue;
                    if (barter.Count == 1 && _money.ContainsKey(barter[0].Template)) continue;   // plain money offer, already in the normal data

                    if (!traderAdded)
                    {
                        result.traderIDs.Add(traderId);
                        traderIDX++;
                        traderAdded = true;
                    }

                    var offer = new BarterOfferData
                    {
                        tpl = item.Template,
                        tidx = traderIDX,
                        id = item.Id,
                        lp = limitCurrent,
                        lm = limitMax
                    };

                    foreach (var req in barter)
                    {
                        offer.req.Add(new BarterReqData { tpl = req.Template, count = (int)Math.Ceiling(req.Count.GetValueOrDefault()) });

                        // Dogtags (level / side) and weapons need picking the right item by hand
                        if (req.Level.GetValueOrDefault(0) > 0 || req.Side != null ||
                            itemHelper.IsOfBaseclass(req.Template, BaseClasses.WEAPON))
                            offer.nq = true;
                    }

                    result.offers.Add(offer);
                }
            }
        }

        return new ValueTask<string>(jsonUtil.Serialize(result) ?? "{}");
    }

    public ValueTask<string> GetTraderMods(MongoId sessionId, bool get_flea_items)
    {  
        TraderData allTraderData = new TraderData
        {
            dollar_to_ruble = 146,
            euro_to_ruble = 159
        };
        int traderIDX = -1;

        var pmcData = profileHelper.GetPmcProfile(sessionId);
        if (pmcData == null)
        {
            TraderModding.logger.Error("PMC profile not found, cannot get trader mods");
            return new ValueTask<string>("");
        }

        HashSet<MongoId> modAvailableFromTraders = new HashSet<MongoId>();

        double buyRestrictionMaxBonus = GetBuyRestrictionBonus(pmcData);

        // Flea: enabled in globals + our config, level reached, not banned
        bool fleaUnlocked = IsFleaUsable(pmcData);
        allTraderData.flea_allowed = fleaUnlocked;

        // Trading ban: no trader will sell anything (GetAvailableTraderAssorts returns nothing then)
        allTraderData.trading_banned = HasBan(pmcData, BanType.Trading);

        // Get trader data
        foreach (var (traderId, traderAssort) in GetAvailableTraderAssorts(sessionId, pmcData))
        {
            // Add to list of valid traders
            allTraderData.traderIDs.Add(traderId);
            traderIDX++;

            foreach (var item in traderAssort.Items)
            {
                // See if this item is a money trade to get conversion rates from
                if (itemHelper.IsOfBaseclass(item.Template, BaseClasses.MONEY) &&
                    traderAssort.BarterScheme.TryGetValue(item.Id, out var moneyBarters) &&
                    moneyBarters.Count > 0 && moneyBarters[0].Count > 0)
                {
                    var t = moneyBarters[0][0];
                    if (t.Count.HasValue && t.Template == Money.ROUBLES)
                    {
                        if (item.Template == Money.DOLLARS)
                            allTraderData.dollar_to_ruble = (int)Math.Ceiling(t.Count.Value);
                        else if (item.Template == Money.EUROS)
                            allTraderData.euro_to_ruble = (int)Math.Ceiling(t.Count.Value);
                    }
                }
                
                // Skip non mods
                if (!itemHelper.IsOfBaseclass(item.Template, BaseClasses.MOD)) continue;
                
                // Skip empty barter schemes
                if (!traderAssort.BarterScheme.TryGetValue(item.Id, out var barters) || barters.Count <= 0) continue;
                
                // Find a valid barter scheme that accepts only money (in case there are multiples).
                // Must be exactly one entry, otherwise it's a barter that happens to list money first.
                BarterScheme? barterSchemeForItem = null;
                foreach (var barter in barters)
                {
                    if (barter.Count == 1 && _money.ContainsKey(barter[0].Template))
                    {
                        barterSchemeForItem = barter[0];
                        break;
                    }
                }
                if (barterSchemeForItem == null || item.Upd == null) continue;
                
                
                if (IsInStock(item, buyRestrictionMaxBonus, out int buyrestrictionCurrent, out int buyRestrictionMaxWithBonus))
                {
                    ModInfoData mac = new ModInfoData()
                    {
                        tpl = item.Template,
                        cost = getCostString(barterSchemeForItem),
                        tidx = traderIDX,
                        id = item.Id,
                        lp = buyrestrictionCurrent,
                        lm = buyRestrictionMaxWithBonus
                    };
                    
                    allTraderData.modInfoData.Add(mac);
                    modAvailableFromTraders.Add(item.Template);
                }
            }
        }
        
        
        // Fetch items not available from traders from flea
        if (get_flea_items && fleaUnlocked){
            var priceRange = ragfairConfig.Dynamic.PriceRanges.Default;
            var templates = templateTable.Items;
            long now = timeUtil.GetTimeStamp();
            int playerLevel = pmcData.Info?.Level ?? 0;
            var cheapestOffers = GetCheapestFleaOffers(sessionId, now);

            foreach (var titem in templates.Values)
            {
                MongoId tplId = titem.Id;
                // If this is already in the trader list, dont add to flea list.
                // Walk the parents ourselves first: ItemHelper's base class cache logs a warning for every
                // broken template other mods register, which spammed the server console on every screen open.
                if (modAvailableFromTraders.Contains(tplId) ||
                    !IsModTemplate(titem, templates) ||
                    !itemHelper.IsOfBaseclass(tplId, BaseClasses.MOD) ||
                    !ragfairServerHelper.IsItemValidRagfairItem(new KeyValuePair<bool, TemplateItem?>(itemHelper.IsValidItem(tplId), titem)) ||
                    IsTieredFleaLocked(tplId, playerLevel))
                    continue;
                
                ModInfoData mac;

                // Prefer the real cheapest offer currently on the flea, that's what quick buy will purchase
                if (cheapestOffers.TryGetValue(tplId, out var offer))
                {
                    mac = new ModInfoData()
                    {
                        tpl = tplId,
                        cost = GetFleaCostString(offer),
                        tidx = -1,
                        id = offer.Id,
                        lp = -1,
                        lm = -1
                    };
                }
                else
                {
                    // Nothing listed right now, show an estimate (not quick buyable, id stays empty)
                    var price = ragfairPriceService.GetFleaPriceForItem(tplId);
                    price *= priceRange.Min;

                    mac = new ModInfoData()
                    {
                        tpl = tplId,
                        cost = "0" + ((int)Math.Ceiling(price)) + "r",
                        tidx = -1,
                        id = "",
                        lp = -1,
                        lm = -1
                    };
                }
                
                allTraderData.modInfoData.Add(mac);
            }
        }     
        
        var json = jsonUtil.Serialize(allTraderData);
        if (json is null)
        {
            TraderModding.logger.Error("Unable to serialize trader mods!");
            return new ValueTask<string>("");
        }
        
        return new ValueTask<string>(json);
    }
    
    private static readonly Dictionary<string, string> _money = new()
    {
        { Money.ROUBLES, "r" }, { Money.DOLLARS, "d" }, { Money.EUROS, "e" }
    };
    
    static string getCostString(BarterScheme barterOffer) {
        if (!_money.TryGetValue(barterOffer.Template, out var moneysuffix))
            return "";
    
        return ((int)Math.Ceiling(barterOffer.Count.GetValueOrDefault())) + moneysuffix;
    }
}





