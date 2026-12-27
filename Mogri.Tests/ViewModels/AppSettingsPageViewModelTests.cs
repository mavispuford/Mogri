using Moq;
using Mogri.Interfaces.Coordinators;
using Mogri.Interfaces.Services;
using Mogri.Models;
using Mogri.ViewModels;
using Xunit;

namespace Mogri.Tests.ViewModels;

public class AppSettingsPageViewModelTests
{
    [Fact]
    public async Task OnNavigatedToAsync_LoadsSettingsForSelectedBackend()
    {
        // Arrange
        var store = CreateDefaultStore();
        var (viewModel, _, _) = CreateViewModel(store, Constants.BackendNames.SdForgeNeo);

        // Act
        await viewModel.OnNavigatedToAsync();

        // Assert
        Assert.Equal("http://forge.local:7860", viewModel.ServerUrl);
        Assert.Equal("Authorization", viewModel.CustomAuthHeaderName);
        Assert.Equal("Bearer forge-secret", viewModel.CustomAuthHeaderValue);
        Assert.True(viewModel.IsServerUrlVisible);
        Assert.False(viewModel.IsComfyCloudSelected);
    }

    [Fact]
    public async Task SelectedBackend_WhenSwitched_PreservesSavedCredentialsAndUnsavedEdits()
    {
        // Arrange
        var store = CreateDefaultStore();
        var (viewModel, _, _) = CreateViewModel(store, Constants.BackendNames.SdForgeNeo);
        await viewModel.OnNavigatedToAsync();

        // Act
        viewModel.ServerUrl = "http://forge-edited.local:7860";
        viewModel.SelectedBackend = Constants.BackendNames.ComfyUi;

        var comfyUrl = viewModel.ServerUrl;
        var comfyHeaderName = viewModel.CustomAuthHeaderName;
        var comfyHeaderValue = viewModel.CustomAuthHeaderValue;

        viewModel.SelectedBackend = Constants.BackendNames.ComfyCloud;
        var cloudApiKey = viewModel.ComfyCloudApiKey;
        var cloudSelectedFlag = viewModel.IsComfyCloudSelected;

        viewModel.SelectedBackend = Constants.BackendNames.SdForgeNeo;

        // Assert
        Assert.Equal("http://comfy.local:8188", comfyUrl);
        Assert.Equal("X-Comfy-Key", comfyHeaderName);
        Assert.Equal("comfy-secret", comfyHeaderValue);
        Assert.Equal("cloud-secret-key", cloudApiKey);
        Assert.True(cloudSelectedFlag);
        Assert.Equal("http://forge-edited.local:7860", viewModel.ServerUrl);
        Assert.Equal("Bearer forge-secret", viewModel.CustomAuthHeaderValue);
    }

    [Fact]
    public async Task ConfirmSettingsCommand_WithInvalidUrl_ShowsAlertAndDoesNotSaveOrNavigate()
    {
        // Arrange
        var store = CreateDefaultStore();
        var (viewModel, popupService, navigationService) = CreateViewModel(store, Constants.BackendNames.SdForgeNeo);
        await viewModel.OnNavigatedToAsync();
        viewModel.ServerUrl = "not-a-valid-url";

        // Act
        await viewModel.ConfirmSettingsCommand.ExecuteAsync(null);

        // Assert
        popupService.Verify(
            service => service.DisplayAlertAsync("Invalid Settings", It.IsAny<string>(), "OK"),
            Times.Once);
        navigationService.Verify(service => service.GoBackAsync(It.IsAny<IDictionary<string, object>>()), Times.Never);
        Assert.Equal("http://forge.local:7860", store[Constants.BackendNames.SdForgeNeo].ServerUrl);
    }

    [Fact]
    public async Task ConfirmSettingsCommand_WithInvalidHeader_ShowsAlertAndDoesNotSaveOrNavigate()
    {
        // Arrange
        var store = CreateDefaultStore();
        var (viewModel, popupService, navigationService) = CreateViewModel(store, Constants.BackendNames.ComfyUi);
        await viewModel.OnNavigatedToAsync();
        viewModel.CustomAuthHeaderName = "Bad Header Name";
        viewModel.CustomAuthHeaderValue = "secret";

        // Act
        await viewModel.ConfirmSettingsCommand.ExecuteAsync(null);

        // Assert
        popupService.Verify(
            service => service.DisplayAlertAsync("Invalid Settings", It.IsAny<string>(), "OK"),
            Times.Once);
        navigationService.Verify(service => service.GoBackAsync(It.IsAny<IDictionary<string, object>>()), Times.Never);
    }

    [Fact]
    public async Task ConfirmSettingsCommand_WhenSwitchingToComfyCloud_PreservesOtherBackendCredentials()
    {
        // Arrange
        var store = CreateDefaultStore();
        var (viewModel, _, navigationService) = CreateViewModel(store, Constants.BackendNames.SdForgeNeo);
        await viewModel.OnNavigatedToAsync();

        viewModel.SelectedBackend = Constants.BackendNames.ComfyCloud;
        viewModel.ComfyCloudApiKey = "updated-cloud-key";

        // Act
        await viewModel.ConfirmSettingsCommand.ExecuteAsync(null);

        // Assert
        Assert.Equal("updated-cloud-key", store[Constants.BackendNames.ComfyCloud].ComfyCloudApiKey);
        Assert.Equal("http://forge.local:7860", store[Constants.BackendNames.SdForgeNeo].ServerUrl);
        Assert.Equal("Bearer forge-secret", store[Constants.BackendNames.SdForgeNeo].AuthHeaderValue);
        Assert.Equal("http://comfy.local:8188", store[Constants.BackendNames.ComfyUi].ServerUrl);
        Assert.Equal("comfy-secret", store[Constants.BackendNames.ComfyUi].AuthHeaderValue);
        navigationService.Verify(
            service => service.GoBackAsync(It.Is<IDictionary<string, object>>(p => p.ContainsKey(NavigationParams.ForceReinitialize))),
            Times.Once);
    }

    [Fact]
    public async Task ResetValuesCommand_WhenConfirmed_ClearsOnlySelectedBackend()
    {
        // Arrange
        var store = CreateDefaultStore();
        var (viewModel, popupService, _) = CreateViewModel(store, Constants.BackendNames.ComfyUi);
        popupService
            .Setup(service => service.DisplayAlertAsync(
                "Confirm Reset",
                It.Is<string>(msg => msg.Contains(Constants.BackendNames.ComfyUi, StringComparison.Ordinal)),
                "RESET",
                "Cancel"))
            .ReturnsAsync(true);

        await viewModel.OnNavigatedToAsync();

        // Act
        await viewModel.ResetValuesCommand.ExecuteAsync(null);
        await viewModel.ConfirmSettingsCommand.ExecuteAsync(null);

        // Assert
        Assert.Equal(string.Empty, store[Constants.BackendNames.ComfyUi].ServerUrl);
        Assert.Equal(string.Empty, store[Constants.BackendNames.ComfyUi].AuthHeaderName);
        Assert.Equal(string.Empty, store[Constants.BackendNames.ComfyUi].AuthHeaderValue);
        Assert.Equal("http://forge.local:7860", store[Constants.BackendNames.SdForgeNeo].ServerUrl);
        Assert.Equal("cloud-secret-key", store[Constants.BackendNames.ComfyCloud].ComfyCloudApiKey);
    }

    [Fact]
    public async Task CancelCommand_DiscardsEditsAndNavigatesBack()
    {
        // Arrange
        var store = CreateDefaultStore();
        var (viewModel, _, navigationService) = CreateViewModel(store, Constants.BackendNames.SdForgeNeo);
        await viewModel.OnNavigatedToAsync();
        viewModel.ServerUrl = "http://changed.local:7860";

        // Act
        await viewModel.CancelCommand.ExecuteAsync(null);

        // Assert
        Assert.Equal("http://forge.local:7860", store[Constants.BackendNames.SdForgeNeo].ServerUrl);
        navigationService.Verify(service => service.GoBackAsync(), Times.Once);
    }

    [Fact]
    public async Task OnBackButtonPressed_DiscardsEditsAndCancels()
    {
        // Arrange
        var store = CreateDefaultStore();
        var (viewModel, _, navigationService) = CreateViewModel(store, Constants.BackendNames.SdForgeNeo);
        await viewModel.OnNavigatedToAsync();
        viewModel.ServerUrl = "http://unsaved.local:7860";

        // Act
        var handled = viewModel.OnBackButtonPressed();

        // Assert
        Assert.True(handled);
        Assert.Equal("http://forge.local:7860", store[Constants.BackendNames.SdForgeNeo].ServerUrl);
        navigationService.Verify(service => service.GoBackAsync(), Times.Once);
        navigationService.Verify(service => service.GoBackAsync(It.IsAny<IDictionary<string, object>>()), Times.Never);
    }

    [Fact]
    public async Task TestConnectionCommand_WithUnsavedValidSettings_TestsWithoutSavingAndShowsSuccess()
    {
        // Arrange
        var store = CreateDefaultStore();
        BackendConnectionSettings? testedSettings = null;
        var backendMock = new Mock<IImageGenerationBackend>();
        backendMock.SetupGet(b => b.Name).Returns(Constants.BackendNames.SdForgeNeo);
        backendMock
            .Setup(b => b.TestConnectionAsync(It.IsAny<BackendConnectionSettings>(), It.IsAny<CancellationToken>()))
            .Callback<BackendConnectionSettings, CancellationToken>((settings, _) => testedSettings = settings)
            .ReturnsAsync(BackendConnectionTestResult.Success($"Connected to {Constants.BackendNames.SdForgeNeo}."));

        var (viewModel, _, _) = CreateViewModel(store, Constants.BackendNames.SdForgeNeo, forgeBackendOverride: backendMock.Object);
        await viewModel.OnNavigatedToAsync();
        viewModel.ServerUrl = "http://unsaved.local:7860";

        // Act
        await viewModel.TestConnectionCommand.ExecuteAsync(null);

        // Assert
        Assert.NotNull(testedSettings);
        Assert.Equal("http://unsaved.local:7860", testedSettings!.ServerUrl);
        Assert.Equal("http://forge.local:7860", store[Constants.BackendNames.SdForgeNeo].ServerUrl);
        Assert.True(viewModel.HasConnectionTestResult);
        Assert.True(viewModel.IsConnectionTestSuccess);
        Assert.Equal($"Connected to {Constants.BackendNames.SdForgeNeo}.", viewModel.ConnectionTestMessage);
    }

    [Fact]
    public async Task TestConnectionCommand_WhenBackendFails_ShowsFailureMessage()
    {
        // Arrange
        var store = CreateDefaultStore();
        var backendMock = new Mock<IImageGenerationBackend>();
        backendMock.SetupGet(b => b.Name).Returns(Constants.BackendNames.SdForgeNeo);
        backendMock
            .Setup(b => b.TestConnectionAsync(It.IsAny<BackendConnectionSettings>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(BackendConnectionTestResult.Failure("Connection timed out."));

        var (viewModel, _, _) = CreateViewModel(store, Constants.BackendNames.SdForgeNeo, forgeBackendOverride: backendMock.Object);
        await viewModel.OnNavigatedToAsync();

        // Act
        await viewModel.TestConnectionCommand.ExecuteAsync(null);

        // Assert
        Assert.True(viewModel.HasConnectionTestResult);
        Assert.False(viewModel.IsConnectionTestSuccess);
        Assert.Equal("Connection timed out.", viewModel.ConnectionTestMessage);
    }

    [Fact]
    public async Task TestConnectionCommand_WithInvalidUrl_ShowsValidationErrorWithoutCallingBackend()
    {
        // Arrange
        var store = CreateDefaultStore();
        var backendMock = new Mock<IImageGenerationBackend>();
        backendMock.SetupGet(b => b.Name).Returns(Constants.BackendNames.SdForgeNeo);
        var (viewModel, _, _) = CreateViewModel(store, Constants.BackendNames.SdForgeNeo, forgeBackendOverride: backendMock.Object);
        await viewModel.OnNavigatedToAsync();
        viewModel.ServerUrl = "invalid-url";

        // Act
        await viewModel.TestConnectionCommand.ExecuteAsync(null);

        // Assert
        Assert.True(viewModel.HasConnectionTestResult);
        Assert.False(viewModel.IsConnectionTestSuccess);
        Assert.False(string.IsNullOrWhiteSpace(viewModel.ConnectionTestMessage));
        backendMock.Verify(
            b => b.TestConnectionAsync(It.IsAny<BackendConnectionSettings>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    public async Task ConnectionTestResult_WhenFieldOrBackendChanges_ClearsMessage()
    {
        // Arrange
        var store = CreateDefaultStore();
        var backendMock = new Mock<IImageGenerationBackend>();
        backendMock.SetupGet(b => b.Name).Returns(Constants.BackendNames.SdForgeNeo);
        backendMock
            .Setup(b => b.TestConnectionAsync(It.IsAny<BackendConnectionSettings>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(BackendConnectionTestResult.Success("Connected."));
        var (viewModel, _, _) = CreateViewModel(store, Constants.BackendNames.SdForgeNeo, forgeBackendOverride: backendMock.Object);
        await viewModel.OnNavigatedToAsync();

        await viewModel.TestConnectionCommand.ExecuteAsync(null);
        Assert.True(viewModel.HasConnectionTestResult);

        // Act
        viewModel.ServerUrl = "http://other.local:7860";

        // Assert
        Assert.False(viewModel.HasConnectionTestResult);
        Assert.False(viewModel.IsConnectionTestSuccess);

        // Arrange again
        await viewModel.TestConnectionCommand.ExecuteAsync(null);
        Assert.True(viewModel.HasConnectionTestResult);

        // Act
        viewModel.SelectedBackend = Constants.BackendNames.ComfyUi;

        // Assert
        Assert.False(viewModel.HasConnectionTestResult);
        Assert.False(viewModel.IsConnectionTestSuccess);
    }

    [Fact]
    public async Task ServerUrl_WhenEditedDuringInFlightConnectionTest_ResetsIsTestingConnection()
    {
        // Arrange
        var store = CreateDefaultStore();
        var started = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource<BackendConnectionTestResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        var backendMock = new Mock<IImageGenerationBackend>();
        backendMock.SetupGet(b => b.Name).Returns(Constants.BackendNames.SdForgeNeo);
        backendMock
            .Setup(b => b.TestConnectionAsync(It.IsAny<BackendConnectionSettings>(), It.IsAny<CancellationToken>()))
            .Returns<BackendConnectionSettings, CancellationToken>(async (_, token) =>
            {
                started.TrySetResult(true);
                using var registration = token.Register(() => release.TrySetCanceled(token));
                return await release.Task;
            });

        var (viewModel, _, _) = CreateViewModel(store, Constants.BackendNames.SdForgeNeo, forgeBackendOverride: backendMock.Object);
        await viewModel.OnNavigatedToAsync();

        var testTask = viewModel.TestConnectionCommand.ExecuteAsync(null);
        await started.Task.WaitAsync(TimeSpan.FromSeconds(2));
        Assert.True(viewModel.IsTestingConnection);

        // Act
        viewModel.ServerUrl = "http://changed-during-test.local:7860";
        await testTask;

        // Assert
        Assert.False(viewModel.IsTestingConnection);
        Assert.False(viewModel.HasConnectionTestResult);
    }

    private static Dictionary<string, BackendConnectionSettings> CreateDefaultStore()
    {
        return new Dictionary<string, BackendConnectionSettings>(StringComparer.Ordinal)
        {
            [Constants.BackendNames.SdForgeNeo] = new()
            {
                ServerUrl = "http://forge.local:7860",
                AuthHeaderName = "Authorization",
                AuthHeaderValue = "Bearer forge-secret"
            },
            [Constants.BackendNames.ComfyUi] = new()
            {
                ServerUrl = "http://comfy.local:8188",
                AuthHeaderName = "X-Comfy-Key",
                AuthHeaderValue = "comfy-secret"
            },
            [Constants.BackendNames.ComfyCloud] = new()
            {
                ComfyCloudApiKey = "cloud-secret-key"
            }
        };
    }

    private static (
        AppSettingsPageViewModel ViewModel,
        Mock<IPopupService> PopupService,
        Mock<INavigationService> NavigationService)
        CreateViewModel(
            Dictionary<string, BackendConnectionSettings> store,
            string selectedBackend,
            IImageGenerationBackend? forgeBackendOverride = null)
    {
        var currentSelectedBackend = selectedBackend;
        var backends = new[]
        {
            forgeBackendOverride ?? CreateBackendMock(Constants.BackendNames.SdForgeNeo),
            CreateBackendMock(Constants.BackendNames.ComfyUi),
            CreateBackendMock(Constants.BackendNames.ComfyCloud)
        };
        var backendRegistry = new Mock<IBackendRegistry>();
        backendRegistry
            .Setup(r => r.GetAllBackends())
            .Returns(backends);
        backendRegistry
            .Setup(r => r.GetBackend(It.IsAny<string>()))
            .Returns<string>(name => backends.FirstOrDefault(b => string.Equals(b.Name, name, StringComparison.Ordinal)));

        var connectionSettingsService = new Mock<IBackendConnectionSettingsService>();
        connectionSettingsService
            .Setup(s => s.GetSelectedBackend(It.IsAny<string>()))
            .Returns(() => currentSelectedBackend);
        connectionSettingsService
            .Setup(s => s.SetSelectedBackend(It.IsAny<string>()))
            .Callback<string>(name => currentSelectedBackend = name);
        connectionSettingsService
            .Setup(s => s.GetSettingsAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Returns<string, CancellationToken>((name, _) =>
                Task.FromResult(store.TryGetValue(name, out var settings) ? settings.Clone() : new BackendConnectionSettings()));
        connectionSettingsService
            .Setup(s => s.SaveSettingsAsync(It.IsAny<string>(), It.IsAny<BackendConnectionSettings>(), It.IsAny<CancellationToken>()))
            .Returns<string, BackendConnectionSettings, CancellationToken>((name, settings, _) =>
            {
                store[name] = settings.Clone();
                return Task.CompletedTask;
            });

        var popupService = new Mock<IPopupService>();
        popupService
            .Setup(s => s.DisplayAlertAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>()))
            .Returns(Task.CompletedTask);

        var navigationService = new Mock<INavigationService>();
        navigationService.Setup(s => s.GoBackAsync()).Returns(Task.CompletedTask);
        navigationService.Setup(s => s.GoBackAsync(It.IsAny<IDictionary<string, object>>())).Returns(Task.CompletedTask);

        var loadingCoordinator = new Mock<ILoadingCoordinator>();

        var viewModel = new AppSettingsPageViewModel(
            loadingCoordinator.Object,
            backendRegistry.Object,
            connectionSettingsService.Object,
            popupService.Object,
            navigationService.Object);

        return (viewModel, popupService, navigationService);
    }

    private static IImageGenerationBackend CreateBackendMock(string name)
    {
        var mock = new Mock<IImageGenerationBackend>();
        mock.SetupGet(b => b.Name).Returns(name);
        return mock.Object;
    }
}
