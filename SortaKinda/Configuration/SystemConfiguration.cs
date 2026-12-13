using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using Dalamud.Interface;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.Game;
using SortaKinda.OrderRules;
using SortaKinda.Utilities;

namespace SortaKinda.Configuration;

/// <summary>
/// Primary configuration file that is shared across all characters for controlling general sorting behavior.
/// </summary>
public class SystemConfiguration {
	public int Version = 4;

	public bool SortOnItemAdded = true;
	public bool SortOnItemRemoved = true;
	public bool SortOnItemChanged = false;
	public bool SortOnItemMoved = false;
	public bool SortOnItemMerged = false;
	public bool SortOnItemSplit = false;
	public bool SortOnZoneChange = true;
	public bool SortOnJobChange = true;
	public bool SortOnLogin = true;
	public bool SortOnConfigChange = true;

	public bool EnableSortLogging = false;

	public bool EnableUnassignedOrdering = false;
	public OrderingRuleBase UnassignedSlotOrdering = new AlphabeticalOrdering();

	public bool IsDebugMode = false;

	public List<RuleSet> RuleSets = [];
	public InventoryType LastSelectedInventory = InventoryType.Inventory1;

	public static SystemConfiguration Load() {
		var loadedConfig = Config.LoadConfig<SystemConfiguration>("System.config.json");

		if (loadedConfig.RuleSets.All(ruleSet => ruleSet.RuleSetId != SlotSet.IgnoreSlotsId)) {
			loadedConfig.RuleSets.Add(new RuleSet {
				Name = "Unsorted",
				RuleSetId = SlotSet.IgnoreSlotsId,
				Color = KnownColor.White.Vector(),
			});
		}

		// Remove any invalid filter or orderings.
		foreach (var ruleSet in loadedConfig.RuleSets) {
			ruleSet.FilterRules
				.RemoveAll(filter => !filter.IsValid);

			ruleSet.OrderingRules
			    .RemoveAll(filter => !filter.IsValid);
		}

		return loadedConfig;
	}

	public void Save(bool triggerSort = true) {
		if (SortOnConfigChange && triggerSort) {
			System.SortingController.LaunchSortTask();
		}

		IPluginLog.Get().Debug("Saving System.config.json");
		Config.SaveConfig(this, "System.config.json");
	}
}