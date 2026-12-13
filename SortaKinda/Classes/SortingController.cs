using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using Dalamud.Game.Agent;
using Dalamud.Game.Agent.AgentArgTypes;
using Dalamud.Game.Inventory;
using Dalamud.Game.Inventory.InventoryEventArgTypes;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.UI;
using FFXIVClientStructs.FFXIV.Client.UI.Agent;
using FFXIVClientStructs.FFXIV.Client.UI.Misc;
using SortaKinda.Configuration;
using AgentId = Dalamud.Game.Agent.AgentId;

namespace SortaKinda.Classes;

public unsafe class SortingController : IDisposable {

	private Task? sortingTask;

	public SortingController() {
		IGameInventory.Get().InventoryChanged += InventoryChanged;
		IClientState.Get().ClassJobChanged += JobChanged;
		IClientState.Get().TerritoryChanged += TerritoryChanged;
		IAgentLifecycle.Get().RegisterListener(AgentEvent.PreReceiveEvent, AgentId.InventoryContext, OnContextMenuEvent);
	}

	public void Dispose() {
		IGameInventory.Get().InventoryChanged -= InventoryChanged;
		IClientState.Get().ClassJobChanged -= JobChanged;
		IClientState.Get().TerritoryChanged -= TerritoryChanged;
		IAgentLifecycle.Get().UnregisterListener(OnContextMenuEvent);
	}

	public void OnLogin() {
		if (System.SystemConfiguration.SortOnLogin) {
			LaunchSortTask();
		}
	}

	private void JobChanged(uint classJobId) {
		if (System.SystemConfiguration.SortOnJobChange) {
			LaunchSortTask();
		}
	}

	private void TerritoryChanged(uint obj) {
		if (System.SystemConfiguration.SortOnZoneChange) {
			LaunchSortTask();
		}
	}

	private void InventoryChanged(IReadOnlyCollection<InventoryEventArgs> events) {
		var config = System.SystemConfiguration;
		var shouldTriggerSort = false;

		foreach (var inventoryEvent in events) {
			shouldTriggerSort |= inventoryEvent.Type switch {
				GameInventoryEvent.Added when config.SortOnItemAdded => true,
				GameInventoryEvent.Removed when config.SortOnItemRemoved => true,
				GameInventoryEvent.Changed when config.SortOnItemChanged => true,
				GameInventoryEvent.Moved when config.SortOnItemMoved => true,
				GameInventoryEvent.Split when config.SortOnItemSplit => true,
				GameInventoryEvent.Merged when config.SortOnItemMerged => true,
				_ => false,
			};
		}

		if (shouldTriggerSort) {
			LaunchSortTask();
		}
	}

	/// <summary>
	/// Replaces the games native context menu action for `Sort`.
	/// Will only replace when there are rulesets defined for the clicked inventory.
	/// </summary>
	private void OnContextMenuEvent(AgentEvent type, AgentArgs args) {
		if (System.CharacterConfiguration is not { } characterConfiguration) return;
		if (args is not AgentReceiveEventArgs receiveEventArgs) return;
		if (receiveEventArgs.EventKind is not (71 or 72)) return;
		if (receiveEventArgs.ValueCount < 2) return;
		if (!receiveEventArgs.AtkValueEnumerable.ElementAt(1).TryGet(out int eventKind)) return;

		//  v17 = Component::GUI::AtkValue_GetInt(&values[1])
		// 	if ( eventKind == 71 || eventKind == 72 )
		// 		v18 = this->EventIds[v17 + 8];
		//	switch ( v18 )
		//		case 40:
		//			Do Inventory Sorting

		var agentContext = AgentInventoryContext.Instance();
		var eventIndex = eventKind + 8;
		var eventId = agentContext->EventIds[eventIndex];

		// Inventory, Retainer, Armoury, Buddy, PremiumBuddy
		if (eventId is not 40) return;

		var targetInventory = agentContext->TargetInventoryId.AdjustedInventoryType;
		var inventories = characterConfiguration.GetInventories(targetInventory);
		if (inventories is null) return;

		var anySlotSetsForInventory = inventories.Values
			.Any(inventory => inventory.SlotSets
				.Any(set => set.InventoryType.AdjustedInventoryType == targetInventory));

		if (!anySlotSetsForInventory) return;

		LaunchSortTask();
		args.PreventOriginal();
		agentContext->Hide();
	}

	/// <summary>
	/// Launches the sorting task, will abort if one is in progress.
	/// </summary>
	public void LaunchSortTask() {
		if (sortingTask is null || sortingTask.IsCompleted) {
			sortingTask = Task.Run(() => PerformSort(InventoryType.RetainerPage1.ActiveRetainerId));
		}
	}

	/// <summary>Sorts configured inventories according to their slot sets.</summary>
	private static void PerformSort(ulong activeRetainerId) {
		var stopwatch = Stopwatch.StartNew();
		if (System.CharacterConfiguration is not { } characterConfig) return;

		var inventoryConfigs = characterConfig.Inventories.AsEnumerable();
		if (activeRetainerId is not 0 && characterConfig.RetainerInventories.TryGetValue(activeRetainerId, out var retainerInventories)) {
			inventoryConfigs = inventoryConfigs.Concat(retainerInventories);
		}

		var configuredInventories = inventoryConfigs.ToList();
		var groupedInventories = configuredInventories
			.Where(config => config.Value.SlotSets.Count is not 0)
			.GroupBy(config => config.Key.AdjustedInventoryType);

		Parallel.ForEach(groupedInventories, inventoryGroup => {
			var inventoryType = inventoryGroup.Key.AdjustedInventoryType;
			if (inventoryType.IsRetainerInventory && inventoryType.ActiveRetainerId != activeRetainerId) return;
			if (!inventoryType.IsAvailable) return;

			ParseSlotMappings(inventoryType, configuredInventories, out var emptyItemSlots, out var validItemSlots, out var unassignedSlots);
			if (inventoryType.IsRetainerInventory && inventoryType.ActiveRetainerId != activeRetainerId) return;

			var slotSets = inventoryGroup
				.SelectMany(config => config.Value.SlotSets)
				.OrderByDescending(slotSet => slotSet.Priority);

			foreach (var slotSet in slotSets) {
				var ruleSet = slotSet.RuleSet;
				if (!ruleSet.IsValid) continue;

				var pageInventory = slotSet.InventoryType;
				var takenItems = GetInventoryWants(validItemSlots, ruleSet, slotSet);
				foreach (var itemSlot in takenItems) validItemSlots.Remove(itemSlot);

				var slots = ruleSet.ReverseFill ? slotSet.SlotIndexes.AsEnumerable().Reverse() : slotSet.SlotIndexes;
				var shouldStop = false;
				foreach (var slot in slots) {
					if (shouldStop) break;
					if (inventoryType.IsRetainerInventory && inventoryType.ActiveRetainerId != activeRetainerId) return;
					if (slot < 0) continue;
					if (slot >= pageInventory.ItemsPerPage) continue;

					var item = pageInventory.GetItem(slot);
					if (item is null) {
						shouldStop = true;
						continue;
					}

					var sorterIndex = pageInventory.GetAdjustedSlotIndex(slot);
					if (takenItems.Count is not 0) {
						var wantedItem = takenItems[0];
						if (wantedItem.VisibleSlotIndex == sorterIndex) {
							takenItems.Remove(wantedItem);
							continue;
						}

						SwapInventorySlots(pageInventory, sorterIndex, wantedItem, emptyItemSlots, validItemSlots, unassignedSlots, takenItems);
						takenItems.Remove(wantedItem);
						continue;
					}

					if (item->ItemId is 0) continue;
					if (emptyItemSlots.Count is not 0) {
						var emptySlot = emptyItemSlots[0];
						SwapInventorySlots(pageInventory, sorterIndex, emptySlot, emptyItemSlots, validItemSlots, unassignedSlots, takenItems);
						emptyItemSlots.Remove(emptySlot);
						continue;
					}

					IChatGui.Get().PrintError($"Failed to move '{item->Name}' from '{slot}' in '{pageInventory}' to an empty slot in {inventoryType.AdjustedName} for {ruleSet.Name}.");
					IChatGui.Get().PrintError($"There needs to be unassigned slots for items to be moved to. Sorting for {ruleSet.Name} has been aborted.", "SortaKinda");
					shouldStop = true;
				}
			}

			if (!System.SystemConfiguration.EnableUnassignedOrdering) return;

			validItemSlots.Sort(System.SystemConfiguration.UnassignedSlotOrdering.Compare);
			var unassignedItems = validItemSlots.Take(unassignedSlots.Count).ToList();
			foreach (var unassignedSlot in unassignedSlots) {
				if (inventoryType.IsRetainerInventory && inventoryType.ActiveRetainerId != activeRetainerId) return;

				var sorterIndex = unassignedSlot.VisibleSlotIndex;
				if (unassignedItems.Count is 0) continue;

				var wantedItem = unassignedItems[0];
				if (wantedItem.VisibleSlotIndex == sorterIndex) {
					unassignedItems.Remove(wantedItem);
					continue;
				}

				SwapInventorySlots(inventoryType, sorterIndex, wantedItem, emptyItemSlots, validItemSlots, unassignedSlots);
				unassignedItems.Remove(wantedItem);
			}
		});

		IFramework.Get().Run(() => {
			RaptureAtkModule.Instance()->AgentUpdateFlag |= RaptureAtkModule.AgentUpdateFlags.InventoryUpdate;
			ItemOrderModule.Instance()->HasChanges = true;
		});

		IPluginLog.Get().Debug($"Sorting Completed in {stopwatch.Elapsed.TotalMilliseconds:F4} ms");
	}

	/// <summary>
	/// Perform swapping operation, resolving the inventory types for each item.
	/// </summary>
	private static void SwapInventorySlots(InventoryType inventoryType, int currentSlotIndex, ItemSlotInfo targetItem, List<ItemSlotInfo> emptyItemSlots,
		List<ItemSlotInfo> validItemSlots, List<ItemSlotInfo> unassignedSlots, List<ItemSlotInfo>? takenItems = null) {

		var adjustedInventoryType = inventoryType.AdjustedInventoryType;
		var targetSlotIndex = targetItem.VisibleSlotIndex;
		if (targetItem.InventoryType.AdjustedInventoryType != adjustedInventoryType) return;

		var sorter = adjustedInventoryType.InventorySorter;
		if (sorter is null) return;

		if (currentSlotIndex < 0 || currentSlotIndex >= sorter->Items.LongCount || targetSlotIndex < 0 || targetSlotIndex >= sorter->Items.LongCount) return;
		if (currentSlotIndex == targetSlotIndex) return;

		var itemOrderInfoLeft = adjustedInventoryType.GetItemOrderDataAtIndex(currentSlotIndex);
		var itemOrderInfoRight = adjustedInventoryType.GetItemOrderDataAtIndex(targetSlotIndex);
		if (itemOrderInfoLeft is null || itemOrderInfoRight is null) return;

		(*itemOrderInfoLeft, *itemOrderInfoRight) = (*itemOrderInfoRight, *itemOrderInfoLeft);

		UpdateSlotInfoPositions(emptyItemSlots, currentSlotIndex, targetSlotIndex);

		UpdateSlotInfoPositions(validItemSlots, currentSlotIndex, targetSlotIndex);

		if (takenItems is not null) {
			UpdateSlotInfoPositions(takenItems, currentSlotIndex, targetSlotIndex);
		}

		RefreshSlotInfoItems(unassignedSlots, currentSlotIndex, targetSlotIndex);
	}

	private static void UpdateSlotInfoPositions(List<ItemSlotInfo> itemSlots, int currentSlotIndex, int targetSlotIndex) {
		foreach (var itemSlot in itemSlots) {
			if (itemSlot.VisibleSlotIndex == currentSlotIndex) itemSlot.VisibleSlotIndex = targetSlotIndex;
			else if (itemSlot.VisibleSlotIndex == targetSlotIndex) itemSlot.VisibleSlotIndex = currentSlotIndex;
			else continue;

			itemSlot.Item = itemSlot.InventoryType.GetItemAtSorterIndex(itemSlot.VisibleSlotIndex);
		}
	}

	private static void RefreshSlotInfoItems(List<ItemSlotInfo> itemSlots, int firstSlotIndex, int secondSlotIndex) {
		foreach (var itemSlot in itemSlots) {
			if (itemSlot.VisibleSlotIndex != firstSlotIndex && itemSlot.VisibleSlotIndex != secondSlotIndex) continue;

			itemSlot.Item = itemSlot.InventoryType.GetItemAtSorterIndex(itemSlot.VisibleSlotIndex);
		}
	}

	/// <summary>
	/// Parses a real inventory to figure out which slots have real items, and which slots are empty.
	/// </summary>
	/// <param name="adjustedInventoryType">The real inventory type to parse.</param>
	/// <param name="inventoryConfigs">list of all inventory configs to resolve to this inventory.</param>
	/// <param name="emptyItemSlots">List of Visible Slot Indexes that have no item.</param>
	/// <param name="validItemSlots">List of Visible Slot Indexes with valid items.</param>
	/// <param name="unassignedSlots">List of Visible Slot Indexes slots that have no rule sets.</param>
	private static void ParseSlotMappings(InventoryType adjustedInventoryType, List<KeyValuePair<InventoryType, InventoryConfig>> inventoryConfigs,
		out List<ItemSlotInfo> emptyItemSlots, out List<ItemSlotInfo> validItemSlots, out List<ItemSlotInfo> unassignedSlots) {

		emptyItemSlots = [];
		validItemSlots = [];
		unassignedSlots = [];

		var inventorySorter = adjustedInventoryType.InventorySorter;
		if (inventorySorter is null) return;
		var unsortedSlots = GetUnsortedSlotsForInventory(adjustedInventoryType, inventoryConfigs);

		foreach (var (index, _) in inventorySorter->Items.Index()) {
			if (unsortedSlots.Contains(index)) continue;

			var item = inventorySorter->GetInventoryItem(index);
			if (item is null) continue;

			var isEmptySlot = item->ItemId is 0;
			var isReservedSlot = IsSlotReserved(adjustedInventoryType, index, inventoryConfigs);

			// Mark this slot as available for filling with unwanted items
			if (isEmptySlot && !isReservedSlot) {
				emptyItemSlots.Add(new ItemSlotInfo(index, item, adjustedInventoryType));
			}

			// Mark this slot has having an item
			if (!isEmptySlot) {
				validItemSlots.Add(new ItemSlotInfo(index, item, adjustedInventoryType));
			}

			// Mark this slot as being rule-less
			if (!isReservedSlot) {
				unassignedSlots.Add(new ItemSlotInfo(index, item, adjustedInventoryType));
			}
		}

	}

	/// <summary>
	/// Checks each config to see if this real-slot is reserved for any slot set.
	/// </summary>
	/// <param name="realInventoryType">The Inventory Sorter Type</param>
	/// <param name="inventorySlot">The real-sorter slot index</param>
	/// <param name="inventoryConfigs">list of all inventory configs to resolve to this inventory.</param>
	/// <returns>True if the slot is wanted by any slot set.</returns>
	private static bool IsSlotReserved(InventoryType realInventoryType, int inventorySlot, List<KeyValuePair<InventoryType, InventoryConfig>> inventoryConfigs) {
		foreach (var (inventoryType, inventoryConfig) in inventoryConfigs) {
			if (inventoryType.AdjustedInventoryType != realInventoryType) continue;

			foreach (var slotSet in inventoryConfig.SlotSets) {
				foreach (var slot in slotSet.SlotIndexes) {
					if (inventorySlot == inventoryType.GetAdjustedSlotIndex(slot)) return true;
				}
			}
		}

		return false;
	}

	private static HashSet<int> GetUnsortedSlotsForInventory(InventoryType realInventoryType, List<KeyValuePair<InventoryType, InventoryConfig>> inventoryConfigs) {
		var unsortedSlots = new HashSet<int>();
		foreach (var (inventoryType, inventoryConfig) in inventoryConfigs) {
			if (inventoryType.AdjustedInventoryType != realInventoryType) continue;

			foreach (var slotSet in inventoryConfig.SlotSets) {
				if (slotSet.RuleSetId != SlotSet.IgnoreSlotsId) continue;

				foreach (var slot in slotSet.SlotIndexes) {
					unsortedSlots.Add(inventoryType.GetAdjustedSlotIndex(slot));
				}
			}
		}

		return unsortedSlots;
	}

	/// <summary>
	/// Gets a list of items that this slot set and ruleset wants.
	/// </summary>
	/// <param name="validItemSlots">Items to take from, this is mutated.</param>
	/// <param name="ruleSet"></param>
	/// <param name="slotSet"></param>
	/// <returns></returns>
	private static List<ItemSlotInfo> GetInventoryWants(List<ItemSlotInfo> validItemSlots, RuleSet ruleSet, SlotSet slotSet) {
		List<ItemSlotInfo> wantedItemSlots = [];

		foreach (var itemSlot in validItemSlots) {
			if (!ruleSet.IsItemAllowed(itemSlot.Item)) continue;

			wantedItemSlots.Add(itemSlot);
		}

		// Sort the items we want, so that the ones we take are ordered correctly.
		wantedItemSlots.Sort(ruleSet.Comparison);

		return [
			.. wantedItemSlots.Take(slotSet.SlotIndexes.Count),
		];
	}
}