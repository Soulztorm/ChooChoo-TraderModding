using EFT;
using EFT.InventoryLogic;
using EFT.UI;
using EFT.UI.WeaponModding;
using HarmonyLib;
using System.Collections.Generic;
using System.Reflection;

namespace TraderModding
{
    internal static class FieldInfos
    {
        public static FieldInfo ModdingScreenSlotView_slot = AccessTools.Field(typeof(ModdingScreenSlotView), "_slot");

        // Private fields of EditBuildScreen. Ref accessors are way cheaper than FieldInfo.GetValue for hot paths.
        public static readonly AccessTools.FieldRef<EditBuildScreen, Profile> EditBuildScreen_profile =
            AccessTools.FieldRefAccess<EditBuildScreen, Profile>("_profile");

        // The real weapon body the build will be assembled onto. Changes when the user picks another body
        // or opens a build for a different weapon, so always read it live instead of caching it.
        // The build being edited (protected field of ItemObserveScreen), null when no build is selected
        public static readonly AccessTools.FieldRef<EditBuildScreen, Item> EditBuildScreen_item =
            AccessTools.FieldRefAccess<EditBuildScreen, Item>("Item");

        public static readonly AccessTools.FieldRef<EditBuildScreen, Item[]> EditBuildScreen_acceptableWeaponBodies =
            AccessTools.FieldRefAccess<EditBuildScreen, Item[]>("_acceptableWeaponBodies");

        public static readonly AccessTools.FieldRef<EditBuildScreen, Item> EditBuildScreen_itemBody =
            AccessTools.FieldRefAccess<EditBuildScreen, Item>("_itemBody");

        // Everything in the stash, what the assembler picks from
        public static readonly AccessTools.FieldRef<EditBuildScreen, List<Item>> EditBuildScreen_playerItems =
            AccessTools.FieldRefAccess<EditBuildScreen, List<Item>>("_playerItems");
    }
}
