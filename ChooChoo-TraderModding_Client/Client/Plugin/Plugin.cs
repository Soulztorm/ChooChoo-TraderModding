using BepInEx;
using BepInEx.Logging;
using BepInEx.Unity.IL2CPP;
using EFT.UI;
using SPTushonka.Reflection.Patching;
using ModdingStats;
using TraderModding.Config;

namespace TraderModding
{
	[BepInPlugin("com.choochoo.tradermodding", "Choo² Trader Modding", "3.0.0")]
	[BepInDependency("com.sptushonka.core")]
	public class TraderModdingPlugin : BasePlugin
	{
		public override void Load()
		{
			ModLog.bepInEx = Log;
			TraderModdingConfig.InitConfig(Config);

            new EditBuildScreenPatch().Enable();
			new EditBuildScreenShowPatch().Enable();
			new EditBuildScreenClosePatch().Enable();
			new EditBuildScreenAssembledWeaponPatch().Enable();
			new EditBuildScreenMakeRoomPatch().Enable();
			new MissingPartsPatch().Enable();
			new FindWeaponBodyPatch().Enable();
			new BlockedPartPatch().Enable();
			new EditBuildScreenUpdateItemBodyPatch().Enable();
			new DropDownPatch().Enable();
			new DropDownPatchDeleteOverlays().Enable();
			new ModdingScreenSlotViewPatch().Enable();
			new WeaponUpdatePatch().Enable();

			// After spawning all icons, refresh build cost
			new ItemObserveScreenRefreshIconsPatch().Enable();

			// Zoom in / out
			new ItemObserveScreenPatch().Enable();

			// Stats when hovering parts (what used to need Modding Stats Helper)
			StatsTooltip.Init(Config, "8. Stats Tooltip", ModLog.Error, ModCompat.OldStatsHelperInstalled);

			// Logs which patches are on and which game methods they never reach
			ModulePatch.Summarise("Trader Modding");
        }
	}

	// The game's console is gone after a restart, the BepInEx log is what ends up in bug reports. So both.
	internal static class ModLog
	{
		public static ManualLogSource bepInEx;

		public static void Error(string text)
		{
			bepInEx?.LogError(text);
			ConsoleScreen.LogError(text);
		}

		public static void Warning(string text)
		{
			bepInEx?.LogWarning(text);
			ConsoleScreen.LogWarning(text);
		}
	}
}
