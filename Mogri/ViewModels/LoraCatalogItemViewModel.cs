using CommunityToolkit.Mvvm.ComponentModel;
using Mogri.Enums;
using Mogri.Helpers;
using Mogri.Interfaces.ViewModels;

namespace Mogri.ViewModels;

/// <summary>
/// Wraps an <see cref="ILoraViewModel"/> with split path labels, optional metadata badge, and selection state for the Browse list.
/// </summary>
public partial class LoraCatalogItemViewModel : BaseViewModel, ILoraCatalogItemViewModel
{
    public ILoraViewModel Lora { get; private set; } = null!;

    public string Name => Lora.Name;

    public string Alias => Lora.Alias;

    public string Title { get; private set; } = string.Empty;

    public string? FolderSubtitle { get; private set; }

    public bool HasFolderSubtitle => !string.IsNullOrWhiteSpace(FolderSubtitle);

    public string? MetadataBadgeText { get; private set; }

    public bool HasMetadataBadge => !string.IsNullOrWhiteSpace(MetadataBadgeText);

    public bool IsUnknownBaseModel => Lora.BaseModel == LoraBaseModel.Unknown;

    [ObservableProperty]
    public partial bool IsSelected { get; set; }

    public LoraCatalogItemViewModel()
    {
    }

    public LoraCatalogItemViewModel(
        ILoraViewModel lora,
        bool supportsLoraMetadata,
        bool showAllLoras,
        bool isSelected)
    {
        InitWith(lora, supportsLoraMetadata, showAllLoras, isSelected);
    }

    public void InitWith(
        ILoraViewModel lora,
        bool supportsLoraMetadata,
        bool showAllLoras,
        bool isSelected)
    {
        Lora = lora ?? throw new ArgumentNullException(nameof(lora));

        var displaySource = string.IsNullOrWhiteSpace(lora.Alias) ? lora.Name : lora.Alias;
        var (title, subtitle) = SearchableOptionHelper.SplitDisplayPath(displaySource);
        Title = string.IsNullOrWhiteSpace(title) ? lora.Name : title;
        FolderSubtitle = subtitle;
        OnPropertyChanged(nameof(Lora));
        OnPropertyChanged(nameof(Name));
        OnPropertyChanged(nameof(Alias));
        OnPropertyChanged(nameof(Title));
        OnPropertyChanged(nameof(FolderSubtitle));
        OnPropertyChanged(nameof(HasFolderSubtitle));

        MetadataBadgeText = resolveMetadataBadge(lora.BaseModel, supportsLoraMetadata, showAllLoras);
        OnPropertyChanged(nameof(MetadataBadgeText));
        OnPropertyChanged(nameof(HasMetadataBadge));
        OnPropertyChanged(nameof(IsUnknownBaseModel));
        IsSelected = isSelected;
    }

    private static string? resolveMetadataBadge(LoraBaseModel baseModel, bool supportsLoraMetadata, bool showAllLoras)
    {
        if (!supportsLoraMetadata)
        {
            return null;
        }

        if (baseModel == LoraBaseModel.Unknown)
        {
            return "Unknown";
        }

        return showAllLoras ? LoraBaseModelHelper.GetDisplayName(baseModel) : null;
    }
}
