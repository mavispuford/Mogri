using AndroidX.Activity;
using AndroidX.Fragment.App;
using Microsoft.Extensions.DependencyInjection;
using Mogri.Interfaces.Services;
using Mogri.Services;
using Fragment = AndroidX.Fragment.App.Fragment;
using FragmentManager = AndroidX.Fragment.App.FragmentManager;

namespace Mogri.Platforms.Android;

/// <summary>
/// Intercepts Android hardware back button and predictive back presses on CommunityToolkit.Maui
/// Popup v2 modal DialogFragments so back dismissal stays enabled independently of
/// CanBeDismissedByTappingOutsideOfPopup = false.
/// </summary>
internal sealed class PopupBackButtonHandler : FragmentManager.FragmentLifecycleCallbacks
{
    private readonly Dictionary<DialogFragment, PopupBackPressedCallback> _callbacks = new();

    public override void OnFragmentResumed(FragmentManager fm, Fragment f)
    {
        base.OnFragmentResumed(fm, f);

        if (f is not DialogFragment dialogFragment ||
            dialogFragment.Dialog is not ComponentDialog componentDialog)
        {
            return;
        }

        if (_callbacks.ContainsKey(dialogFragment))
        {
            return;
        }

        // Only attach to modal fragments hosting a Toolkit PopupPage so native alert dialogs
        // and non-popup modals retain default Android back dismissal.
        var topModalPage = Shell.Current?.Navigation?.ModalStack.LastOrDefault();
        if (!isCommunityToolkitPopupPage(topModalPage))
        {
            return;
        }

        var callback = new PopupBackPressedCallback(componentDialog);
        componentDialog.OnBackPressedDispatcher.AddCallback(dialogFragment, callback);
        _callbacks[dialogFragment] = callback;
    }

    public override void OnFragmentDestroyed(FragmentManager fm, Fragment f)
    {
        if (f is DialogFragment dialogFragment &&
            _callbacks.Remove(dialogFragment, out var callback))
        {
            callback.Remove();
            callback.Dispose();
        }

        base.OnFragmentDestroyed(fm, f);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            foreach (var callback in _callbacks.Values)
            {
                callback.Remove();
                callback.Dispose();
            }

            _callbacks.Clear();
        }

        base.Dispose(disposing);
    }

    private static bool isCommunityToolkitPopupPage(Page? page)
    {
        var fullName = page?.GetType().FullName;
        return fullName == "CommunityToolkit.Maui.Views.PopupPage"
            || (fullName != null && fullName.StartsWith("CommunityToolkit.Maui.Views.PopupPage`", StringComparison.Ordinal));
    }

    private sealed class PopupBackPressedCallback : OnBackPressedCallback
    {
        private readonly ComponentDialog _dialog;

        public PopupBackPressedCallback(ComponentDialog dialog) : base(true)
        {
            _dialog = dialog;
        }

        public override void HandleOnBackPressed()
        {
            var popupService = IPlatformApplication.Current?.Services.GetService<IPopupService>() as PopupService;
            if (popupService?.TryHandleBackButtonPressed() == true)
            {
                return;
            }

            // Disable before delegating to avoid recursive dispatch inside MAUI's ModalFragment.
            Enabled = false;
            try
            {
                _dialog.OnBackPressedDispatcher.OnBackPressed();
            }
            finally
            {
                Enabled = true;
            }
        }
    }
}
