using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using EFT;
using EFT.Communications;
using EFT.InventoryLogic;
using EFT.UI;
using SPTushonka.Reflection.Il2Cpp;
using TraderModding.Config;
using UnityEngine;
using Grid = EFT.InventoryLogic.Grid;

namespace TraderModding
{
    // A gun keeps its top left cell when it gets bigger, so assembling fails if something is right next to it or below it.
    // This moves the gun first: a bit to the side if that's enough (at most as many cells as it grows, only in the directions
    // it grows in), otherwise to the closest free spot. Freshly bought parts like to end up right next to it.
    internal static class MakeRoom
    {
        // Address to move the gun to before assembling, null if it can stay (or if it doesn't fit anywhere).
        // nextToIt: it only moves over a bit, false = it goes to another spot
        public static GridItemAddress FindRoom(Weapon body, Weapon build, out Vector2Int shift, out bool nextToIt)
        {
            shift = Vector2Int.zero;
            nextToIt = true;
            if (body == null || build == null || body.PinLockState != EItemPinLockState.Free)
                return null;

            GridItemAddress address = body.CurrentAddress?.TryCast<GridItemAddress>();
            Grid grid = address?.Grid;
            LocationInGrid location = address?.LocationInGrid;
            if (grid == null || location == null)
                return null;

            Vector2Int oldSize = Rotated(body.CalculateCellSize(), location.r);
            // The build is never folded, the gun may be
            Vector2Int newSize = Rotated(body.Foldable != null && body.Foldable.Folded && build.Foldable != null
                ? build.GetSizeAfterFolding(null, build.Foldable, true)
                : build.CalculateCellSize(), location.r);

            Vector2Int growth = Vector2Int.Max(newSize - oldSize, Vector2Int.zero);
            if (growth == Vector2Int.zero)
                return null;

            // It's moved at its old size and grows afterwards, so both have to fit
            Vector2Int needed = Vector2Int.Max(oldSize, newSize);
            var layout = grid.LayoutBuffer;
            int width = grid.GridWidth, height = grid.GridHeight;
            RectInt own = new RectInt(location.x, location.y, oldSize.x, oldSize.y);

            bool Fits(int left, int top)
            {
                if (left < 0 || top < 0) return false;
                if (left + needed.x > width && !grid.CanStretchHorizontally) return false;
                if (top + needed.y > height && !grid.CanStretchVertically) return false;
                for (int y = top; y < Math.Min(top + needed.y, height); y++)
                    for (int x = left; x < Math.Min(left + needed.x, width); x++)
                        if (layout[y * width + x] && !own.Contains(new Vector2Int(x, y)))
                            return false;
                return true;
            }

            if (Fits(location.x, location.y))
                return null;

            // Shortest way first. Left and up are the ones that usually help.
            List<Vector2Int> shifts = new List<Vector2Int>();
            for (int x = -growth.x; x <= growth.x; x++)
                for (int y = -growth.y; y <= growth.y; y++)
                    if (x != 0 || y != 0)
                        shifts.Add(new Vector2Int(x, y));

            Vector2Int? found = Closest(shifts, Fits, location);
            if (found == null)
            {
                nextToIt = false;
                List<Vector2Int> everywhere = new List<Vector2Int>();
                for (int y = 0; y < height; y++)
                    for (int x = 0; x < width; x++)
                        everywhere.Add(new Vector2Int(x - location.x, y - location.y));
                found = Closest(everywhere, Fits, location);
            }
            if (found == null)
                return null;

            shift = found.Value;
            return grid.CreateItemAddress(new LocationInGrid(location.x + shift.x, location.y + shift.y, location.r));
        }

        static Vector2Int? Closest(List<Vector2Int> shifts, Func<int, int, bool> fits, LocationInGrid from)
        {
            foreach (Vector2Int candidate in shifts.OrderBy(s => Math.Abs(s.x) + Math.Abs(s.y)).ThenBy(s => s.x + s.y))
                if (fits(from.x + candidate.x, from.y + candidate.y))
                    return candidate;
            return null;
        }

        public static async Task<bool> Move(Weapon gun, ItemAddress to, InventoryController inventoryController)
        {
            var move = ItemManipulator.Move(gun, to, inventoryController, true);
            if (move.Succeeded && (await inventoryController.TryRunNetworkTransaction(move, null).AsManaged()).Succeed)
                return true;

            ModLog.Warning("[TraderModding] Could not move " + gun.ShortName.Localized() + " to " + to);
            return false;
        }

        public static void Announce(Weapon gun, Vector2Int shift, bool nextToIt)
        {
            List<string> way = new List<string>();
            if (shift.x != 0) way.Add(Math.Abs(shift.x) + (shift.x < 0 ? " left" : " right"));
            if (shift.y != 0) way.Add(Math.Abs(shift.y) + (shift.y < 0 ? " up" : " down"));
            NotificationManager.DisplayMessageNotification("Moved " + TraderModdingUtils.ColorText(gun.ShortName.Localized(), "c4bc89") +
                (nextToIt ? " " + string.Join(", ", way) + " to make room for the new parts"
                    : " to the closest free spot (" + string.Join(", ", way) + "), no room next to it"));
        }

        static Vector2Int Rotated(IntVec2 size, ItemRotation rotation)
        {
            return rotation == ItemRotation.Horizontal ? new Vector2Int(size.X, size.Y) : new Vector2Int(size.Y, size.X);
        }
    }
}
