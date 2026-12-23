using System;
using System.Reflection;
using SPT.Reflection.Patching;
using EFT;
using EFT.Hideout;
using EFT.InventoryLogic;
using EFT.UI;
using HarmonyLib;

namespace TraderModding
{
    // Small things in the build screen that are just broken in the game. UI Fixes has the same fixes,
    // with both installed these find everything in order and do nothing.

    // The game only looks for the weapon among your loose parts, and a weapon is not a part. So "Select weapon" is always
    // off, and a build opened from the Builds tab can't be assembled.
    public class FindWeaponBodyPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod()
        {
            return AccessTools.Method(typeof(EditBuildScreen), nameof(EditBuildScreen.IsAcceptableItem));
        }

        [PatchPostfix]
        public static void Postfix(EditBuildScreen __instance, Item itemToCheck, ref bool __result)
        {
            if (__result || !(itemToCheck is Weapon weapon)) return;

            // Same rules as the game has for parts: not locked, not equipped, not on a rack in the hideout
            var inventory = __instance.InventoryController;
            if (weapon.PinLockState == EItemPinLockState.Locked || weapon.CurrentAddress == null || inventory.IsItemEquipped(weapon)) return;
            foreach (var area in inventory.Inventory.HideoutAreaStashes)
                if (HideoutAreaStashController.IsContainerOfItemIsLocalStash(weapon.CurrentAddress.Container, area.Value))
                    return;

            __result = weapon.CurrentAddress.Container.ParentItem.IsContainer;
        }
    }

    // Picking a part that's blocked by another one took the old part off first, and never put it back
    public class BlockedPartPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod()
        {
            return AccessTools.GetDeclaredMethods(typeof(EditBuildManipulation)).Find(method => method.Name == nameof(EditBuildManipulation.Select));
        }

        [PatchPrefix]
        public static void Prefix(Slot slot, out Item __state)
        {
            __state = slot.ContainedItem;
        }

        [PatchPostfix]
        public static void Postfix(EditBuildManipulation __instance, Slot slot, bool __result, Item __state)
        {
            if (!__result && __state != null && slot.ContainedItem == null)
                ItemManipulator.Add(__state, slot.CreateItemAddress(), __instance.InventoryController, false);
        }
    }
}
