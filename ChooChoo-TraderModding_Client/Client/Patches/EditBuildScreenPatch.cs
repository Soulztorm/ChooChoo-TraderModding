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

            var img = Globals.buildCostPanelGO.AddComponent<Image>();
            img.material.mainTexture = Texture2D.whiteTexture;
            img.color = new Color(0.1486f, 0.1565f, 0.1604f, 1) ;

            var rectTransform = Globals.buildCostPanelGO.GetComponent<RectTransform>();
            var dragComponent = Globals.buildCostPanelGO.AddComponent<UIDragComponent>();
            dragComponent.Init(rectTransform, true);

            var contentFitter = Globals.buildCostPanelGO.AddComponent<ContentSizeFitter>();
            contentFitter.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
            contentFitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            var layoutGroup = Globals.buildCostPanelGO.AddComponent<VerticalLayoutGroup>();
            layoutGroup.childAlignment = TextAnchor.MiddleLeft;
            layoutGroup.padding = new RectOffset(7, 7, 5, 5);

            // Scale from the top left
            rectTransform.pivot = new Vector2(0, 1);
            Globals.buildCostPanelGO.transform.position = new Vector3(215, 1014, 0);


            
            
            
            
            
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

            TextMeshProUGUI label = quickbuyButtonWithHint._label;
            // Hover hint (ButtonWithHint only shows the label while hovering), Shift + click also assembles
            Globals.quickbuyLabel = label;
            TraderModdingUtils.UpdateQuickBuyLabel();

            Globals.quickbuyButtonCanvasGroup = quickbuyButton.GetComponent<CanvasGroup>();
            Globals.quickbuyButtonCanvasGroup.alpha = 0.4f;

            
            
            // Get all mods that exist
            ItemFactory itemFactoryClass = Singleton<ItemFactory>.Instance;
            if (itemFactoryClass == null)
                return;

            // Get all mods that exist, should be fine to do it only once when the build screen awakes
            Globals.allmodsGameOrder = itemFactoryClass.CreateAllModsEver();
            Globals.allmodsSorted = (Item[])Globals.allmodsGameOrder.Clone();
            Array.Sort(Globals.allmodsSorted,
                (i2, i1) => String.Compare(i1.LocalizedShortName(), i2.LocalizedShortName(), StringComparison.InvariantCultureIgnoreCase));

            // Create a fake stash to hold a pool of fake available items, we move mods in here when they should show up in the modding screen
            Globals.fakestash = itemFactoryClass.CreateFakeStash();
            Globals.fakestash.Grids[0] = new CornucopiaGrid(Guid.NewGuid().ToString(), 30, 1, true, Array.Empty<ItemFilter>(),  Globals.fakestash);
            Globals.fakestashTraderController = new ItemController( Globals.fakestash, "TraderModdingStash", Guid.NewGuid().ToString(), false);
            
            // Set fake items stack size and lock state to be moved
            foreach (Item item in Globals.allmods)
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
                TextMeshProUGUI weaponName = __instance._weaponName;

                if (weaponName != null)
                {
                    var captionGO = weaponName.gameObject;

                    Globals.buildCostTextGO = GameObject.Instantiate(captionGO, Globals.buildCostPanelGO.transform, false);
                    Globals.buildCostTextGO.name = "BuildCostText";
                    // Text on top, button row below
                    Globals.buildCostTextGO.transform.SetSiblingIndex(0);
                    
                    GameObject.Destroy(Globals.buildCostTextGO.GetComponent<ContentSizeFitter>());

                    var panelText = Globals.buildCostTextGO.GetComponent<TextMeshProUGUI>();
                    panelText.alignment = TMPro.TextAlignmentOptions.TopRight;
                    panelText.fontSize = TraderModdingConfig.BuildCostFontSize.Value;
                    panelText.text = TraderModdingUtils.build_cost_header;
                }
                else
                {
                    ConsoleScreen.LogError("Could not find weapon name gameobject to clone.");
                }
            }

            TraderModdingUtils.ClearBuyAndDetachItems();

            Globals.script.RefreshEverything();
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

            if (Globals.buildCostTextGO != null)
            {
                var buildCostText = Globals.buildCostTextGO.GetComponent<TextMeshProUGUI>();
                buildCostText.text = TraderModdingUtils.build_cost_header;
            }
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
}
