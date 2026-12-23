using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Diz.LanguageExtensions;
using EFT;
using EFT.InventoryLogic;
using HarmonyLib;
using SPT.Reflection.Patching;

namespace TraderModding
{
    // The assembler only knows a slot by its name and the type of its parent, so the slots of two identical rails look the
    // same to it. With a laser on one of them it moves that laser to the other one, and back again the next time.
    // It also gives up without a word when two parts have to trade places, none of the two slots is ever free.
    // So the parts get placed by the full slot path here. UI Fixes makes the paths longer too, but can't trade places either.
    public class AssemblerBuildPatch : ModulePatch
    {
        // The assembler runs on a background thread
        [ThreadStatic] internal static Weapon build;

        protected override MethodBase GetTargetMethod()
        {
            return AccessTools.Method(typeof(WeaponAssembler), nameof(WeaponAssembler.AssembleAsync));
        }

        [PatchPrefix]
        public static void Prefix(Weapon buildWeapon)
        {
            build = buildWeapon;
        }

        [PatchFinalizer]
        public static void Finalizer()
        {
            build = null;
        }
    }

    public class AssemblerPlacePartsPatch : ModulePatch
    {
        class Part
        {
            public Mod mod;
            public string target;
        }

        protected override MethodBase GetTargetMethod()
        {
            return AccessTools.Method(typeof(WeaponAssembler), nameof(WeaponAssembler.AssembleOperationsList));
        }

        [PatchPrefix]
        public static bool Prefix(Item item, List<WeaponAssembler.ModWithSlot> modsWithSlots, ItemController itemController,
            ref IEnumerable<OperationResult<MoveResult>> __result)
        {
            Weapon build = AssemblerBuildPatch.build;
            if (build == null || !(item is Weapon weapon) || !(itemController is InventoryController inventory)) return true;

            List<Slot> slots = build.AllSlots.ToList();
            __result = PlaceParts(weapon, FindTargets(slots, modsWithSlots), inventory);
            return false;
        }

        static List<Part> FindTargets(List<Slot> buildSlots, List<WeaponAssembler.ModWithSlot> modsWithSlots)
        {
            List<Slot> open = buildSlots.Where(slot => slot.ContainedItem is Mod).ToList();
            List<Part> parts = modsWithSlots.Select(mod => new Part { mod = mod.Mod }).ToList();

            // What's in the right spot stays there, the others share what's left
            foreach (Part part in parts)
                Claim(part, open, slot => PathOf(part.mod) == WeaponAlreadyBuiltPatch.SlotPath(slot));
            foreach (Part part in parts)
                if (part.target == null)
                    Claim(part, open, slot => true);
            parts.RemoveAll(part => part.target == null);
            return parts;
        }

        static void Claim(Part part, List<Slot> open, Func<Slot, bool> fits)
        {
            Slot slot = open.Find(s => s.ContainedItem.TemplateId == part.mod.TemplateId && fits(s));
            if (slot == null) return;
            part.target = WeaponAlreadyBuiltPatch.SlotPath(slot);
            open.Remove(slot);
        }

        static string PathOf(Mod mod)
        {
            return mod.Parent?.Container is Slot slot ? WeaponAlreadyBuiltPatch.SlotPath(slot) : null;
        }

        static IEnumerable<OperationResult<MoveResult>> PlaceParts(Weapon weapon, List<Part> parts, InventoryController inventory)
        {
            // Every round places at least one part or takes one off, the limit is just to never hang
            for (int round = 0; round < 2 * parts.Count + 5; round++)
            {
                bool moved = false;
                foreach (Part part in parts)
                {
                    if (PathOf(part.mod) == part.target) continue;
                    Slot slot = weapon.AllSlots.FirstOrDefault(s => s.ContainedItem == null
                        && WeaponAlreadyBuiltPatch.SlotPath(s) == part.target && s.CanAccept(part.mod));
                    if (slot == null) continue;

                    moved = true;
                    var move = ItemManipulator.Move(part.mod, slot.CreateItemAddress(), inventory, false);
                    yield return move;
                    if (move.Failed) yield break;
                }
                if (moved) continue;

                // Two parts in each other's spot: take one off, whatever stays on the sorting table goes to the stash afterwards
                Part blocked = parts.Find(part => PathOf(part.mod) != part.target && part.mod.GetRootItem() == weapon);
                if (blocked == null) yield break;
                var takeOff = ItemManipulator.Move(blocked.mod, inventory.Inventory.SortingTable.Grid.FindLocationForItem(blocked.mod), inventory, false);
                yield return takeOff;
                if (takeOff.Failed) yield break;
            }
        }
    }
}
