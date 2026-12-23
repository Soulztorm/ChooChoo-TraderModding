using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using EFT;
using EFT.InventoryLogic;
using SPTushonka.Reflection.Il2Cpp;

namespace TraderModding
{
    // The assembler only moves a part when the slot it belongs in is empty. Two parts that have to trade places wait for each
    // other forever: all parts are there, you press Assemble, and nothing happens. This finds the parts that are in the way
    // (just enough to get it going), they go to the stash first and the game puts them back on where they belong.
    internal static class TradePlaces
    {
        // A part while playing it through. No parent and no slot = loose
        class Piece
        {
            public Mod mod; // null = comes from the stash
            public string template;
            public Piece parent;
            public string slot;
            public bool onGun;
            public Target target;
        }

        class Target
        {
            public string template;
            public Target parent;
            public string slot;
            public bool taken;
        }

        public static List<Mod> FindBlocking(Weapon gun, Weapon build)
        {
            List<Mod> blocking = new List<Mod>();
            if (gun == null || build == null)
                return blocking;

            List<Piece> pieces = new List<Piece>();
            AddPieces(gun, null, pieces);
            List<Target> targets = new List<Target>();
            AddTargets(build, null, targets);

            // What's in the right spot stays there, the others share what's left
            foreach (Piece piece in pieces)
                Claim(piece, targets.Find(target => !target.taken && IsAt(piece, target)));
            foreach (Piece piece in pieces)
                if (piece.target == null)
                    Claim(piece, targets.Find(target => !target.taken && target.template == piece.template));

            // Everything in place already, or nothing in the wrong place: nothing can block
            if (!pieces.Any(piece => piece.target != null && !IsAt(piece, piece.target)))
                return blocking;

            // The game takes the parts the build doesn't need off first
            foreach (Piece piece in pieces.Where(piece => piece.target == null).ToList())
            {
                TakeOff(piece);
                foreach (Piece child in pieces.Where(child => child.parent == piece))
                    TakeOff(child);
            }
            pieces.RemoveAll(piece => piece.target == null);

            foreach (Target target in targets)
                if (!target.taken)
                    pieces.Add(new Piece { template = target.template, target = target });

            // Every round places at least one part or takes one off, the limit is just to never hang
            for (int round = 0; round < 2 * pieces.Count + 5; round++)
            {
                List<Piece> misplaced = pieces.Where(piece => !IsAt(piece, piece.target)).ToList();
                if (misplaced.Count == 0)
                    break;

                bool moved = false;
                foreach (Piece piece in misplaced)
                {
                    // Can be right by now, together with the part it's on
                    if (IsAt(piece, piece.target)) continue;
                    if (pieces.Any(other => IsAtSlotOf(other, piece.target))) continue;

                    Piece parent = null;
                    if (piece.target.parent != null)
                    {
                        parent = pieces.Find(other => IsAt(other, piece.target.parent));
                        if (parent == null) continue;
                    }
                    piece.parent = parent;
                    piece.slot = piece.target.slot;
                    piece.onGun = true;
                    moved = true;
                }
                if (moved) continue;

                // Stuck. One that's in the way of another part goes off
                Piece blocked = misplaced.Find(piece => piece.mod != null && piece.onGun && misplaced.Any(other => IsAtSlotOf(piece, other.target)));
                if (blocked == null)
                    break;
                TakeOff(blocked);
                blocking.Add(blocked.mod);
            }
            return blocking;
        }

        // Returns the parts that made it into the stash, with the slot they were in
        public static async Task<List<(Mod mod, ItemAddress from)>> TakeOff(List<Mod> mods, InventoryController inventoryController)
        {
            List<(Mod mod, ItemAddress from)> takenOff = new List<(Mod mod, ItemAddress from)>();
            foreach (Mod mod in mods)
            {
                ItemAddress from = mod.CurrentAddress;
                var move = ItemManipulator.QuickFindAppropriatePlace(mod, inventoryController,
                    ((CompoundItem)inventoryController.Inventory.Stash).AsIl2CppEnumerable(), ItemManipulator.EMoveItemOrder.TryTransfer, true);
                if (move.Succeeded && (await inventoryController.TryRunNetworkTransaction(move, null).AsManaged()).Succeed)
                    takenOff.Add((mod, from));
                else
                    ModLog.Warning("[TraderModding] Could not take off " + mod.ShortName.Localized() + ", it's in the way of another part");
            }
            return takenOff;
        }

        public static async Task PutBack(List<(Mod mod, ItemAddress from)> takenOff, InventoryController inventoryController)
        {
            for (int i = takenOff.Count - 1; i >= 0; i--)
            {
                var move = ItemManipulator.Move(takenOff[i].mod, takenOff[i].from, inventoryController, true);
                if (move.Succeeded)
                    await inventoryController.TryRunNetworkTransaction(move, null).AsManaged();
            }
        }

        static void AddPieces(CompoundItem item, Piece parent, List<Piece> pieces)
        {
            foreach (Slot slot in item.Slots)
            {
                if (!(slot.ContainedItem is Mod mod)) continue;
                Piece piece = new Piece { mod = mod, template = mod.TemplateId.ToString(), parent = parent, slot = slot.ID, onGun = true };
                pieces.Add(piece);
                AddPieces(mod, piece, pieces);
            }
        }

        static void AddTargets(CompoundItem item, Target parent, List<Target> targets)
        {
            foreach (Slot slot in item.Slots)
            {
                if (!(slot.ContainedItem is Mod mod)) continue;
                Target target = new Target { template = mod.TemplateId.ToString(), parent = parent, slot = slot.ID };
                targets.Add(target);
                AddTargets(mod, target, targets);
            }
        }

        static void Claim(Piece piece, Target target)
        {
            if (target == null) return;
            piece.target = target;
            target.taken = true;
        }

        static void TakeOff(Piece piece)
        {
            piece.parent = null;
            piece.slot = null;
            piece.onGun = false;
        }

        static bool IsAt(Piece piece, Target target)
        {
            return piece.template == target.template && IsAtSlotOf(piece, target);
        }

        // Same slot all the way down to the gun, whatever part is in it
        static bool IsAtSlotOf(Piece piece, Target target)
        {
            if (!piece.onGun || piece.slot != target.slot) return false;
            if (piece.parent == null || target.parent == null) return piece.parent == null && target.parent == null;
            return IsAt(piece.parent, target.parent);
        }
    }
}
