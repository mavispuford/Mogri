using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Mogri.Enums;
using Mogri.Interfaces.Services;
using Mogri.Interfaces.ViewModels.Popups;
using Mogri.Models;

namespace Mogri.ViewModels;

/// <summary>
/// ViewModel for <c>CanvasSendModePopup</c>, explaining how each <see cref="CanvasUseMode"/> sends canvas layers to Img2Img.
/// </summary>
public partial class CanvasSendModePopupViewModel : PopupBaseViewModel, ICanvasSendModePopupViewModel
{
    private const string DefaultTitle = "Send Canvas As";
    private const string DefaultSubtitle = "Choose how your canvas layers are sent to Img2Img.";
    private const string SnipSubtitle = "Choose how your snipped selection is sent to Img2Img.";

    [ObservableProperty]
    public partial string Title { get; set; } = DefaultTitle;

    [ObservableProperty]
    public partial string Subtitle { get; set; } = DefaultSubtitle;

    public IReadOnlyList<CanvasSendModeOption> Options { get; } =
    [
        new()
        {
            Mode = CanvasUseMode.Inpaint,
            Title = "Paint & Mask (Inpaint)",
            Description = "Regenerate only the painted area, guided by your painted colors.",
            PayloadSummary = "Source: Image + Paint • Mask: Painted area",
            IconGlyph = "\ue3f3",
            IsDefault = true
        },
        new()
        {
            Mode = CanvasUseMode.PaintOnly,
            Title = "Paint Only (Img2Img)",
            Description = "Blend your painted edits across the whole image with no mask.",
            PayloadSummary = "Source: Image + Paint • Mask: None",
            IconGlyph = "\ue3ae"
        },
        new()
        {
            Mode = CanvasUseMode.MaskOnly,
            Title = "Mask Only (Inpaint)",
            Description = "Regenerate the painted area from the original image, ignoring paint colors.",
            PayloadSummary = "Source: Base image • Mask: Painted area",
            IconGlyph = "\ue997"
        },
        new()
        {
            Mode = CanvasUseMode.ImageOnly,
            Title = "Base Image Only",
            Description = "Send the original canvas image without your paint strokes or mask.",
            PayloadSummary = "Source: Base image • Mask: None",
            IconGlyph = "\ue43e"
        }
    ];

    public CanvasSendModePopupViewModel(IPopupService popupService)
        : base(popupService)
    {
    }

    public override void ApplyQueryAttributes(IDictionary<string, object> query)
    {
        base.ApplyQueryAttributes(query);

        Title = query.TryGetValue(NavigationParams.OptionTitle, out var titleParam) &&
                titleParam is string title &&
                !string.IsNullOrWhiteSpace(title)
            ? title
            : DefaultTitle;

        var isSnip = query.TryGetValue(NavigationParams.IsBoundingBoxSnip, out var isSnipParam) &&
                     isSnipParam is true;

        Subtitle = isSnip ? SnipSubtitle : DefaultSubtitle;
    }

    [RelayCommand]
    private async Task SelectModeAsync(CanvasSendModeOption? option)
    {
        if (option == null)
        {
            return;
        }

        await ClosePopupAsync(option.Mode);
    }

    [RelayCommand]
    private async Task CancelAsync()
    {
        await ClosePopupAsync(null);
    }
}
