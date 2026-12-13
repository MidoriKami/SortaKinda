using Lumina.Text.ReadOnly;

namespace SortaKinda.Classes;

public record ItemContextData(uint ItemId, string ItemName, uint ItemUiCategoryId, ReadOnlySeString ItemUiCategoryName);
