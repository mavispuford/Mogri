using Mogri.Interfaces.ViewModels;
using Mogri.Interfaces.ViewModels.Popups;
using Mogri.Interfaces.ViewModels.Pages;
using Mogri.ViewModels;
using Mogri.Views.Popups;
using Mogri.ViewModels.Pages;

namespace Mogri.Registrations;

public static class ViewModelRegistrations
{
    public static MauiAppBuilder RegisterViewModels(this MauiAppBuilder builder)
    {
        builder.Services.AddTransient<IColorPickerPopupViewModel, ColorPickerPopupViewModel>();
        builder.Services.AddTransient<ICanvasHistoryPopupViewModel, CanvasHistoryPopupViewModel>();
        builder.Services.AddTransient<ICanvasSendModePopupViewModel, CanvasSendModePopupViewModel>();
        builder.Services.AddTransient<IEditMaskItemPopupViewModel, EditMaskItemPopupViewModel>();
        builder.Services.AddTransient<ICanvasHistoryItemViewModel, CanvasHistoryItemViewModel>();
        builder.Services.AddTransient<IImageToImageSettingsPageViewModel, ImageToImageSettingsPageViewModel>();
        builder.Services.AddTransient<IMainPageViewModel, MainPageViewModel>();
        builder.Services.AddTransient<ICanvasPageViewModel, CanvasPageViewModel>();
        builder.Services.AddTransient<IGenerationSettingsPageViewModel, GenerationSettingsPageViewModel>();
        builder.Services.AddTransient<IResultItemPopupViewModel, ResultItemPopupViewModel>();
        builder.Services.AddTransient<IResultItemViewModel, ResultItemViewModel>();
        builder.Services.AddTransient<IAppSettingsPageViewModel, AppSettingsPageViewModel>();
        builder.Services.AddTransient<IPromptPageViewModel, PromptPageViewModel>();
        builder.Services.AddTransient<IPromptStyleSelectionPageViewModel, PromptStyleSelectionPageViewModel>();
        builder.Services.AddTransient<IPromptStyleEditPopupViewModel, PromptStyleEditPopupViewModel>();
        builder.Services.AddTransient<IHistoryPageViewModel, HistoryPageViewModel>();
        builder.Services.AddTransient<IHistoryItemViewModel, HistoryItemViewModel>();
        builder.Services.AddTransient<IHistoryItemPopupViewModel, HistoryItemPopupViewModel>();
        builder.Services.AddTransient<IResolutionSelectPopupViewModel, ResolutionSelectPopupViewModel>();
        builder.Services.AddTransient<ISearchableOptionPopupViewModel, SearchableOptionPopupViewModel>();
        builder.Services.AddTransient<ILoraSelectionPageViewModel, LoraSelectionPageViewModel>();
        builder.Services.AddTransient<ILoraCatalogItemViewModel, LoraCatalogItemViewModel>();
        builder.Services.AddTransient<ISelectedLoraItemViewModel, SelectedLoraItemViewModel>();
        builder.Services.AddTransient<ILoraViewModel, LoraViewModel>();
        builder.Services.AddTransient<IModelViewModel, ModelViewModel>();
        builder.Services.AddTransient<IUpscalerViewModel, UpscalerViewModel>();
        builder.Services.AddTransient<IPromptStyleViewModel, PromptStyleViewModel>();
        builder.Services.AddTransient<IAboutPageViewModel, AboutPageViewModel>();
        builder.Services.AddTransient<ILicenseItemViewModel, LicenseItemViewModel>();
        builder.Services.AddTransient<ILicensesPageViewModel, LicensesPageViewModel>();

        return builder;
    }
}
