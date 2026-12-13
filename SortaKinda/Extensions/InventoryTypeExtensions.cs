using System;
using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.UI.Misc;

namespace SortaKinda.Extensions;

/// <summary>
/// Extensions for InventoryType enum, to get items and information based on which inventory is being used.
/// </summary>
public static unsafe class InventoryTypeExtensions {
	private const int RetainerSlotsPerPage = 25;

	extension(InventoryType inventory) {
		/// <summary>
		/// Get the item stored in the specified visual slot.
		/// </summary>
		/// <param name="slot">Which visual slot to return.</param>
		/// <returns>The inventory item in that slot, will always be non-null, but will have invalid ItemId if empty.</returns>
		public InventoryItem* GetItem(int slot) {
			var index = inventory.GetAdjustedSlotIndex(slot);
			return inventory.GetItemAtSorterIndex(index);
		}

		public InventoryItem* GetItemAtSorterIndex(int index) {
			var sorter = inventory.InventorySorter;
			if (sorter is null || index < 0 || index >= sorter->Items.LongCount) return null;

			return sorter->GetInventoryItem(index);
		}

		public int GetAdjustedSlotIndex(int slot) {
			var sorter = inventory.InventorySorter;
			if (sorter is null) return -1;

			var pageSize = inventory.IsRetainerInventory ? RetainerSlotsPerPage : sorter->ItemsPerPage;
			return slot + pageSize * inventory.PageIndex;
		}

		public bool IsRetainerInventory => inventory switch {
			InventoryType.RetainerPage1 or
			InventoryType.RetainerPage2 or
			InventoryType.RetainerPage3 or
			InventoryType.RetainerPage4 or
			InventoryType.RetainerPage5 or
			InventoryType.RetainerPage6 or
			InventoryType.RetainerPage7 => true,
			_ => false,
		};

		public ulong ActiveRetainerId {
			get {
				if (!inventory.IsRetainerInventory) return 0;

				var itemOrderModule = ItemOrderModule.Instance();
				if (itemOrderModule is null) return 0;
				if (itemOrderModule->ActiveRetainerId is 0) return 0;
				if (itemOrderModule->GetActiveRetainerSorter() is null) return 0;

				return itemOrderModule->ActiveRetainerId;
			}
		}

		public bool IsAvailable {
			get {
				var sorter = inventory.InventorySorter;
				return sorter is not null && sorter->ItemsPerPage > 0;
			}
		}

		public string Name => inventory switch {
			InventoryType.Inventory1 => "Inventory 1",
			InventoryType.Inventory2 => "Inventory 2",
			InventoryType.Inventory3 => "Inventory 3",
			InventoryType.Inventory4 => "Inventory 4",
			InventoryType.ArmoryMainHand => "Main Hand",
			InventoryType.ArmoryOffHand => "Off Hand",
			InventoryType.ArmoryHead => "Head",
			InventoryType.ArmoryBody => "Body",
			InventoryType.ArmoryHands => "Hands",
			InventoryType.ArmoryLegs => "Legs",
			InventoryType.ArmoryFeets => "Feet",
			InventoryType.ArmoryNeck => "Neck",
			InventoryType.ArmoryEar => "Ears",
			InventoryType.ArmoryWrist => "Wrists",
			InventoryType.ArmoryRings => "Rings",
			InventoryType.ArmorySoulCrystal => "Soul Crystal",
			InventoryType.SaddleBag1 => "Saddlebag 1",
			InventoryType.SaddleBag2 => "Saddlebag 2",
			InventoryType.PremiumSaddleBag1 => "Premium Saddlebag 1",
			InventoryType.PremiumSaddleBag2 => "Premium Saddlebag 2",
			InventoryType.RetainerPage1 => "Retainer 1",
			InventoryType.RetainerPage2 => "Retainer 2",
			InventoryType.RetainerPage3 => "Retainer 3",
			InventoryType.RetainerPage4 => "Retainer 4",
			InventoryType.RetainerPage5 => "Retainer 5",
			InventoryType.RetainerPage6 => "Retainer 6",
			InventoryType.RetainerPage7 => "Retainer 7",
			_ => inventory.ToString(),
		};

		public string AdjustedName => inventory.AdjustedInventoryType switch {
			InventoryType.Inventory1 => "Main Inventory",
			InventoryType.Inventory2 => "Main Inventory",
			InventoryType.Inventory3 => "Main Inventory",
			InventoryType.Inventory4 => "Main Inventory",
			InventoryType.SaddleBag1 => "Saddlebag",
			InventoryType.SaddleBag2 => "Saddlebag",
			InventoryType.PremiumSaddleBag1 => "Premium Saddlebag",
			InventoryType.PremiumSaddleBag2 => "Premium Saddlebag",
			InventoryType.RetainerPage1 => "Retainer",
			InventoryType.RetainerPage2 => "Retainer",
			InventoryType.RetainerPage3 => "Retainer",
			InventoryType.RetainerPage4 => "Retainer",
			InventoryType.RetainerPage5 => "Retainer",
			InventoryType.RetainerPage6 => "Retainer",
			InventoryType.RetainerPage7 => "Retainer",
			_ => inventory.Name,
		};

		/// <summary>
		/// Get the item entry for a specific slot, to find what item it's actually referring to.
		/// </summary>
		public ItemOrderModuleSorterItemEntry* GetItemOrderData(int slot) {
			return inventory.GetItemOrderDataAtIndex(inventory.GetAdjustedSlotIndex(slot));
		}

		public ItemOrderModuleSorterItemEntry* GetItemOrderDataAtIndex(int index) {
			var sorter = inventory.InventorySorter;
			if (sorter is null) return null;
			if (index < 0) return null;
			if (index >= sorter->Items.LongCount) return null;

			return sorter->Items[index];
		}

		/// <summary>
		/// How many items there are per page for this inventories' sorter.
		/// </summary>
		public int ItemsPerPage
			=> inventory.IsRetainerInventory ? RetainerSlotsPerPage : inventory.InventorySorter->ItemsPerPage;

		/// <summary>
		/// Gets the Inventory Sorter for this Inventory.
		/// </summary>
		/// <remarks>
		/// The main inventory only has a single InventorySorter,
		/// so we redirect Inventory 2/3/4 to the main Inventory Sorter.
		/// </remarks>
		public ItemOrderModuleSorter* InventorySorter => inventory switch {
			InventoryType.Inventory1 => ItemOrderModule.Instance()->InventorySorter,
			InventoryType.Inventory2 => ItemOrderModule.Instance()->InventorySorter,
			InventoryType.Inventory3 => ItemOrderModule.Instance()->InventorySorter,
			InventoryType.Inventory4 => ItemOrderModule.Instance()->InventorySorter,
			InventoryType.ArmoryMainHand => ItemOrderModule.Instance()->ArmouryMainHandSorter,
			InventoryType.ArmoryOffHand => ItemOrderModule.Instance()->ArmouryOffHandSorter,
			InventoryType.ArmoryHead => ItemOrderModule.Instance()->ArmouryHeadSorter,
			InventoryType.ArmoryBody => ItemOrderModule.Instance()->ArmouryBodySorter,
			InventoryType.ArmoryHands => ItemOrderModule.Instance()->ArmouryHandsSorter,
			InventoryType.ArmoryLegs => ItemOrderModule.Instance()->ArmouryLegsSorter,
			InventoryType.ArmoryFeets => ItemOrderModule.Instance()->ArmouryFeetSorter,
			InventoryType.ArmoryEar => ItemOrderModule.Instance()->ArmouryEarsSorter,
			InventoryType.ArmoryNeck => ItemOrderModule.Instance()->ArmouryNeckSorter,
			InventoryType.ArmoryWrist => ItemOrderModule.Instance()->ArmouryWristsSorter,
			InventoryType.ArmoryRings => ItemOrderModule.Instance()->ArmouryRingsSorter,
			InventoryType.ArmorySoulCrystal => ItemOrderModule.Instance()->ArmourySoulCrystalSorter,
			InventoryType.SaddleBag1 => ItemOrderModule.Instance()->SaddleBagSorter,
			InventoryType.SaddleBag2 => ItemOrderModule.Instance()->SaddleBagSorter,
			InventoryType.PremiumSaddleBag1 => ItemOrderModule.Instance()->PremiumSaddleBagSorter,
			InventoryType.PremiumSaddleBag2 => ItemOrderModule.Instance()->PremiumSaddleBagSorter,
			InventoryType.RetainerPage1 => InventoryType.GetActiveRetainerSorter(),
			InventoryType.RetainerPage2 => InventoryType.GetActiveRetainerSorter(),
			InventoryType.RetainerPage3 => InventoryType.GetActiveRetainerSorter(),
			InventoryType.RetainerPage4 => InventoryType.GetActiveRetainerSorter(),
			InventoryType.RetainerPage5 => InventoryType.GetActiveRetainerSorter(),
			InventoryType.RetainerPage6 => InventoryType.GetActiveRetainerSorter(),
			InventoryType.RetainerPage7 => InventoryType.GetActiveRetainerSorter(),
			_ => throw new Exception($"Type Not Implemented: {inventory}"),
		};

		private static ItemOrderModuleSorter* GetActiveRetainerSorter() {
			var itemOrderModule = ItemOrderModule.Instance();
			if (itemOrderModule is null) return null;
			if (itemOrderModule->ActiveRetainerId is 0) return null;

			return itemOrderModule->GetActiveRetainerSorter();
		}


		private int PageIndex => inventory switch {
			InventoryType.Inventory1 => 0,
			InventoryType.Inventory2 => 1,
			InventoryType.Inventory3 => 2,
			InventoryType.Inventory4 => 3,
			InventoryType.SaddleBag1 => 0,
			InventoryType.SaddleBag2 => 1,
			InventoryType.PremiumSaddleBag1 => 0,
			InventoryType.PremiumSaddleBag2 => 1,
			InventoryType.RetainerPage1 => 0,
			InventoryType.RetainerPage2 => 1,
			InventoryType.RetainerPage3 => 2,
			InventoryType.RetainerPage4 => 3,
			InventoryType.RetainerPage5 => 4,
			InventoryType.RetainerPage6 => 5,
			InventoryType.RetainerPage7 => 6,
			_ => 0,
		};

		/// <summary>
		/// Gets the adjusted inventory for this Inventory,
		/// inventories with inventory manager that are larger than 1 inventory get remapped here.
		/// </summary>
		public InventoryType AdjustedInventoryType => inventory switch {
			InventoryType.Inventory1 => InventoryType.Inventory1,
			InventoryType.Inventory2 => InventoryType.Inventory1,
			InventoryType.Inventory3 => InventoryType.Inventory1,
			InventoryType.Inventory4 => InventoryType.Inventory1,
			InventoryType.SaddleBag1 => InventoryType.SaddleBag1,
			InventoryType.SaddleBag2 => InventoryType.SaddleBag1,
			InventoryType.PremiumSaddleBag1 => InventoryType.PremiumSaddleBag1,
			InventoryType.PremiumSaddleBag2 => InventoryType.PremiumSaddleBag1,
			InventoryType.RetainerPage1 => InventoryType.RetainerPage1,
			InventoryType.RetainerPage2 => InventoryType.RetainerPage1,
			InventoryType.RetainerPage3 => InventoryType.RetainerPage1,
			InventoryType.RetainerPage4 => InventoryType.RetainerPage1,
			InventoryType.RetainerPage5 => InventoryType.RetainerPage1,
			InventoryType.RetainerPage6 => InventoryType.RetainerPage1,
			InventoryType.RetainerPage7 => InventoryType.RetainerPage1,
			_ => inventory,
		};
	}
}