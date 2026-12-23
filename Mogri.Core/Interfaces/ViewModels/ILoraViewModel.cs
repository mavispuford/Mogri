using Mogri.Enums;

namespace Mogri.Interfaces.ViewModels;

/// <summary>
/// Represents a selectable LoRA entry and its configured strength.
/// </summary>
public interface ILoraViewModel : IBaseViewModel
{
    string Name { get; }

    string Alias { get; }

    string PickerDisplayName { get; }

    double Strength { get; set; }

    LoraBaseModel BaseModel { get; set; }
}
