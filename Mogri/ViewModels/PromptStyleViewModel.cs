using CommunityToolkit.Mvvm.ComponentModel;
using Mogri.Interfaces.ViewModels;
using Mogri.ViewModels;

namespace Mogri.ViewModels;

public partial class PromptStyleViewModel : BaseViewModel, IPromptStyleViewModel
{
    [ObservableProperty]
    public partial object? EntityId { get; set; }

    [ObservableProperty]
    public partial string Name { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string Prompt { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string NegativePrompt { get; set; } = string.Empty;
}
