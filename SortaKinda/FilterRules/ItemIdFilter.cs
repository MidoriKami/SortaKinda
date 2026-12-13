using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Numerics;
using System.Text.Json.Serialization;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Components;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Utility.Raii;
using FFXIVClientStructs.FFXIV.Client.Game;

namespace SortaKinda.FilterRules;

public class ItemIdFilter : FilteringRuleBase, IJsonOnDeserialized {
	public override string Label
		=> "Item Id";

	// Unless the user already used this field, don't use it anymore.
	// This basically lets us migrate to ItemIds[] without needing to actually specify migration.
	[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
	public uint ItemId;

	public List<uint> ItemIds = [];

	private string newItemId = string.Empty;

	public override bool HasConfiguration
		=> true;

	public override void DrawConfiguration() {
		DrawItemIdInputChild();
		DrawItemIdListChild();
	}

	private void DrawItemIdInputChild() {
		var childSize = new Vector2(ImGui.GetContentRegionAvail().X, 22.0f * ImGuiHelpers.GlobalScale);
		using var child = ImRaii.Child("InputItemId", childSize);
		if (!child) return;

		ImGui.SetNextItemWidth(ImGui.GetContentRegionAvail().X - 22.0f * ImGuiHelpers.GlobalScale - ImGui.GetStyle().ItemSpacing.X);
		ImGui.InputTextWithHint("##NewItemId", "Item ID", ref newItemId, flags: ImGuiInputTextFlags.AutoSelectAll);

		var itemIdDeactivatedAfterEdit = ImGui.IsItemDeactivatedAfterEdit();
		var canAddItemId = uint.TryParse(newItemId, out var itemId) && itemId is not 0 && !ItemIds.Contains(itemId);

		ImGui.SameLine();

		using (ImRaii.Disabled(!canAddItemId)) {
			if (ImGuiComponents.IconButton(FontAwesomeIcon.Plus, ImGui.GetContentRegionAvail() / ImGuiHelpers.GlobalScale) || (itemIdDeactivatedAfterEdit && canAddItemId)) {
				ItemIds.Add(itemId);
				newItemId = string.Empty;
				System.SystemConfiguration.Save();
			}
		}
	}

	private void DrawItemIdListChild() {
		using var child = ImRaii.Child("CurrentItemIds", ImGui.GetContentRegionAvail());
		if (!child) return;

		var removeIndex = -1;
		foreach (var (index, existingItemId) in ItemIds.Index()) {
			using var id = ImRaii.PushId(index);
			if (ImGuiComponents.IconButton(FontAwesomeIcon.Trash)) {
				removeIndex = index;
			}

			ImGui.SameLine();
			ImGui.AlignTextToFramePadding();
			ImGui.Text(existingItemId.ToString(CultureInfo.InvariantCulture));
		}

		if (removeIndex is not -1) {
			ItemIds.RemoveAt(removeIndex);
			System.SystemConfiguration.Save();
		}
	}

	// This performs our migration, if ItemId is non-zero, it's added and set to zero, and then
	// the attribute on ItemId prevents it from being saved afterwards.
	public void OnDeserialized() {
		if (ItemId is 0) return;
		if (!ItemIds.Contains(ItemId)) ItemIds.Add(ItemId);
		ItemId = 0;
	}

	public override bool IsValid
		=> ItemIds.Count > 0 || ItemId is not 0;

	protected override unsafe bool EvaluateItem(InventoryItem* item)
		=> ItemIds.Contains(item->ItemId) || ItemId is not 0 && item->ItemId == ItemId;
}