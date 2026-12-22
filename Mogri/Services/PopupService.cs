#nullable enable

using System.ComponentModel;
using CommunityToolkit.Maui;
using CommunityToolkit.Maui.Extensions;
using CommunityToolkit.Maui.Views;
using Mogri.Interfaces.Services;
using Mogri.Interfaces.ViewModels.Popups;
using Mogri.Registrations;
using Mogri.Views.Popups;

namespace Mogri.Services
{
    public class PopupService : Mogri.Interfaces.Services.IPopupService
    {
        private const int OpenTimeoutMs = 2000;
        private const string PopupTransitionAnimationName = "MogriPopupTransition";
        private const uint OpenAnimationDurationMs = 220;
        private const uint CloseAnimationDurationMs = 160;
        private const int CloseAnimationSafetyTimeoutMs = 500;
        private const double AnimatedClosedScale = 0.92;

        private sealed class ActivePopupEntry
        {
            public required BasePopup Popup { get; init; }
            public required PopupOptions Options { get; init; }
            public required TaskCompletionSource<object?> ResultSource { get; init; }
            public TaskCompletionSource<bool> OpenedSource { get; set; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
            public EventHandler? OpenedHandler { get; set; }
            public EventHandler? ClosedHandler { get; set; }
            public PropertyChangedEventHandler? OverlayChangedHandler { get; set; }
            public Page? HostingPage { get; set; }
            public bool IsHiddenForDialog { get; set; }
            public bool CloseRequestedBeforeOpen { get; set; }
            public object? PendingCloseResult { get; set; }
            public bool AnimateNextOpen { get; set; } = true;
            public bool IsAnimatingTransition { get; set; }
        }

        private readonly object _activePopupsLock = new();
        private readonly List<ActivePopupEntry> _activePopups = new();

        private readonly IServiceProvider _serviceProvider;
        private readonly SemaphoreSlim _loadingPopupLifecycleSemaphore = new(1, 1);

        public PopupService(IServiceProvider serviceProvider)
        {
            _serviceProvider = serviceProvider ?? throw new ArgumentNullException(nameof(serviceProvider));
        }

        public async Task ShowPopupAsync(string name, IDictionary<string, object>? parameters)
        {
            var popupType = PopupRegistrations.GetPopupTypeByName(name);
            var popup = _serviceProvider.GetService(popupType) as BasePopup;

            if (popup == null)
            {
                throw new InvalidCastException("Unable to create the requested popup");
            }

            var gateAcquired = false;
            ActivePopupEntry? entry = null;

            try
            {
                if (popupType == typeof(LoadingPopup))
                {
                    await _loadingPopupLifecycleSemaphore.WaitAsync();
                    gateAcquired = true;
                }

                lock (_activePopupsLock)
                {
                    if (_activePopups.Any(e => ReferenceEquals(e.Popup, popup)))
                    {
                        // Already tracked in active popups (including when temporarily hidden
                        // by withLoadingPopupHiddenAsync, which will restore it).
                        return;
                    }
                }

                await invokeOnMainThreadAsync(() => applyQueryAttributes(popup, parameters));

                entry = createAndTrackEntry(popup);

                try
                {
                    await invokeOnMainThreadAsync(() =>
                    {
                        prepareForOpenAnimation(entry);
                        getNavigation().ShowPopup(popup, entry.Options);
                    });
                }
                catch
                {
                    removeAndDetachEntry(entry);
                    throw;
                }

                await awaitOpenedAsync(entry);
            }
            finally
            {
                if (gateAcquired)
                {
                    _loadingPopupLifecycleSemaphore.Release();
                }
            }
        }

        public async Task<object?> ShowPopupForResultAsync(string name, IDictionary<string, object>? parameters)
        {
            var popupType = PopupRegistrations.GetPopupTypeByName(name);
            var popup = _serviceProvider.GetService(popupType) as BasePopup;

            if (popup == null)
            {
                throw new InvalidCastException("Unable to create the requested popup");
            }

            await invokeOnMainThreadAsync(() => applyQueryAttributes(popup, parameters));

            var entry = createAndTrackEntry(popup);

            try
            {
                await invokeOnMainThreadAsync(() =>
                {
                    prepareForOpenAnimation(entry);
                    getNavigation().ShowPopup(popup, entry.Options);
                });
            }
            catch
            {
                removeAndDetachEntry(entry);
                throw;
            }

            return await entry.ResultSource.Task;
        }

        public async Task ClosePopupAsync(IPopupBaseViewModel viewModel, object? result)
        {
            ActivePopupEntry? entry;

            lock (_activePopupsLock)
            {
                entry = _activePopups.FirstOrDefault(e => ReferenceEquals(e.Popup.BindingContext, viewModel));
            }

            if (entry == null)
            {
                return;
            }

            await closePopupEntryAsync(entry, result);
        }

        public async Task ClosePopupAsync(string name, object? result)
        {
            var popupType = PopupRegistrations.GetPopupTypeByName(name);
            var gateAcquired = false;

            try
            {
                if (popupType == typeof(LoadingPopup))
                {
                    await _loadingPopupLifecycleSemaphore.WaitAsync();
                    gateAcquired = true;
                }

                ActivePopupEntry? entry;

                lock (_activePopupsLock)
                {
                    entry = _activePopups.FirstOrDefault(e => e.Popup.GetType().Name == popupType.Name);
                }

                if (entry == null)
                {
                    return;
                }

                await closePopupEntryAsync(entry, result);
            }
            finally
            {
                if (gateAcquired)
                {
                    _loadingPopupLifecycleSemaphore.Release();
                }
            }
        }

        public async Task ClosePopupAsync(object? result)
        {
            ActivePopupEntry? entry;

            lock (_activePopupsLock)
            {
                entry = _activePopups.LastOrDefault();
            }

            if (entry == null)
            {
                return;
            }

            await closePopupEntryAsync(entry, result);
        }

        public void ClearAllPopups()
        {
            List<ActivePopupEntry> entries;

            lock (_activePopupsLock)
            {
                entries = _activePopups.ToList();
                _activePopups.Clear();
            }

            foreach (var entry in entries)
            {
                detachHandlers(entry);
                entry.OpenedSource.TrySetResult(false);
                entry.ResultSource.TrySetCanceled();
            }
        }

        public bool TryUpdateLoadingMessage(string message)
        {
            LoadingPopup? loadingPopup;

            lock (_activePopupsLock)
            {
                loadingPopup = _activePopups
                    .Select(e => e.Popup)
                    .OfType<LoadingPopup>()
                    .FirstOrDefault();
            }

            if (loadingPopup == null)
            {
                return false;
            }

            if (MainThread.IsMainThread)
            {
                loadingPopup.SetLoadingMessage(message);
            }
            else
            {
                MainThread.BeginInvokeOnMainThread(() => loadingPopup.SetLoadingMessage(message));
            }

            return true;
        }

        /// <summary>
        /// Handles Android hardware back button / predictive back presses for active Toolkit popups.
        /// Returns true if an active popup handled or swallowed the press.
        /// </summary>
        public bool TryHandleBackButtonPressed()
        {
            ActivePopupEntry? topEntry;

            lock (_activePopupsLock)
            {
                topEntry = _activePopups.LastOrDefault(e => !e.IsHiddenForDialog);
            }

            if (topEntry == null)
            {
                return false;
            }

            var topModalPage = Shell.Current?.Navigation?.ModalStack.LastOrDefault();
            if (topModalPage != null &&
                topEntry.HostingPage != null &&
                !ReferenceEquals(topModalPage, topEntry.HostingPage))
            {
                return false;
            }

            return topEntry.Popup.HandleBackButtonPressed();
        }

        private ActivePopupEntry createAndTrackEntry(BasePopup popup)
        {
            var options = new PopupOptions
            {
                CanBeDismissedByTappingOutsideOfPopup = false,
                Shape = null,
                Shadow = null,
                PageOverlayColor = popup.OverlayColor
            };

            var entry = new ActivePopupEntry
            {
                Popup = popup,
                Options = options,
                ResultSource = new TaskCompletionSource<object?>(TaskCreationOptions.RunContinuationsAsynchronously)
            };

            attachHandlers(entry);

            lock (_activePopupsLock)
            {
                _activePopups.Add(entry);
            }

            return entry;
        }

        private void attachHandlers(ActivePopupEntry entry)
        {
            entry.OpenedHandler = (_, _) =>
            {
                bool closeRequested;
                object? pendingCloseResult;

                lock (_activePopupsLock)
                {
                    entry.HostingPage = findHostingPage(entry.Popup);
                    entry.OpenedSource.TrySetResult(true);
                    closeRequested = entry.CloseRequestedBeforeOpen;
                    pendingCloseResult = entry.PendingCloseResult;
                    entry.CloseRequestedBeforeOpen = false;
                    entry.PendingCloseResult = null;
                }

                if (closeRequested)
                {
                    _ = closePopupEntryAsync(entry, pendingCloseResult, animate: false);
                    return;
                }

                if (MainThread.IsMainThread)
                {
                    startOpenAnimation(entry);
                }
                else
                {
                    MainThread.BeginInvokeOnMainThread(() => startOpenAnimation(entry));
                }
            };

            entry.ClosedHandler = (_, _) =>
            {
                removeAndDetachEntry(entry);
                entry.OpenedSource.TrySetResult(false);
                entry.ResultSource.TrySetResult(null);
            };

            entry.OverlayChangedHandler = (_, args) =>
            {
                if (args.PropertyName == BasePopup.OverlayColorProperty.PropertyName)
                {
                    if (entry.IsAnimatingTransition)
                    {
                        return;
                    }

                    var color = entry.Popup.OverlayColor;
                    if (MainThread.IsMainThread)
                    {
                        entry.Options.PageOverlayColor = color;
                    }
                    else
                    {
                        MainThread.BeginInvokeOnMainThread(() =>
                        {
                            if (!entry.IsAnimatingTransition)
                            {
                                entry.Options.PageOverlayColor = color;
                            }
                        });
                    }
                }
            };

            entry.Popup.Opened += entry.OpenedHandler;
            entry.Popup.Closed += entry.ClosedHandler;
            entry.Popup.PropertyChanged += entry.OverlayChangedHandler;
        }

        private static void detachHandlers(ActivePopupEntry entry)
        {
            if (entry.OpenedHandler != null)
            {
                entry.Popup.Opened -= entry.OpenedHandler;
                entry.OpenedHandler = null;
            }

            if (entry.ClosedHandler != null)
            {
                entry.Popup.Closed -= entry.ClosedHandler;
                entry.ClosedHandler = null;
            }

            if (entry.OverlayChangedHandler != null)
            {
                entry.Popup.PropertyChanged -= entry.OverlayChangedHandler;
                entry.OverlayChangedHandler = null;
            }
        }

        private void removeAndDetachEntry(ActivePopupEntry entry)
        {
            lock (_activePopupsLock)
            {
                _activePopups.Remove(entry);
            }

            detachHandlers(entry);
            entry.HostingPage = null;
        }

        private async Task closePopupEntryAsync(ActivePopupEntry entry, object? result, bool animate = true)
        {
            bool wasHiddenForDialog;
            bool isStillOpening;

            lock (_activePopupsLock)
            {
                if (!_activePopups.Contains(entry))
                {
                    return;
                }

                isStillOpening = !entry.OpenedSource.Task.IsCompleted;
                if (isStillOpening && !entry.IsHiddenForDialog)
                {
                    entry.CloseRequestedBeforeOpen = true;
                    entry.PendingCloseResult = result;
                    return;
                }

                wasHiddenForDialog = entry.IsHiddenForDialog;
                _activePopups.Remove(entry);
            }

            detachHandlers(entry);
            entry.HostingPage = null;
            entry.OpenedSource.TrySetResult(false);

            try
            {
                if (!wasHiddenForDialog)
                {
                    if (animate)
                    {
                        await animateCloseAsync(entry);
                    }

                    await closeToolkitPopupAsync(entry.Popup, result);
                }
            }
            finally
            {
                entry.ResultSource.TrySetResult(result);
            }
        }

        private static void prepareForOpenAnimation(ActivePopupEntry entry)
        {
            entry.Popup.AbortAnimation(PopupTransitionAnimationName);

            if (entry.AnimateNextOpen)
            {
                entry.IsAnimatingTransition = true;
                entry.Popup.Opacity = 0;
                entry.Popup.Scale = AnimatedClosedScale;
                var targetOverlay = entry.Popup.OverlayColor ?? Colors.Transparent;
                entry.Options.PageOverlayColor = targetOverlay.WithAlpha(0f);
            }
            else
            {
                entry.IsAnimatingTransition = false;
                entry.Popup.Opacity = 1;
                entry.Popup.Scale = 1;
                entry.Options.PageOverlayColor = entry.Popup.OverlayColor ?? Colors.Transparent;
            }
        }

        private static void startOpenAnimation(ActivePopupEntry entry)
        {
            entry.Popup.AbortAnimation(PopupTransitionAnimationName);

            if (!entry.AnimateNextOpen || entry.Popup.Handler == null)
            {
                entry.IsAnimatingTransition = false;
                entry.Popup.Opacity = 1;
                entry.Popup.Scale = 1;
                entry.Options.PageOverlayColor = entry.Popup.OverlayColor ?? Colors.Transparent;
                return;
            }

            entry.IsAnimatingTransition = true;

            var animation = new Animation(progress =>
            {
                entry.Popup.Opacity = progress;
                entry.Popup.Scale = AnimatedClosedScale + ((1.0 - AnimatedClosedScale) * progress);
                var targetColor = entry.Popup.OverlayColor ?? Colors.Transparent;
                entry.Options.PageOverlayColor = targetColor.WithAlpha((float)(targetColor.Alpha * progress));
            });

            animation.Commit(
                entry.Popup,
                PopupTransitionAnimationName,
                length: OpenAnimationDurationMs,
                easing: Easing.CubicOut,
                finished: (_, cancelled) =>
                {
                    entry.IsAnimatingTransition = false;
                    if (!cancelled)
                    {
                        entry.Popup.Opacity = 1;
                        entry.Popup.Scale = 1;
                        entry.Options.PageOverlayColor = entry.Popup.OverlayColor ?? Colors.Transparent;
                    }
                });
        }

        private static async Task animateCloseAsync(ActivePopupEntry entry)
        {
            var tcs = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            var started = false;

            await invokeOnMainThreadAsync(() =>
            {
                entry.Popup.AbortAnimation(PopupTransitionAnimationName);

                if (entry.Popup.Handler == null)
                {
                    entry.IsAnimatingTransition = false;
                    tcs.TrySetResult(false);
                    return;
                }

                var startOpacity = entry.Popup.Opacity;
                var startScale = entry.Popup.Scale;
                var startOverlay = entry.Options.PageOverlayColor ?? entry.Popup.OverlayColor ?? Colors.Transparent;
                var startOverlayAlpha = startOverlay.Alpha;

                entry.IsAnimatingTransition = true;
                started = true;

                var animation = new Animation(progress =>
                {
                    entry.Popup.Opacity = startOpacity * (1.0 - progress);
                    entry.Popup.Scale = startScale + ((AnimatedClosedScale - startScale) * progress);
                    entry.Options.PageOverlayColor = startOverlay.WithAlpha((float)(startOverlayAlpha * (1.0 - progress)));
                });

                animation.Commit(
                    entry.Popup,
                    PopupTransitionAnimationName,
                    length: CloseAnimationDurationMs,
                    easing: Easing.CubicIn,
                    finished: (_, _) =>
                    {
                        entry.IsAnimatingTransition = false;
                        tcs.TrySetResult(true);
                    });
            });

            if (!started)
            {
                return;
            }

            try
            {
                await Task.WhenAny(tcs.Task, Task.Delay(CloseAnimationSafetyTimeoutMs));
            }
            finally
            {
                entry.IsAnimatingTransition = false;
            }
        }

        private async Task closeToolkitPopupAsync(BasePopup popup, object? result)
        {
            try
            {
                await invokeOnMainThreadAsync(() => popup.CloseAsync(result));
            }
            catch (PopupNotFoundException)
            {
                // Already removed from the navigation stack.
            }
            catch (PopupBlockedException)
            {
                // If LoadingPopup is currently sitting above the popup being closed,
                // temporarily hide it, retry closing the target popup, then restore it.
                if (popup is LoadingPopup)
                {
                    throw;
                }

                await withLoadingPopupHiddenAsync(async () =>
                {
                    try
                    {
                        await invokeOnMainThreadAsync(() => popup.CloseAsync(result));
                    }
                    catch (PopupNotFoundException)
                    {
                        // Already removed.
                    }

                    return (object?)null;
                });
            }
        }

        private async Task awaitOpenedAsync(ActivePopupEntry entry)
        {
            var timeoutTask = Task.Delay(OpenTimeoutMs);
            var completedTask = await Task.WhenAny(entry.OpenedSource.Task, timeoutTask);
            if (completedTask == timeoutTask)
            {
                lock (_activePopupsLock)
                {
                    entry.OpenedSource.TrySetResult(false);
                }
            }
        }

        private static void applyQueryAttributes(BasePopup popup, IDictionary<string, object>? parameters)
        {
            if (parameters == null)
            {
                return;
            }

            if (popup.BindingContext is IPopupQueryAttributable queryAttributable)
            {
                queryAttributable.ApplyQueryAttributes(parameters);
            }
            else if (popup is IPopupQueryAttributable queryAttributablePopup)
            {
                queryAttributablePopup.ApplyQueryAttributes(parameters);
            }
        }

        private static Page? findHostingPage(Element element)
        {
            Element? current = element;
            while (current != null && current is not Page)
            {
                current = current.Parent;
            }

            return current as Page;
        }

        private static INavigation getNavigation()
        {
            return Shell.Current?.Navigation
                   ?? Application.Current?.Windows.FirstOrDefault()?.Page?.Navigation
                   ?? throw new InvalidOperationException("Unable to locate an active navigation host for popup presentation.");
        }

        private Page GetActivePage()
        {
            Page? loadingPopupPage;

            lock (_activePopupsLock)
            {
                loadingPopupPage = _activePopups
                    .FirstOrDefault(e => e.Popup is LoadingPopup)?.HostingPage;
            }

            return Shell.Current?.Navigation?.ModalStack
                       .LastOrDefault(page => page != loadingPopupPage)
                   ?? Shell.Current?.CurrentPage
                   ?? Application.Current?.Windows.FirstOrDefault()?.Page!;
        }

        /// <summary>
        /// Temporarily closes the LoadingPopup (if shown) so that native iOS dialogs
        /// are not hidden behind it, then restores it after the action completes.
        /// </summary>
        private async Task<T> withLoadingPopupHiddenAsync<T>(Func<Task<T>> action)
        {
            ActivePopupEntry? loadingEntry;
            var hidLoadingPopup = false;

            await _loadingPopupLifecycleSemaphore.WaitAsync();
            try
            {
                lock (_activePopupsLock)
                {
                    loadingEntry = _activePopups.FirstOrDefault(e => e.Popup is LoadingPopup);
                    if (loadingEntry != null && !loadingEntry.IsHiddenForDialog)
                    {
                        loadingEntry.IsHiddenForDialog = true;
                        hidLoadingPopup = true;
                    }
                }

                if (hidLoadingPopup && loadingEntry != null)
                {
                    detachHandlers(loadingEntry);
                    loadingEntry.HostingPage = null;

                    try
                    {
                        await invokeOnMainThreadAsync(() =>
                        {
                            loadingEntry.Popup.AbortAnimation(PopupTransitionAnimationName);
                            loadingEntry.IsAnimatingTransition = false;
                            return loadingEntry.Popup.CloseAsync(null);
                        });
                    }
                    catch (PopupNotFoundException)
                    {
                        // Already removed from the stack.
                    }
                }
            }
            finally
            {
                _loadingPopupLifecycleSemaphore.Release();
            }

            try
            {
                return await action();
            }
            finally
            {
                if (hidLoadingPopup && loadingEntry != null)
                {
                    await _loadingPopupLifecycleSemaphore.WaitAsync();
                    try
                    {
                        bool shouldRestore;

                        lock (_activePopupsLock)
                        {
                            shouldRestore = _activePopups.Contains(loadingEntry) && loadingEntry.IsHiddenForDialog;
                            if (shouldRestore)
                            {
                                loadingEntry.IsHiddenForDialog = false;
                                loadingEntry.OpenedSource = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
                            }
                        }

                        if (shouldRestore)
                        {
                            loadingEntry.AnimateNextOpen = false;
                            attachHandlers(loadingEntry);
                            try
                            {
                                await invokeOnMainThreadAsync(() =>
                                {
                                    prepareForOpenAnimation(loadingEntry);
                                    getNavigation().ShowPopup(loadingEntry.Popup, loadingEntry.Options);
                                });
                                await awaitOpenedAsync(loadingEntry);
                            }
                            catch
                            {
                                removeAndDetachEntry(loadingEntry);
                                loadingEntry.ResultSource.TrySetResult(null);
                                throw;
                            }
                        }
                    }
                    finally
                    {
                        _loadingPopupLifecycleSemaphore.Release();
                    }
                }
            }
        }

        private static Task invokeOnMainThreadAsync(Action action)
        {
            if (MainThread.IsMainThread)
            {
                action();
                return Task.CompletedTask;
            }

            return MainThread.InvokeOnMainThreadAsync(action);
        }

        private static Task invokeOnMainThreadAsync(Func<Task> action)
        {
            if (MainThread.IsMainThread)
            {
                return action();
            }

            return MainThread.InvokeOnMainThreadAsync(action);
        }

        public async Task DisplayAlertAsync(string title, string message, string cancel)
        {
            await withLoadingPopupHiddenAsync(async () =>
            {
                await Shell.Current.Dispatcher.DispatchAsync(() => GetActivePage().DisplayAlertAsync(title, message, cancel));
                return (object?)null;
            });
        }

        public Task<bool> DisplayAlertAsync(string title, string message, string accept, string cancel)
        {
            return withLoadingPopupHiddenAsync(() =>
                Shell.Current.Dispatcher.DispatchAsync(() => GetActivePage().DisplayAlertAsync(title, message, accept, cancel)));
        }

        public Task<string?> DisplayPromptAsync(string title, string message, string accept = "OK", string cancel = "Cancel", string? placeholder = null, int maxLength = -1, Keyboard? keyboard = null, string initialValue = "")
        {
            return withLoadingPopupHiddenAsync(() =>
                Shell.Current.Dispatcher.DispatchAsync(() => GetActivePage().DisplayPromptAsync(title, message, accept, cancel, placeholder, maxLength, keyboard, initialValue)));
        }

        public Task<string> DisplayActionSheetAsync(string title, string cancel, string? destruction, params string[] buttons)
        {
            return withLoadingPopupHiddenAsync(() =>
                Shell.Current.Dispatcher.DispatchAsync(() => GetActivePage().DisplayActionSheetAsync(title, cancel, destruction, buttons)));
        }

        public async Task<FileResult?> PickSinglePhotoAsync()
        {
            var fileResult = await Shell.Current.Dispatcher.DispatchAsync(() => MediaPicker.PickPhotosAsync(new MediaPickerOptions { SelectionLimit = 1 }));

            var photo = fileResult?.FirstOrDefault();

#if IOS
            // Poll the view controller hierarchy until the photo picker has fully
            // dismissed. A fixed delay is unreliable due to variable animation timing.
            await waitForPresentedViewControllerDismissalAsync();
#endif

            return photo;
        }

#if IOS
        /// <summary>
        /// Polls until the key window's root view controller has no presented view controller,
        /// indicating that the iOS photo picker has fully dismissed.
        /// </summary>
        private static async Task waitForPresentedViewControllerDismissalAsync(int timeoutMs = 3000)
        {
            const int interval = 50;
            var elapsed = 0;

            while (elapsed < timeoutMs)
            {
                var dismissed = await MainThread.InvokeOnMainThreadAsync(() =>
                {
                    var rootVc = getKeyWindowRootViewController();
                    return rootVc?.PresentedViewController == null;
                });

                if (dismissed)
                    return;

                await Task.Delay(interval);
                elapsed += interval;
            }
        }

        private static UIKit.UIViewController? getKeyWindowRootViewController()
        {
            foreach (var scene in UIKit.UIApplication.SharedApplication.ConnectedScenes)
            {
                if (scene is UIKit.UIWindowScene windowScene)
                {
                    foreach (var window in windowScene.Windows)
                    {
                        if (window.IsKeyWindow)
                            return window.RootViewController;
                    }
                }
            }

            return null;
        }
#endif
    }
}
