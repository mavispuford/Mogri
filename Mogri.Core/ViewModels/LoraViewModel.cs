using System.Text.Json.Serialization;
using CommunityToolkit.Mvvm.ComponentModel;
using Mogri.Enums;
using Mogri.Interfaces.ViewModels;

namespace Mogri.ViewModels;

/// <summary>
/// Default ViewModel implementation for a selectable LoRA entry.
/// </summary>
public partial class LoraViewModel : BaseViewModel, ILoraViewModel
{
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PickerDisplayName))]
    public partial string Alias { get; set; }

    [ObservableProperty]
    public partial string Name { get; set; }

    [ObservableProperty]
    public partial double Strength { get; set; } = 1d;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PickerDisplayName))]
    [property: JsonIgnore]
    public partial LoraBaseModel BaseModel { get; set; } = LoraBaseModel.Unknown;

    [JsonIgnore]
    public string PickerDisplayName => BaseModel == LoraBaseModel.Unknown
        ? $"{Alias} (Unknown)"
        : Alias;
}
