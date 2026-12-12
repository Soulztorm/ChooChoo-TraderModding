using System.Linq;
using System.Reflection;
using SPT.Reflection.Patching;
using EFT.InventoryLogic;
using EFT.UI.WeaponModding;
using HarmonyLib;
using UnityEngine;
using UnityEngine.UI;
using EFT.UI;
using EFT.UI.DragAndDrop;
using TraderModding.Config;

namespace TraderModding
{
    public class DropDownPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod()
        {
            return AccessTools.GetDeclaredMethods(typeof(DropDownMenu)).Single(delegate (MethodInfo m)
            {
                ParameterInfo[] parameters = m.GetParameters();
                return parameters.Length == 4 && parameters[0].Name == "sourceContext" && parameters[3].Name == "container";
            });
        }

        [PatchPostfix]
        private static void PostFix(DropDownMenu __instance, Item item, ref RectTransform container)
        {
            if (container == null || container.childCount == 0) return;
            Transform lastChild = container.transform.GetChild(container.transform.childCount - 1);

            ModdingSelectableItemView modItemView = lastChild.GetComponent<ModdingSelectableItemView>();
            if (modItemView == null) { ConsoleScreen.LogError("Couldn't find modItemView"); return; }

            // Remove the old tag, in case it comes from the pool where the slot icon was in before
            TraderModdingUtils.RemoveExistingPriceTag(modItemView);

            // This also runs for the normal inventory modding screen (shared generic UI code), only clean up there
            if (!Globals.isOnModdingScreen)
            {
                RestoreBorder(modItemView);
                return;
            }

            // Remember the open dropdown for the Alt sorting. Entries come in one by one, sort once they're all there (next Update).
            Globals.openDropdown = __instance;
            if (Globals.statLabel != null)
            {
                Globals.dropdownSortStat = Globals.statLabel;
                Globals.dropdownNeedsSort = true;
            }
            TraderModdingUtils.EnsureDropdownHint(__instance, modItemView);

            // Sort mode order, a stat sort from Alt re-sorts everything once all entries are in
            TraderModdingUtils.InsertSortedDropdownEntry(container, lastChild, item);

            // Vanilla just set its icons for this (possibly pooled) view, forget what we saw last time
            Globals.hiddenVanillaIcons.Remove(modItemView);

            // Add the price tag (or the stat label while Alt is held), AddItemPriceTag checks the settings
            TraderModdingUtils.AddItemPriceTag(modItemView, item);

            // Restore borders in case they are out of the pool and we modified them
            RestoreBorder(modItemView);

            // Color backgrounds if any
            Color backGroundColor = new Color();
            bool itemNeedsToBeBought = false;
            bool itemNeedsToBeDetached = false;
            if (!TraderModdingUtils.GetColorForItem(item, ref backGroundColor, ref itemNeedsToBeBought, ref itemNeedsToBeDetached))
                return;


            Image colorPanel = modItemView.ColorPanel;
            if (colorPanel == null) { ConsoleScreen.LogError("Couldn't create background color panel"); return; }

            // Add the highlight background
            GameObject colorPanelCopy = GameObject.Instantiate(colorPanel.gameObject);
            colorPanelCopy.transform.SetParent(lastChild, false);
            colorPanelCopy.transform.SetSiblingIndex(colorPanel.transform.GetSiblingIndex() + 1);
            colorPanelCopy.name = "HighlightBackground";
            Image backgroundImage = colorPanelCopy.GetComponent<Image>();
            backgroundImage.color = backGroundColor;

            Globals.itemsInUseOverlays.Add(colorPanelCopy);
        }

        public static void RestoreBorder(ModdingSelectableItemView modItemView)
        {
            Image borderImg = modItemView._border;
            if (borderImg != null)
            {
                // Border
                RectTransform borderRect = borderImg.gameObject.GetComponent<RectTransform>();
                borderImg.color = new Color(0.2863f, 0.3176f, 0.3294f, 1f);
                borderImg.type = Image.Type.Sliced;
                borderRect.localScale = new Vector3(1.0f, 1.0f, 1.0f);

                // I can't for the life of me find the border shadow reference in the assembly, so find it by transform :/
                Image borderShadow = null;
                Transform borderShadowTransform = modItemView.transform.Find("Border Shadow");
                if (borderShadowTransform != null)
                {
                    borderShadow = borderShadowTransform.GetComponent<Image>();
                    if (borderShadow != null)
                        borderShadow.color = new Color(1f, 1f, 1f, 1f);
                }
            }
        }
    }

    public class DropDownPatchDeleteOverlays : ModulePatch
    {
        protected override MethodBase GetTargetMethod()
        {
            return AccessTools.FirstMethod(typeof(DropDownMenu),
                x => x.Name == nameof(DropDownMenu.Close));
        }

        [PatchPostfix]
        private static void PostFix()
        {
            // Destroy all previous overlays, if any
            TraderModdingUtils.RemoveAllOverlays();
            TraderModdingUtils.ForgetDropdownViews();
        }
    }


    public class ModdingScreenSlotViewPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod()
        {
            return AccessTools.FirstMethod(typeof(ModdingScreenSlotView),
                x => x.Name == nameof(ModdingScreenSlotView.CreateModdingItemView));
        }

        [PatchPostfix]
        private static void PostFix(ModdingScreenSlotView __instance, Item item)
        {
            Slot slot = (Slot)FieldInfos.ModdingScreenSlotView_slot.GetValue(__instance);
            if (slot == null || slot.ContainedItem == null)
                return;

            RectTransform moddingContainer = __instance._moddingItemContainer;
            if (moddingContainer == null || moddingContainer.childCount == 0) return;
            Transform modView = moddingContainer.transform.GetChild(0);

            ModdingSelectableItemView modItemView = modView.gameObject.GetComponent<ModdingSelectableItemView>();
            if (modItemView == null) return;

            // Inventory modding screen: just make sure pooled views don't carry our tags / borders over
            if (!Globals.isOnModdingScreen)
            {
                TraderModdingUtils.RemoveExistingPriceTag(modItemView);
                DropDownPatch.RestoreBorder(modItemView);
                return;
            }

            bool itemNeedsToBeBought = false;
            bool itemNeedsToBeDetached = false;

            // Always classify, buy / detach lists must not depend on the border coloring setting
            Color backGroundColor = new Color();
            bool hasHighlight = TraderModdingUtils.GetColorForItem(item, ref backGroundColor, ref itemNeedsToBeBought, ref itemNeedsToBeDetached);

            Image borderImg = modItemView._border;
            if (!TraderModdingConfig.ColorBorders.Value || borderImg == null)
                DropDownPatch.RestoreBorder(modItemView);
            else
            {
                RectTransform borderRect = borderImg.gameObject.GetComponent<RectTransform>();
                
                // I can't for the life of me find the border shadow reference in the assembly, so find it by transform :/
                Image borderShadow = null;
                Transform borderShadowTransform = modView.Find("Border Shadow");
                if (borderShadowTransform != null)
                    borderShadow = borderShadowTransform.GetComponent<Image>();

                bool defaultBorder = !hasHighlight;
                if (defaultBorder)
                    backGroundColor = new Color(0.2941f, 0.3098f, 0.3216f, 1f);

                borderImg.color = backGroundColor;
                if (borderShadow != null)
                    borderShadow.color = backGroundColor;

                if (defaultBorder)
                {
                    borderImg.type = Image.Type.Sliced;
                    borderRect.localScale = new Vector3(1.0f, 1.0f, 1.0f);
                }
                else
                {
                    borderImg.type = Image.Type.Simple;
                    borderRect.localScale = new Vector3(1.1f, 1.1f, 1.0f);
                }
            }

            TraderModdingUtils.RemoveExistingPriceTag(modItemView);

            Globals.hiddenVanillaIcons.Remove(modItemView);
            // Price tag if the part is not already on the gun (AddItemPriceTag checks), stat label while Alt is held
            TraderModdingUtils.AddItemPriceTag(modItemView, item, false);

            // Add to the list of items to buy if necessary
            if (itemNeedsToBeBought)
            {
                if (TraderModdingUtils.ResolveOffer(item.TemplateId).quickBuyable)
                {
                    Globals.itemsToBuy.Add(item.TemplateId);

                    if (Globals.quickbuyButtonCanvasGroup != null)
                        Globals.quickbuyButtonCanvasGroup.alpha = 1.0f;
                }
                else
                {
                    Globals.itemsNotBuyable.Add(item.TemplateId);
                }
            }

            if (itemNeedsToBeDetached)
            {
                Globals.itemsToDetach.Add(item.TemplateId);

                if (Globals.detachButtonCanvasGroup != null)
                    Globals.detachButtonCanvasGroup.alpha = 1.0f;
            }
        }
    }
}