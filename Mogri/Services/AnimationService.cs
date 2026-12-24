using Microsoft.Maui.ApplicationModel;
using Microsoft.Maui.Controls;
using Mogri.Interfaces.Services;

namespace Mogri.Services;

/// <summary>
/// Adapter around the MAUI page animation APIs used for generation progress.
/// </summary>
public class AnimationService : IAnimationService
{
    private readonly Func<Page?> _getCurrentPage;
    private readonly Action<Action> _beginInvokeOnMainThread;

    public AnimationService()
        : this(() => Shell.Current?.CurrentPage, MainThread.BeginInvokeOnMainThread)
    {
    }

    internal AnimationService(Func<Page?> getCurrentPage, Action<Action> beginInvokeOnMainThread)
    {
        _getCurrentPage = getCurrentPage ?? throw new ArgumentNullException(nameof(getCurrentPage));
        _beginInvokeOnMainThread = beginInvokeOnMainThread ?? throw new ArgumentNullException(nameof(beginInvokeOnMainThread));
    }

    public void AnimateProgress(float start, float end, Action<float> onUpdate)
    {
        ArgumentNullException.ThrowIfNull(onUpdate);

        _beginInvokeOnMainThread(() =>
        {
            var page = _getCurrentPage();
            if (page == null)
            {
                onUpdate(end);
                return;
            }

            page.AbortAnimation("ProgressAnimation");

            var animation = new Animation(value =>
            {
                onUpdate((float)value);
            }, start, end, Easing.SinOut);

            animation.Commit(page, "ProgressAnimation", length: 500);
        });
    }
}
