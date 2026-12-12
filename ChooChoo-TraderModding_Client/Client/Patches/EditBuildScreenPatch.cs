using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using SPT.Reflection.Patching;
using EFT.UI;
using HarmonyLib;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;
using TMPro;
using UnityEngine.EventSystems;
using EFT;
using Comfort.Common;
using EFT.Dialogs;
using EFT.InventoryLogic;
using TraderModding.Config;

namespace TraderModding
{
    public class EditBuildScreenPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod()
        {
            return AccessTools.Method(typeof(EditBuildScreen), nameof(EditBuildScreen.Awake));
        }

        [PatchPostfix]
        public static void Postfix(EditBuildScreen __instance)
        {
            

            Globals.checkbox_availableOnly_toggle = __instance._onlyAvailableToggle;
            if (Globals.checkbox_availableOnly_toggle == null) { ConsoleScreen.LogError("Couldn't get checkbox for onlyAvailableItems"); return; }

            // Clone the existing checkbox and parent it to the toggle group
            GameObject onlyTradersCheckbox = GameObject.Instantiate(Globals.checkbox_availableOnly_toggle.gameObject, Globals.checkbox_availableOnly_toggle.transform.parent, false);
            onlyTradersCheckbox.name = "OnlyTraders";

            // Attach script to the checkbox
            TraderModdingScript script = onlyTradersCheckbox.AddComponent<TraderModdingScript>();
            script.__instance = __instance;
            // Reference to script
            Globals.script = script;

            // Get a reference to the text, and change it
            LocalizedText labelText = onlyTradersCheckbox.GetComponentInChildren<LocalizedText>();
            labelText.LocalizationKey =  TraderModdingConfig.InvertTraderSelection.Value ? "Use NO trader items" : "Use only trader items";
            Globals.checkbox_traderOnly_text = labelText;

            // Listeners for only trader checkbox
            Globals.checkbox_traderOnly_toggle = onlyTradersCheckbox.GetComponent<Toggle>();
            Globals.checkbox_traderOnly_toggle.isOn = TraderModdingConfig.DefaultToTraderOnly.Value;
            Globals.checkbox_traderOnly_toggle.onValueChanged.AddListener(new UnityAction<bool>(Globals.script.ToggleTradersOnlyView));

            // Replace original only available listener with ours
            Globals.checkbox_availableOnly_toggle.onValueChanged.RemoveAllListeners();
            Globals.checkbox_availableOnly_toggle.onValueChanged.AddListener(new UnityAction<bool>(Globals.script.ToggleOnlyAvailableView));



            // Create Build Cost Panel and parent it to the screen
            Globals.buildCostPanelGO = new GameObject("BuildCostPanel");
            Globals.buildCostPanelGO.transform.SetParent(__instance.gameObject.transform, false);

            // Same look as the build screen's own buttons and windows (colors / sprites taken from the game's UI):
            // button grey background, border_generic frame, window style caption bar. Sits fixed under the left buttons.
            var img = Globals.buildCostPanelGO.AddComponent<Image>();
            img.color = new Color(0.169f, 0.176f, 0.18f, 1f);

            var rectTransform = Globals.buildCostPanelGO.GetComponent<RectTransform>();

            var contentFitter = Globals.buildCostPanelGO.AddComponent<ContentSizeFitter>();
            contentFitter.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;   // width = the left buttons, see PlaceBuildCostPanel
            contentFitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            var layoutGroup = Globals.buildCostPanelGO.AddComponent<VerticalLayoutGroup>();
            layoutGroup.childAlignment = TextAnchor.UpperCenter;
            layoutGroup.padding = new RectOffset(0, 0, 0, 7);
            layoutGroup.spacing = 4;

            rectTransform.pivot = new Vector2(0, 1);
            rectTransform.sizeDelta = new Vector2(150f, rectTransform.sizeDelta.y);

            BuildCostPanelStyle.AddCaptionAndFrame(__instance, Globals.buildCostPanelGO);


            
            
            
            
            
            // Clone a button to detach used items
            ButtonWithHint assembleButton = __instance._assembleButton;
            if (assembleButton == null) { ConsoleScreen.LogError("Couldn't get assemble button to clone"); return; }

            // Instantiate and parent
            GameObject detachItemsButton = GameObject.Instantiate(assembleButton.gameObject, assembleButton.transform.parent, false);
            detachItemsButton.name = "DetachItems";
            detachItemsButton.transform.SetSiblingIndex(detachItemsButton.transform.GetSiblingIndex() - 1);

            // Get the layout group this button is in to adjust spacing
            var layoutAssembleButton = assembleButton.transform.parent.gameObject.GetComponent<HorizontalLayoutGroup>();
            layoutAssembleButton.spacing = 5;

            // Overwrite listeners and set label text
            ButtonWithHint detachButtonWithHint = detachItemsButton.GetComponent<ButtonWithHint>();
            Button detachButton = detachButtonWithHint._button;
            detachButton.onClick.RemoveAllListeners();
            detachButton.onClick.AddListener(Globals.script.TryToDetachInUseItems);
            
            Image detachBG = detachButton.gameObject.GetComponent<Image>();
            detachBG.color = Color.yellow;

            Transform detachIcon = detachButton.transform.Find("Icon");
            if (detachIcon != null) {
                detachIcon.localPosition = Vector3.zero;
                detachIcon.localRotation = Quaternion.Euler(0, 0, 180);
                detachIcon.gameObject.GetComponent<Image>().color = new Color(0.75f, 1f, 0.5f, 1.0f);
            }

            TextMeshProUGUI detachLabel = detachButtonWithHint._label;
            detachLabel.text = "DETACH MODS IN USE";
            
            Globals.detachButtonCanvasGroup = detachItemsButton.GetComponent<CanvasGroup>();
            Globals.detachButtonCanvasGroup.alpha = 0.5f;
            
            
            
            
            
            // Clone a button for quickbuy
            // Instantiate and parent
            GameObject quickbuyButton = GameObject.Instantiate(assembleButton.gameObject, Globals.buildCostPanelGO.transform, false);
            quickbuyButton.name = "QuickBuy";
            
            // Overwrite listeners and set label text
            ButtonWithHint quickbuyButtonWithHint = quickbuyButton.GetComponent<ButtonWithHint>();
            Button quickBuyButton = quickbuyButtonWithHint._button;
            quickBuyButton.onClick.RemoveAllListeners();
            quickBuyButton.onClick.AddListener(Globals.script.TryToBuyItems);
            
            Image background = quickBuyButton.gameObject.GetComponent<Image>();
            background.color = new  Color(0.5f, 0.7f, 0.4f, 1.0f);

            Transform iconT = quickBuyButton.transform.Find("Icon");
            if (iconT != null) {
                iconT.localPosition = Vector3.zero;
                Image icon = iconT.gameObject.GetComponent<Image>();
                icon.sprite = EFTHardSettings.Instance.StaticIcons.DialogLineSprites[DialogLineTemplate.EDialogLineIconType.ShoppingCart];
                icon.color = new Color(0.5f, 1f, 0.3f, 1.0f);
            }

            // The button label stays visible as a line under the button inside the panel (as a hover hint it hung
            // out of the panel). The hint label opts out of layouts, so opt it back in for the panel's layout group.
            TextMeshProUGUI label = quickbuyButtonWithHint._label;
            label.transform.SetParent(Globals.buildCostPanelGO.transform, false);
            foreach (var fitter in label.GetComponents<ContentSizeFitter>())
                GameObject.Destroy(fitter);
            LayoutElement labelLayout = label.GetComponent<LayoutElement>() ?? label.gameObject.AddComponent<LayoutElement>();
            labelLayout.ignoreLayout = false;
            label.rectTransform.localScale = Vector3.one;
            label.gameObject.SetActive(true);
            label.alignment = TextAlignmentOptions.Center;
            BuildCostPanelStyle.ApplyButtonFont(__instance, label, keepSize: true);
            label.enableWordWrapping = false;
            label.overflowMode = TextOverflowModes.Overflow;

            // No hover hint anymore: a disabled ButtonWithHint gets no pointer events (the click listener sits on the Button itself).
            // Instead the label fades in on hover, so the button feels like one.
            quickbuyButtonWithHint.enabled = false;
            HoverLabelFade hoverFade = quickbuyButton.AddComponent<HoverLabelFade>();
            hoverFade.label = label;
            hoverFade.SetHovered(false);

            Globals.quickbuyLabel = label;
            TraderModdingUtils.UpdateQuickBuyLabel();

            Globals.quickbuyButtonCanvasGroup = quickbuyButton.GetComponent<CanvasGroup>();
            Globals.quickbuyButtonCanvasGroup.alpha = 0.4f;

            
            
            // Get all mods that exist
            ItemFactory itemFactoryClass = Singleton<ItemFactory>.Instance;
            if (itemFactoryClass == null)
                return;

            // Get all mods that exist, should be fine to do it only once when the build screen awakes
            ModSorting.SetAllMods(itemFactoryClass.CreateAllModsEver());

            // Create a fake stash to hold a pool of fake available items, we move mods in here when they should show up in the modding screen
            Globals.fakestash = itemFactoryClass.CreateFakeStash();
            Globals.fakestash.Grids[0] = new CornucopiaGrid(Guid.NewGuid().ToString(), 30, 1, true, Array.Empty<ItemFilter>(),  Globals.fakestash);
            Globals.fakestashTraderController = new ItemController( Globals.fakestash, "TraderModdingStash", Guid.NewGuid().ToString(), false);
            
            // Set fake items stack size and lock state to be moved
            foreach (Item item in ModSorting.AllModsGameOrder)
            {
                item.StackObjectsCount = item.StackMaxSize;
                foreach (Item item2 in item.GetAllItems())
                {
                    item2.PinLockState = EItemPinLockState.Free;
                }
            }
            // Profile is fetched in Show, _profile isn't guaranteed to be set yet during Awake
        }
    }

    public class EditBuildScreenShowPatch : ModulePatch
    {             
        protected override MethodBase GetTargetMethod()
        {
            // There are two Show overloads, be explicit about the controller one
            return AccessTools.Method(typeof(EditBuildScreen), nameof(EditBuildScreen.Show),
                new[] { typeof(EditBuildScreen.EditBuildScreenController) });
        }

        [PatchPostfix]
        public static void Postfix(EditBuildScreen __instance, EditBuildScreen.EditBuildScreenController controller)
        {
            if (Globals.script == null)
                return;

            Globals.isOnModdingScreen = true;

            // _profile is assigned at the start of Show, so it's reliably there now
            Globals.profile = FieldInfos.EditBuildScreen_profile(__instance);
            if (Globals.profile == null) { ConsoleScreen.LogError("[TraderModding] profile == null"); }

            if (Globals.onlyAvailableWasOn)
            {
                Globals.checkbox_availableOnly_toggle.SetIsOnWithoutNotify(true);
                Globals.checkbox_traderOnly_toggle.SetIsOnWithoutNotify(false);
            }
            
            Globals.script.__session = controller.Session;
            
            if (Globals.buildCostTextGO == null && Globals.buildCostPanelGO != null)
            {
                // Rows container below the caption bar, filled by TraderModdingUtils.UpdateBuildCost
                Globals.buildCostTextGO = new GameObject("BuildCostRows", typeof(RectTransform));
                Globals.buildCostTextGO.transform.SetParent(Globals.buildCostPanelGO.transform, false);
                Globals.buildCostTextGO.transform.SetSiblingIndex(1);
                VerticalLayoutGroup rowsLayout = Globals.buildCostTextGO.AddComponent<VerticalLayoutGroup>();
                rowsLayout.padding = new RectOffset(8, 8, 2, 8);
                rowsLayout.spacing = 2f;
                rowsLayout.childControlWidth = rowsLayout.childControlHeight = true;
                rowsLayout.childForceExpandWidth = true;
                rowsLayout.childForceExpandHeight = false;

                BuildCostPanelStyle.StoreButtonFont(__instance);
            }

            TraderModdingUtils.ClearBuyAndDetachItems();

            Globals.script.RefreshEverything();

            BuildCostPanelStyle.PlaceBuildCostPanel(__instance);
        }
    }

    public class EditBuildScreenClosePatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod()
        {
            return AccessTools.FirstMethod(typeof(EditBuildScreen),
                x => x.Name == nameof(EditBuildScreen.Close));
        }

        [PatchPostfix]
        public static void Postfix(EditBuildScreen __instance)
        {
            Globals.isOnModdingScreen = false;
            if (Globals.checkbox_availableOnly_toggle != null)
                Globals.onlyAvailableWasOn = Globals.checkbox_availableOnly_toggle.isOn;
            Globals.itemsOnGun.Clear();
            Globals.itemsInUseTemplates.Clear();
            Globals.barterInfo.Clear();
            Globals.barterStock.Clear();
            Globals.itemsInUse_realItem.Clear();
            Globals.looseModsWithChildren.Clear();
            Globals.itemsAvailableViaLooseParent.Clear();
            Globals.itemsAvailable.Clear();
            Globals.traderModInfo.Clear();

            TraderModdingUtils.ClearBuyAndDetachItems();

            // Item views are pooled, don't leave price tags / highlights lying around on them
            TraderModdingUtils.RemoveAllPriceTags();
            TraderModdingUtils.RemoveAllOverlays();

            TraderModdingUtils.ClearBuildCostRows();
        }
    }

    public class EditBuildScreenAssembledWeaponPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod()
        {
            return AccessTools.FirstMethod(typeof(WeaponAssembler),
                x => x.Name == nameof(WeaponAssembler.Assemble));
        }

        [PatchPostfix]
        public static async void Postfix(Task<bool> __result)
        {
            if (Globals.isOnModdingScreen && Globals.script != null)
            {
                bool assembled;
                try { assembled = await __result; }
                catch { return; }

                if (assembled && Globals.isOnModdingScreen)
                {
                    TraderModdingUtils.ClearBuyAndDetachItems();

                    // Parts moved from the stash onto the gun, so availability changed. Rebuild our manipulation too,
                    // otherwise the dropdowns still think the now attached parts are loose.
                    Globals.script.RefreshEverything(false);
                }
            }
        }
    }

    // Vanilla's "is this build already assembled" check counts the installed parts, but compares against the number of
    // distinct part types. Any build with two identical parts (two of the same rail, mount, ...) can never count as built,
    // so the green "press Assemble" banner stays up on a finished gun and Assemble runs again for nothing.
    // Compare the parts as a multiset of templates instead.
    public class WeaponAlreadyBuiltPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod()
        {
            return AccessTools.Method(typeof(WeaponAssembler), nameof(WeaponAssembler.CheckIfAlreadyBuilt));
        }

        [PatchPrefix]
        public static bool Prefix(IEnumerable<Item> installedMods, Weapon assemblingWeapon, ref bool __result)
        {
            __result = false;
            if (assemblingWeapon == null || installedMods == null)
                return false;

            Dictionary<MongoID, int> installed = new Dictionary<MongoID, int>();
            int remaining = 0;
            foreach (Item mod in installedMods)
            {
                installed.TryGetValue(mod.TemplateId, out int n);
                installed[mod.TemplateId] = n + 1;
                remaining++;
            }

            foreach (Slot slot in assemblingWeapon.AllSlots)
            {
                if (!(slot.ContainedItem is Mod mod))
                    continue;
                if (!installed.TryGetValue(mod.TemplateId, out int n) || n == 0)
                    return false;
                installed[mod.TemplateId] = n - 1;
                remaining--;
            }

            __result = remaining == 0;
            return false;
        }
    }

    // Picking another weapon body (or opening a build for a different gun) changes what's "on the gun" and what's free to use
    public class EditBuildScreenUpdateItemBodyPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod()
        {
            return AccessTools.Method(typeof(EditBuildScreen), nameof(EditBuildScreen.UpdateItemBody));
        }

        [PatchPostfix]
        public static void Postfix()
        {
            // During Show this also fires, but Show's own postfix refreshes everything afterwards anyway
            if (!Globals.isOnModdingScreen || Globals.script == null)
                return;

            TraderModdingUtils.ClearBuyAndDetachItems();
            Globals.script.RefreshEverything(false);
        }
    }

    // The quick buy label's top line brightens while the mouse is over the button (see UpdateQuickBuyLabel)
    public class HoverLabelFade : MonoBehaviour, UnityEngine.EventSystems.IPointerEnterHandler, UnityEngine.EventSystems.IPointerExitHandler
    {
        public TextMeshProUGUI label;

        public void SetHovered(bool hovered)
        {
            Globals.quickbuyHovered = hovered;
            TraderModdingUtils.UpdateQuickBuyLabel();
        }

        public void OnPointerEnter(UnityEngine.EventSystems.PointerEventData eventData) => SetHovered(true);
        public void OnPointerExit(UnityEngine.EventSystems.PointerEventData eventData) => SetHovered(false);
        void OnDisable() => SetHovered(false);
    }

    // Native look for the build cost panel, everything taken from the build screen's own UI
    internal static class BuildCostPanelStyle
    {
        static readonly Color frameColor = new Color(0.322f, 0.349f, 0.353f, 1f);
        static readonly Color captionColor = new Color(0.329f, 0.345f, 0.357f, 0.302f);

        static TextMeshProUGUI ButtonLabel(EditBuildScreen screen)
        {
            Transform button = screen.transform.Find("ButtonsPanel/ContextButtons/NewBuildButton");
            return button != null ? button.GetComponentInChildren<TextMeshProUGUI>(true) : null;
        }

        public static void StoreButtonFont(EditBuildScreen screen)
        {
            TextMeshProUGUI source = ButtonLabel(screen);
            if (source == null) return;
            Globals.buildCostFont = source.font;
            Globals.buildCostFontMaterial = source.fontSharedMaterial;
        }

        // Font of the NEW BUILD / OPEN... buttons
        public static void ApplyButtonFont(EditBuildScreen screen, TextMeshProUGUI text, bool keepSize = true)
        {
            TextMeshProUGUI source = ButtonLabel(screen);
            if (source == null || text == null) return;
            text.font = source.font;
            text.fontSharedMaterial = source.fontSharedMaterial;
            if (!keepSize) text.fontSize = source.fontSize;
        }

        public static void AddCaptionAndFrame(EditBuildScreen screen, GameObject panel)
        {
            // Caption bar like the game's windows ("Caption Panel"), text in the buttons' font
            GameObject caption = new GameObject("Caption", typeof(RectTransform), typeof(Image));
            caption.transform.SetParent(panel.transform, false);
            caption.GetComponent<Image>().color = captionColor;
            LayoutElement captionLayout = caption.AddComponent<LayoutElement>();
            captionLayout.minHeight = captionLayout.preferredHeight = 18f;

            GameObject captionText = new GameObject("Text", typeof(RectTransform));
            captionText.transform.SetParent(caption.transform, false);
            RectTransform captionTextRect = captionText.GetComponent<RectTransform>();
            captionTextRect.anchorMin = Vector2.zero;
            captionTextRect.anchorMax = Vector2.one;
            captionTextRect.offsetMin = new Vector2(7f, 0f);
            captionTextRect.offsetMax = new Vector2(-7f, 0f);
            TextMeshProUGUI tmp = captionText.AddComponent<TextMeshProUGUI>();
            TextMeshProUGUI source = ButtonLabel(screen);
            if (source != null)
            {
                tmp.font = source.font;
                tmp.fontSharedMaterial = source.fontSharedMaterial;
                tmp.fontSize = source.fontSize;
            }
            else
                tmp.fontSize = 12;
            tmp.alignment = TextAlignmentOptions.MidlineLeft;
            tmp.color = new Color(0.85f, 0.85f, 0.85f, 1f);
            tmp.enableWordWrapping = false;
            tmp.raycastTarget = false;
            tmp.text = "BUILD COST";
            caption.transform.SetSiblingIndex(0);

            // Drag the panel by its caption, double click puts it back under the buttons
            caption.AddComponent<BuildCostPanelDrag>().screen = screen;
        }

        // Fixed spot right under the save / assemble buttons, as wide as the NEW BUILD / OPEN... buttons
        public static void PlaceBuildCostPanel(EditBuildScreen screen)
        {
            if (Globals.buildCostPanelGO == null) return;
            RectTransform panel = Globals.buildCostPanelGO.GetComponent<RectTransform>();
            RectTransform context = screen.transform.Find("ButtonsPanel/ContextButtons") as RectTransform;
            RectTransform bottom = screen.transform.Find("ButtonsPanel/BottomButtons") as RectTransform;
            if (context == null || bottom == null) return;

            Canvas.ForceUpdateCanvases();
            Vector3[] contextCorners = new Vector3[4];
            Vector3[] bottomCorners = new Vector3[4];
            context.GetWorldCorners(contextCorners);
            bottom.GetWorldCorners(bottomCorners);

            // Width in the panel's own units (both live under the same screen, but don't rely on equal scales)
            float worldWidth = contextCorners[2].x - contextCorners[0].x;
            float scale = panel.lossyScale.x != 0f ? panel.lossyScale.x : 1f;
            panel.sizeDelta = new Vector2(worldWidth / scale, panel.sizeDelta.y);

            // Draw below the buttons so their hover labels (SAVE, ASSEMBLE...) stay on top of the panel
            Transform buttonsPanel = context.parent;
            if (buttonsPanel != null && buttonsPanel.parent == panel.parent && panel.GetSiblingIndex() > buttonsPanel.GetSiblingIndex())
                panel.SetSiblingIndex(buttonsPanel.GetSiblingIndex());

            // Top left corner below the bottom buttons with room for their hover labels, in line with the left buttons,
            // plus wherever the user dragged it (stored in the panel's own units so it survives resolution changes)
            float gap = 20f * panel.lossyScale.y;
            Vector2 offset = TraderModdingConfig.BuildCostPanelOffset.Value;
            panel.position = new Vector3(contextCorners[0].x + offset.x * panel.lossyScale.x,
                bottomCorners[0].y - gap + offset.y * panel.lossyScale.y, panel.position.z);
        }
    }

    internal class BuildCostPanelDrag : MonoBehaviour, IBeginDragHandler, IDragHandler, IEndDragHandler, IPointerClickHandler
    {
        public EditBuildScreen screen;
        Vector3 grabOffset;

        RectTransform Panel => Globals.buildCostPanelGO != null ? Globals.buildCostPanelGO.GetComponent<RectTransform>() : null;

        bool ToWorld(PointerEventData eventData, out Vector3 world)
        {
            world = Vector3.zero;
            RectTransform panel = Panel;
            return panel != null && RectTransformUtility.ScreenPointToWorldPointInRectangle(
                (RectTransform)panel.parent, eventData.position, eventData.pressEventCamera, out world);
        }

        public void OnBeginDrag(PointerEventData eventData)
        {
            if (ToWorld(eventData, out Vector3 world))
                grabOffset = Panel.position - world;
        }

        public void OnDrag(PointerEventData eventData)
        {
            if (!ToWorld(eventData, out Vector3 world)) return;
            RectTransform panel = Panel;
            panel.position = new Vector3(world.x + grabOffset.x, world.y + grabOffset.y, panel.position.z);
        }

        public void OnEndDrag(PointerEventData eventData)
        {
            RectTransform panel = Panel;
            if (panel == null) return;
            // Back out the offset from the default spot
            Vector2 old = TraderModdingConfig.BuildCostPanelOffset.Value;
            Vector3 current = panel.position;
            TraderModdingConfig.BuildCostPanelOffset.Value = Vector2.zero;
            BuildCostPanelStyle.PlaceBuildCostPanel(screen);
            Vector3 home = panel.position;
            Vector2 offset = new Vector2((current.x - home.x) / panel.lossyScale.x, (current.y - home.y) / panel.lossyScale.y);
            TraderModdingConfig.BuildCostPanelOffset.Value = offset;
            panel.position = current;
        }

        public void OnPointerClick(PointerEventData eventData)
        {
            if (eventData.clickCount < 2) return;
            TraderModdingConfig.BuildCostPanelOffset.Value = Vector2.zero;
            BuildCostPanelStyle.PlaceBuildCostPanel(screen);
        }
    }
}
