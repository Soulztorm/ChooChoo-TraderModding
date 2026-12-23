using BepInEx.Configuration;
using System;
using UnityEngine;

namespace TraderModding.Config
{
    internal static class TraderModdingConfig
    {
        private const string GeneralSectionTitle = "1. General";
        public static ConfigEntry<bool> DefaultToTraderOnly;
        public static ConfigEntry<bool> ColorBorders;
        public static ConfigEntry<bool> ShowAttachedItems;
        public static ConfigEntry<ESortMode> SortMode;
        public static ConfigEntry<bool> StatLabelsOnAlt;
        public static ConfigEntry<EStat> StatLabelDefault;
        public static ConfigEntry<bool> MouseWheelZoom;
        public static ConfigEntry<bool> MakeRoomForGun;

        private const string TraderPricesTitle = "2. Price Tags";
        public static ConfigEntry<bool> ShowPriceTags;
        public static ConfigEntry<bool> ShowFleaPriceTags;
        public static ConfigEntry<bool> ShowPriceTagsOnWeaponItems;
        public static ConfigEntry<bool> AbbreviatePrices;

        private const string BuildCostTitle = "3. Build Cost";
        public static ConfigEntry<bool> ShowBuildCost;
        public static ConfigEntry<int> BuildCostFontSize;
        public static ConfigEntry<Vector2> BuildCostPanelOffset;
        public static ConfigEntry<bool> QuickBuyFleaItems;
        public static ConfigEntry<bool> QuickBuyAlsoAssembles;

        private const string HighlightSectionTitle = "4. Highlight Items";
        public static ConfigEntry<bool> HighlightAttachedItems;
        public static ConfigEntry<bool> HighlightUsableItems;
        public static ConfigEntry<bool> HighlightOnWeaponItems;

        private const string ColorsSectionTitle = "5. Color Settings";
        public static ConfigEntry<Color> ColorOnWeapon;
        public static ConfigEntry<Color> ColorUsable;
        public static ConfigEntry<Color> ColorAttached;
        public static ConfigEntry<Color> ColorAttachedNonBuyable;

        private const string DetachingItemsSectionTitle = "6. Detaching Items";
        public static ConfigEntry<bool> AskBeforeDetaching;
        public static ConfigEntry<bool> DetachEquippedItems;

        private const string InvertTradersSectionTitle = "7. Invert Trader Only Items";
        public static ConfigEntry<bool> InvertTraderSelection;

        // Barter options live in the price tag and build cost sections, next to their flea counterparts
        public static ConfigEntry<bool> ShowBarterOffers;
        public static ConfigEntry<bool> QuickBuyBarters;

        public static void InitConfig(ConfigFile config)
        {
            // GENERAL
            DefaultToTraderOnly = config.Bind(
                GeneralSectionTitle, 
                "Default to trader only view", 
                true,
                new ConfigDescription("When the edit preset screen opens for the first time after game launch, or after a raid, should it default to only show trader items?",
                null,
                new ConfigurationManagerAttributes { IsAdvanced = false, Order = 2 })
            );

            ColorBorders = config.Bind(
                GeneralSectionTitle,
                "Color borders",
                true,
                new ConfigDescription("Color the borders of all mod slots in the preset screen according to availability",
                null,
                new ConfigurationManagerAttributes { IsAdvanced = false, Order = 1 })
                );
            ColorBorders.SettingChanged += UpdateModView;

            ShowAttachedItems = config.Bind(
                GeneralSectionTitle,
                "Show attached items (Not buyable)",
                true,
                new ConfigDescription("Show items that are already attached to other weapons, but not currently purchasable from traders",
                null,
                new ConfigurationManagerAttributes { IsAdvanced = false, Order = 0 })
                );
            ShowAttachedItems.SettingChanged += UpdateModView;

            SortMode = config.Bind(
                GeneralSectionTitle,
                "Sort mods by",
                ESortMode.Name,
                new ConfigDescription("Order of the mod dropdowns when they open: the game's own order, by name, or cheapest first. To sort by recoil / ergo / weight, hold Alt in an open dropdown",
                null,
                new ConfigurationManagerAttributes { IsAdvanced = false, Order = -1 })
                );
            // Only the dropdown order depends on it (sorted when the entries get created), no stash rebuild needed
            SortMode.SettingChanged += (s, e) => TraderModdingUtils.ApplySortModeToOpenDropdown();

            StatLabelsOnAlt = config.Bind(
                GeneralSectionTitle,
                "Hold Alt to compare stats",
                true,
                new ConfigDescription("While Alt is held, every part in the open dropdown shows how much it changes recoil, ergo or weight compared to the part on the gun, and the dropdown is sorted best first. Alt + mouse wheel switches the stat. Releasing Alt hides the stats, the order stays until the dropdown closes",
                null,
                new ConfigurationManagerAttributes { IsAdvanced = false, Order = -3 })
                );

            StatLabelDefault = config.Bind(
                GeneralSectionTitle,
                "First stat when holding Alt",
                EStat.Recoil,
                new ConfigDescription("Stat shown the first time Alt is pressed after starting the game, afterwards the last used one",
                null,
                new ConfigurationManagerAttributes { IsAdvanced = false, Order = -4 })
                );

            MouseWheelZoom = config.Bind(
                GeneralSectionTitle,
                "Mouse wheel zoom",
                true,
                new ConfigDescription("Zoom the weapon with the mouse wheel. Steps aside by itself while the zoom of UI Fixes is on",
                null,
                new ConfigurationManagerAttributes { IsAdvanced = false, Order = -2 })
                );


            MakeRoomForGun = config.Bind(
                GeneralSectionTitle,
                "Make room when assembling",
                true,
                new ConfigDescription("If the finished gun needs more cells than it has, move it over a bit first, or to the closest free spot if there is no room next to it",
                null,
                new ConfigurationManagerAttributes { IsAdvanced = false, Order = -5 })
                );


            // PRICE TAGS
            ShowPriceTags = config.Bind(
                TraderPricesTitle,
                "Show price tags on items",
                true,
                new ConfigDescription("Show trader price tags on mod icons",
                null,
                new ConfigurationManagerAttributes { IsAdvanced = false, Order = 4 })
            );
            ShowPriceTags.SettingChanged += UpdateModView;

            ShowFleaPriceTags = config.Bind(
                TraderPricesTitle,
                "Show flea price tags",
                true,
                new ConfigDescription("Show flea market price tags if the item is not available from traders",
                null,
                new ConfigurationManagerAttributes { IsAdvanced = false, Order = 3 })
            );
            ShowFleaPriceTags.SettingChanged += UpdateModViewFlea;

            ShowPriceTagsOnWeaponItems = config.Bind(
                TraderPricesTitle,
                "Price tags on current weapon",
                false,
                new ConfigDescription("Also show price tags on the parts of the build you already have (on the weapon, or loose in the stash). Off = only parts that get bought have a price, same as the build cost",
                null,
                new ConfigurationManagerAttributes { IsAdvanced = false, Order = 1 })
            );
            ShowPriceTagsOnWeaponItems.SettingChanged += UpdateModView;

            AbbreviatePrices = config.Bind(
                TraderPricesTitle,
                "Abbreviate prices",
                true,
                new ConfigDescription("Abbreviate prices, f.e. 69420 becomes 69,4k",
                null,
                new ConfigurationManagerAttributes { IsAdvanced = false, Order = 0 })
            );
            AbbreviatePrices.SettingChanged += UpdateModView;




            // BUILD COST
            ShowBuildCost = config.Bind(
                BuildCostTitle,
                "Show build cost panel",
                true,
                new ConfigDescription("Show build cost panel",
                null,
                new ConfigurationManagerAttributes { IsAdvanced = false, Order = 1 })
            );
            ShowBuildCost.SettingChanged += UpdateBuildCostPanel;

            BuildCostFontSize = config.Bind(
                BuildCostTitle,
                "Build cost font size",
                16,
                new ConfigDescription("Font size for the build cost panel",
                new AcceptableValueRange<int>(8, 32),
                new ConfigurationManagerAttributes { IsAdvanced = false, Order = 0 })
            );
            BuildCostFontSize.SettingChanged += UpdateBuildCostPanel;

            BuildCostPanelOffset = config.Bind(
                BuildCostTitle,
                "Build cost panel offset",
                Vector2.zero,
                new ConfigDescription("Where the build cost panel was dragged to, relative to its spot under the buttons. Drag it by its caption, double click the caption to put it back",
                null,
                new ConfigurationManagerAttributes { Browsable = false })
            );

            QuickBuyFleaItems = config.Bind(
                BuildCostTitle,
                "Quick buy flea items",
                true,
                new ConfigDescription("Parts no trader sells get bought from the cheapest flea offer and count towards the build cost. Needs 'Show flea price tags' and flea access.",
                null,
                new ConfigurationManagerAttributes { IsAdvanced = false, Order = -1 })
            );
            QuickBuyFleaItems.SettingChanged += UpdateModViewFlea;

            QuickBuyAlsoAssembles = config.Bind(
                BuildCostTitle,
                "Quick buy also assembles",
                true,
                new ConfigDescription("Quick buy assembles the weapon right after buying, Shift + click only buys. When off it's the other way around.",
                null,
                new ConfigurationManagerAttributes { IsAdvanced = false, Order = -3 })
            );
            QuickBuyAlsoAssembles.SettingChanged += (sender, e) => TraderModdingUtils.UpdateQuickBuyLabel();





            // HIGHLIGHT ITEMS
            HighlightOnWeaponItems = config.Bind(
                HighlightSectionTitle, 
                "Highlight items on current weapon", 
                true,
                new ConfigDescription("Highlight items that are attached to the weapon you are currently modding",
                null,
                new ConfigurationManagerAttributes { IsAdvanced = false, Order = 3 }));
            HighlightOnWeaponItems.SettingChanged += UpdateModView;
            
            HighlightAttachedItems = config.Bind(
                HighlightSectionTitle, 
                "Highlight attached items", 
                true,
                new ConfigDescription("Highlight items that are already attached to other weapons (Doesn't work 100% perfectly)",
                null,
                new ConfigurationManagerAttributes { IsAdvanced = false, Order = 2 }));
            HighlightAttachedItems.SettingChanged += UpdateModView;

            HighlightUsableItems = config.Bind(
                HighlightSectionTitle,
                "Highlight usable items",
                true,
                new ConfigDescription("Highlight directly usable (Ultimately not attached to any gun) items",
                null,
                new ConfigurationManagerAttributes { IsAdvanced = false, Order = 1 })
                );
            HighlightUsableItems.SettingChanged += UpdateModView;



            // COLOR SETTINGS
            ColorOnWeapon = config.Bind(
                ColorsSectionTitle,
                "Color for items on current weapon",
                new Color(0.4745f, 0.7686f, 1f, 0.5f),
                new ConfigDescription("What color to use when highlighting items that are already on the weapon you are currently modding",
                null,
                new ConfigurationManagerAttributes { IsAdvanced = false, Order = 3 }));

            ColorAttachedNonBuyable = config.Bind(
                ColorsSectionTitle,
                "Color for attached items (Not buyable)",
                new Color(1.0f, 0.5f, 0.0f, 0.4f),
                new ConfigDescription("What color to use when highlighting attached items that are NOT purchasable by traders",
                null,
                new ConfigurationManagerAttributes { IsAdvanced = false, Order = 2 }));

            ColorAttached = config.Bind(
                ColorsSectionTitle,
                "Color for attached items (Buyable)",
                new Color(1.0f, 1.0f, 0.0f, 0.4f),
                new ConfigDescription("What color to use when highlighting attached items that you can buy from traders",
                null,
                new ConfigurationManagerAttributes { IsAdvanced = false, Order = 1 }));

            ColorUsable = config.Bind(
                ColorsSectionTitle,
                "Color for usable items",
                new Color(0.2f, 1.0f, 0.0f, 0.3f),
                new ConfigDescription("What color to use when highlighting usable items?",
                null,
                new ConfigurationManagerAttributes { IsAdvanced = false, Order = 0 }));


            AskBeforeDetaching = config.Bind(
                DetachingItemsSectionTitle,
                "Ask before detaching",
                true,
                new ConfigDescription("Show which parts come off which guns first. Off = the detach button just does it",
                null,
                new ConfigurationManagerAttributes { IsAdvanced = false, Order = 1 }));

            DetachEquippedItems = config.Bind(
                DetachingItemsSectionTitle,
                "Also detach from equipped guns",
                false,
                "When detaching items in use, should we also rip them off your currently equipped guns? (Still prioritizes: Mods attached to other loose mods, then mods attached to guns in stash)");


            InvertTraderSelection = config.Bind(
                InvertTradersSectionTitle,
                "HIDE all items from traders instead",
                false,
                "Instead of showing ONLY trader items and your own, show NO trader items");
            InvertTraderSelection.SettingChanged += InvertTraderSelectionChanged;


            // BARTERS (opt-in, off by default)
            ShowBarterOffers = config.Bind(
                TraderPricesTitle,
                "Use trader barters",
                false,
                new ConfigDescription("Parts that no trader sells for money show their item barter instead (blue tag, dimmed if your stash can't pay it). " +
                                      "They count as trader items in the trader only view.",
                null,
                new ConfigurationManagerAttributes { IsAdvanced = false, Order = 2 })
            );
            ShowBarterOffers.SettingChanged += UpdateModViewFlea;

            QuickBuyBarters = config.Bind(
                BuildCostTitle,
                "Quick buy barters",
                true,
                new ConfigDescription("Quick buy trades the required items for barter parts. Only uses loose items from your stash, " +
                                      "never weapon parts, weapons, locked items or items with stuff in them. The build cost panel lists what gets traded away.",
                null,
                new ConfigurationManagerAttributes { IsAdvanced = false, Order = -2 })
            );
            QuickBuyBarters.SettingChanged += UpdateModView;
        }


        private static void InvertTraderSelectionChanged(object sender, EventArgs e)
        {
            if (Globals.checkbox_traderOnly_text == null) { return; }

            Globals.checkbox_traderOnly_text.LocalizationKey = InvertTraderSelection.Value ? "Use NO trader items" : "Use only trader items";

            if (Globals.script != null)
                Globals.script.UpdateModView();
        }

        private static void UpdateModViewFlea(object sender, EventArgs e)
        {
            // Off screen there's nothing to refresh, data gets fetched on the next Show anyway
            if (Globals.script == null || !Globals.isOnModdingScreen) { return; }

            Globals.script.RefreshEverything(true);
        }

        private static void UpdateModView(object sender, EventArgs e)
        {
            if (Globals.script == null) { return; }

            Globals.script.UpdateModView();
        }

        private static void UpdateBuildCostPanel(object sender, EventArgs e)
        {
            if (Globals.script == null) { return; }

            Globals.script.UpdateBuildCostPanel();
        }
    }
}