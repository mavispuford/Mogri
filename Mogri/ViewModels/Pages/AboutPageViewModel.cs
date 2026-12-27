using System;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Maui.ApplicationModel;
using Mogri.Interfaces.Coordinators;
using Mogri.Interfaces.Services;
using Mogri.Interfaces.ViewModels.Pages;

namespace Mogri.ViewModels.Pages;

public partial class AboutPageViewModel : PageViewModel, IAboutPageViewModel
{
    private const string GitHubPageUrl = "https://github.com/mavispuford/Mogri";
    private readonly IToastService _toastService;
    private readonly IClipboardService _clipboardService;
    private readonly IAppInfo _appInfo;

    public AboutPageViewModel(
        ILoadingCoordinator loadingCoordinator,
        IToastService toastService,
        INavigationService navigationService,
        IClipboardService clipboardService,
        IAppInfo appInfo) : base(loadingCoordinator, navigationService)
    {
        _toastService = toastService ?? throw new ArgumentNullException(nameof(toastService));
        _clipboardService = clipboardService ?? throw new ArgumentNullException(nameof(clipboardService));
        _appInfo = appInfo ?? throw new ArgumentNullException(nameof(appInfo));
    }

    public string AppVersion => $"v{_appInfo.VersionString} ({_appInfo.BuildString})";

    [RelayCommand]
    private async Task CopyVersionToClipboard()
    {
        await _clipboardService.SetTextAsync(AppVersion);
        await _toastService.ShowAsync("Copied to clipboard");
    }

    [RelayCommand]
    private Task NavigateToGitHubPage()
    {
        return Browser.Default.OpenAsync(GitHubPageUrl);
    }

    [RelayCommand]
    private Task NavigateToLicensesPage()
    {
        return NavigationService.GoToAsync("LicensesPage");
    }

}