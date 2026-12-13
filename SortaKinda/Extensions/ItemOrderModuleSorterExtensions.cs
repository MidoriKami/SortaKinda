using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.UI.Misc;

namespace SortaKinda.Extensions;

public static unsafe class ItemOrderModuleSorterExtensions {
    extension(ref ItemOrderModuleSorter sorter) {
        public InventoryItem* GetInventoryItem(long slotIndex) {
            if (slotIndex < 0 || sorter.Items.LongCount <= slotIndex) return null;

            var item = sorter.Items[slotIndex].Value;
            if (item == null) return null;

            var inventoryManager = InventoryManager.Instance();
            if (inventoryManager is null) return null;

            var container = inventoryManager->GetInventoryContainer(sorter.InventoryType + item->Page);
            if (container == null) return null;

            return container->GetInventorySlot(item->Slot);
        }
    }
}
