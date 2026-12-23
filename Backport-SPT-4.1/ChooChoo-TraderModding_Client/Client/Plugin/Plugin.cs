using BepInEx;
using BepInEx.Logging;
using EFT.UI;
using ModdingStats;
using TraderModding.Config;

namespace TraderModding
{
	[BepInPlugin("com.choochoo.tradermodding", "Choo² Trader Modding", "3.0.0")]
	// Load after UI Fixes when it's there, so we can see whether it already fixes the "weapon is built" check
	[BepInDependency("com.tyfon.uifixes", BepInDependency.DependencyFlags.SoftDependency)]
	public class TraderModdingPlugin : BaseUnityPlugin
	{
		private void Awake()
		{
			ModLog.bepInEx = Logger;
			TraderModdingConfig.InitConfig(Config);

            new EditBuildScreenPatch().Enable();
			new EditBuildScreenShowPatch().Enable();
			new EditBuildScreenClosePatch().Enable();
			new EditBuildScreenAssembledWeaponPatch().Enable();
			new EditBuildScreenMakeRoomPatch().Enable();
			new MissingPartsPatch().Enable();
			new FindWeaponBodyPatch().Enable();
			new BlockedPartPatch().Enable();
			new AssemblerBuildPatch().Enable();
			new AssemblerPlacePartsPatch().Enable();
			if (!WeaponAlreadyBuiltPatch.UIFixesHasIt())
				new WeaponAlreadyBuiltPatch().Enable();
			new EditBuildScreenUpdateItemBodyPatch().Enable();
			new DropDownPatch().Enable();
			new DropDownPatchDeleteOverlays().Enable();
			new ModdingScreenSlotViewPatch().Enable();
			new WeaponUpdatePatch().Enable();

			// After spawning all icons, refresh build cost
			new ItemObserveScreenRefreshIconsPatch().Enable();

			// Zoom in / out
			new ItemObserveScreenPatch().Enable();
			new WeaponPreviewZoomPatch().Enable();

			// Stats when hovering parts (what used to need Modding Stats Helper)
			StatsTooltip.Init(Config, "8. Stats Tooltip", ModLog.Error, ModCompat.OldStatsHelperInstalled);
        }
	}

	// The game's console is gone after a restart, the BepInEx log is what ends up in bug reports. So both.
	internal static class ModLog
	{
		public static ManualLogSource? bepInEx;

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
