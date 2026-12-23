using System.Reflection;
using SPT.Reflection.Patching;
using EFT.UI;
using HarmonyLib;
using UnityEngine;
using EFT.UI.WeaponModding;

namespace TraderModding
{
    public class ItemObserveScreenPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod()
        {
            return AccessTools.Method(typeof(ItemObserveScreen<EditBuildScreen.EditBuildScreenController, EditBuildScreen>), nameof(ItemObserveScreen<EditBuildScreen.EditBuildScreenController, EditBuildScreen>.Update));
        }

        [PatchPostfix]
        public static void Postfix(ItemObserveScreen<EditBuildScreen.EditBuildScreenController, EditBuildScreen> __instance)
        {
            if (__instance == null)
                return;

            if (Globals.isOnModdingScreen && Config.TraderModdingConfig.MouseWheelZoom.Value)
            {
                WeaponPreview wp = __instance._weaponPreview;
                if (wp != null)
                {
                    if (wp.WeaponPreviewCamera == null)
                        return;

                    Transform transform = wp.WeaponPreviewCamera.transform;

                    if (transform == null)
                        return;

                    // Don't zoom the gun while scrolling through a long dropdown list
                    if (__instance._menu != null && __instance._menu.Open)
                        return;

                    // Alt + wheel cycles the stat labels instead
                    if (Globals.statLabel != null)
                        return;

                    // The wheel scrolls the detach list
                    if (DetachWindow.IsOpen)
                        return;

                    if (Input.mouseScrollDelta.y != 0 && !ModCompat.UIFixesZooms())
                    {
                        float zoomAmount = Input.mouseScrollDelta.y * 0.1f;
                        if (transform.position.z + zoomAmount < -0.05)
                        {
                            transform.Translate(new Vector3(0f, 0f, zoomAmount));
                            __instance.UpdatePositions();
                        }
                    }
                }
            }
        }
    }


    // UI Fixes zooms through this one, it doesn't know when the wheel is ours (Alt + wheel switches the stat, the detach list scrolls)
    public class WeaponPreviewZoomPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod()
        {
            return AccessTools.Method(typeof(WeaponPreview), nameof(WeaponPreview.Zoom));
        }

        [PatchPrefix]
        public static bool Prefix()
        {
            return Globals.statLabel == null && !DetachWindow.IsOpen;
        }
    }


    public class ItemObserveScreenRefreshIconsPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod()
        {
            return AccessTools.Method(typeof(ItemObserveScreen<EditBuildScreen.EditBuildScreenController, EditBuildScreen>), nameof(ItemObserveScreen<EditBuildScreen.EditBuildScreenController, EditBuildScreen>.CreateModSlotViews));
        }

        // Every slot view gets recreated here and re-adds its mod to itemsToBuy / itemsToDetach.
        // Without clearing first, any refresh that didn't go through WeaponUpdate (config changes, toggles, assemble...)
        // stacked duplicates -> doubled build cost and Quick Buy buying the same part twice.
        [PatchPrefix]
        static void Prefix()
        {
            if (!Globals.isOnModdingScreen)
                return;

            TraderModdingUtils.ClearBuyAndDetachItems();

            // The build may have changed, so other parts are left
            if (Globals.script != null)
                Globals.script.UpdateBuildParts();
        }

        [PatchPostfix]
        static void Postfix()
        {
            TraderModdingUtils.UpdateBuildCost();
        }
    }
}
