using CommunityToolkit.Mvvm.Input;

namespace Mogri.Interfaces.ViewModels;

/// <summary>
/// Represents an active LoRA on the Selected tab with decoupled slider and numeric entry strength bindings.
/// </summary>
public interface ISelectedLoraItemViewModel : IBaseViewModel
{
    ILoraViewModel Lora { get; }

    string Name { get; }

    string Title { get; }

    string? FolderSubtitle { get; }

    bool HasFolderSubtitle { get; }

    double SliderMinimum { get; }

    double SliderMaximum { get; }

    double Strength { get; set; }

    string StrengthText { get; set; }

    double SliderStrength { get; set; }

    bool IsOutOfSliderRange { get; }

    IRelayCommand CommitStrengthTextCommand { get; }

    void InitWith(ILoraViewModel lora);
}
