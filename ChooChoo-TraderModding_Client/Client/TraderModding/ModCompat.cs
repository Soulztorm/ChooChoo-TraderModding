using BepInEx.Configuration;
using BepInEx.Unity.IL2CPP;
using ModdingStats;

namespace TraderModding
{
    // Other mods that do the same things we do. Asked when it matters, not at load, so the load order doesn't.
    internal static class ModCompat
    {
        const string UIFixesGuid = "com.tyfon.uifixes";
        const string UIFixesZoomSetting = "Enable Weapon Preview Zoom";

        // UI Fixes zooms the weapon with the wheel too, both at once would zoom twice per tick
        public static bool UIFixesZooms()
        {
            if (!IL2CPPChainloader.Instance.Plugins.TryGetValue(UIFixesGuid, out var info))
                return false;

            if (info.Instance is BasePlugin plugin)
                foreach (ConfigDefinition definition in plugin.Config.Keys)
                    if (definition.Key == UIFixesZoomSetting)
                        return !(plugin.Config[definition].BoxedValue is bool on) || on;

            // It's there but the setting isn't (renamed?), its zoom is on by default
            return true;
        }

        // Modding Stats Helper 2.0 and up leaves the tooltip to us. Older ones don't know about it, both would add the same stats twice.
        public static bool OldStatsHelperInstalled() => StatsTooltip.IsInstalled(StatsTooltip.HelperGuid, 0, 2);
    }
}
