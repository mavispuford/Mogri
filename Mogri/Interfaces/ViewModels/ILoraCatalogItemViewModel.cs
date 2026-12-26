namespace Mogri.Interfaces.ViewModels;

/// <summary>
/// Represents a searchable LoRA catalog row displayed on the LoRA Browse tab.
/// </summary>
public interface ILoraCatalogItemViewModel : IBaseViewModel
{
    ILoraViewModel Lora { get; }

    string Name { get; }

    string Alias { get; }

    string Title { get; }

    string? FolderSubtitle { get; }

    bool HasFolderSubtitle { get; }

    string? MetadataBadgeText { get; }

    bool HasMetadataBadge { get; }

    bool IsUnknownBaseModel { get; }

    bool IsSelected { get; set; }

    void InitWith(ILoraViewModel lora, bool supportsLoraMetadata, bool showAllLoras, bool isSelected);
}
