using CommunityToolkit.Mvvm.Input;
using Mogri.Helpers;
using SkiaSharp;

namespace Mogri.ViewModels;

/// <summary>
/// Canvas page view model partial that owns undo/history actions, user-facing text flows,
/// and the snapshot/state helpers those editing flows depend on.
/// </summary>
public partial class CanvasPageViewModel
{
    private sealed class CanvasRedoEntry
    {
        public required RedoEntryKind Kind { get; init; }
        public CanvasActionViewModel? Action { get; init; }
        public List<TextElementViewModel>? TextElements { get; init; }
        public string? SnapshotId { get; init; }
        public string? Description { get; init; }
        public bool IncludesCanvasActions { get; init; }
        public int Order { get; init; }

        public static CanvasRedoEntry ForAction(CanvasActionViewModel action) => new()
        {
            Kind = RedoEntryKind.Action,
            Action = action,
            Order = action.Order
        };

        public static CanvasRedoEntry ForText(List<TextElementViewModel> textElements, int order) => new()
        {
            Kind = RedoEntryKind.TextSnapshot,
            TextElements = textElements,
            Order = order
        };

        public static CanvasRedoEntry ForSnapshot(string snapshotId, string description, bool includesCanvasActions, int order) => new()
        {
            Kind = RedoEntryKind.BitmapSnapshot,
            SnapshotId = snapshotId,
            Description = description,
            IncludesCanvasActions = includesCanvasActions,
            Order = order
        };
    }

    private enum RedoEntryKind
    {
        Action,
        TextSnapshot,
        BitmapSnapshot
    }

    private readonly Stack<CanvasRedoEntry> _redoStack = new();

    public bool CanUndo => !_isMutatingHistory && CanvasActions is { Count: > 0 };

    public bool CanRedo => !_isMutatingHistory && _redoStack.Count > 0;

    [RelayCommand(CanExecute = nameof(CanUndo))]
    private async Task UndoAsync()
    {
        if (_isMutatingHistory || CanvasActions == null || !CanvasActions.Any())
        {
            return;
        }

        _isMutatingHistory = true;
        notifyHistoryCommandsChanged();
        try
        {
            var lastAction = CanvasActions.Last();

            if (lastAction is TextSnapshotCanvasActionViewModel textSnapshot)
            {
                var redoTextElements = TextElements.Select(cloneTextElement).ToList();
                removeCanvasAction(lastAction);
                restoreTextElements(textSnapshot.TextElementsSnapshot.Select(cloneTextElement));
                _redoStack.Push(CanvasRedoEntry.ForText(redoTextElements, textSnapshot.Order));
                return;
            }

            if (lastAction is SnapshotCanvasActionViewModel snapshot)
            {
                // Remove the snapshot marker before saving the redo snapshot so Flatten checkpoints
                // do not capture a marker whose backing file is about to be deleted by RestoreSnapshotAsync.
                CanvasActions.Remove(lastAction);

                var redoSnapshotId = await pushSnapshotAsync(snapshot.Description, snapshot.IncludesCanvasActions);
                var (bitmap, actions, textElements) = await _canvasHistoryService.RestoreSnapshotAsync(snapshot.SnapshotId);

                if (bitmap == null)
                {
                    await deleteSnapshotSafelyAsync(redoSnapshotId);
                    disposeCanvasActions(actions);
                    await _toastService.ShowAsync("That checkpoint is no longer available.");
                    return;
                }

                PreserveZoomOnNextBitmapChange = true;
                replaceSourceBitmap(bitmap);
                restoreTextElements(textElements);

                if (snapshot.IncludesCanvasActions)
                {
                    restoreCanvasActions(actions);
                }
                else
                {
                    disposeCanvasActions(actions);
                }

                if (redoSnapshotId != null)
                {
                    _redoStack.Push(CanvasRedoEntry.ForSnapshot(redoSnapshotId, snapshot.Description, snapshot.IncludesCanvasActions, snapshot.Order));
                }
            }
            else
            {
                if (CanvasActions.Remove(lastAction))
                {
                    _redoStack.Push(CanvasRedoEntry.ForAction(lastAction));
                }
            }
        }
        finally
        {
            _isMutatingHistory = false;
            notifyHistoryCommandsChanged();
        }
    }

    [RelayCommand(CanExecute = nameof(CanRedo))]
    private async Task RedoAsync()
    {
        if (_isMutatingHistory || _redoStack.Count == 0)
        {
            return;
        }

        var entry = _redoStack.Pop();
        _isMutatingHistory = true;
        notifyHistoryCommandsChanged();
        try
        {
            switch (entry.Kind)
            {
                case RedoEntryKind.Action when entry.Action != null:
                    CanvasActions.Add(entry.Action);
                    break;
                case RedoEntryKind.TextSnapshot when entry.TextElements != null:
                    CanvasActions.Add(new TextSnapshotCanvasActionViewModel
                    {
                        Order = entry.Order,
                        TextElementsSnapshot = TextElements.Select(cloneTextElement).ToList()
                    });
                    restoreTextElements(entry.TextElements.Select(cloneTextElement));
                    break;
                case RedoEntryKind.BitmapSnapshot when !string.IsNullOrEmpty(entry.SnapshotId):
                    var undoSnapshotId = await pushSnapshotAsync(entry.Description ?? "Redo", entry.IncludesCanvasActions);
                    var (bitmap, actions, textElements) = await _canvasHistoryService.RestoreSnapshotAsync(entry.SnapshotId);

                    if (bitmap == null)
                    {
                        await deleteSnapshotSafelyAsync(undoSnapshotId);
                        disposeCanvasActions(actions);
                        await _toastService.ShowAsync("That checkpoint is no longer available.");
                        return;
                    }

                    PreserveZoomOnNextBitmapChange = true;
                    replaceSourceBitmap(bitmap);
                    restoreTextElements(textElements);

                    if (entry.IncludesCanvasActions)
                    {
                        restoreCanvasActions(actions);
                    }
                    else
                    {
                        disposeCanvasActions(actions);
                    }

                    if (undoSnapshotId != null)
                    {
                        insertSnapshotMarker(undoSnapshotId, entry.Description ?? "Redo", entry.IncludesCanvasActions);
                    }

                    break;
            }
        }
        finally
        {
            _isMutatingHistory = false;
            notifyHistoryCommandsChanged();
        }
    }

    private void clearRedoStack(bool deleteSnapshotsFromHistoryService = true)
    {
        while (_redoStack.Count > 0)
        {
            var entry = _redoStack.Pop();
            (entry.Action as IDisposable)?.Dispose();

            if (deleteSnapshotsFromHistoryService && !string.IsNullOrEmpty(entry.SnapshotId))
            {
                _ = deleteSnapshotSafelyAsync(entry.SnapshotId);
            }
        }

        notifyHistoryCommandsChanged();
    }

    private async Task deleteSnapshotSafelyAsync(string? snapshotId)
    {
        if (string.IsNullOrEmpty(snapshotId))
        {
            return;
        }

        try
        {
            await _canvasHistoryService.DeleteSnapshotAsync(snapshotId);
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Failed to delete canvas snapshot '{snapshotId}': {ex.Message}");
        }
    }

    private static void disposeCanvasActions(IEnumerable<CanvasActionViewModel>? actions)
    {
        if (actions == null)
        {
            return;
        }

        foreach (var action in actions)
        {
            (action as IDisposable)?.Dispose();
        }
    }

    private void notifyHistoryCommandsChanged()
    {
        OnPropertyChanged(nameof(CanUndo));
        OnPropertyChanged(nameof(CanRedo));
        UndoCommand.NotifyCanExecuteChanged();
        RedoCommand.NotifyCanExecuteChanged();
    }

    [RelayCommand]
    private async Task Clear()
    {
        var result = await _popupService.DisplayAlertAsync("Clear masks?", "Are you sure you would like to clear the masks?", "YES", "Cancel");

        if (!result)
        {
            return;
        }

        if (CanvasActions == null || !CanvasActions.Any())
        {
            return;
        }

        var actionsToRemove = CanvasActions.Where(a => a is not SnapshotCanvasActionViewModel).ToList();
        foreach (var a in actionsToRemove)
        {
            removeCanvasAction(a);
        }

        clearRedoStack();
    }

    [RelayCommand]
    private async Task ShowHistory()
    {
        try
        {
            var parameters = new Dictionary<string, object> {
                { "Actions", CanvasActions },
                { "TextElements", TextElements },
                { "OnSnapshotDelete", new Func<SnapshotCanvasActionViewModel, Task>(async snapshot => {
                    clearRedoStack();
                    var (bitmap, actions, textElements) = await _canvasHistoryService.RestoreSnapshotAsync(snapshot.SnapshotId);
                    if (bitmap == null)
                    {
                        disposeCanvasActions(actions);
                        await _toastService.ShowAsync("That checkpoint is no longer available.");
                        return;
                    }

                    removeCanvasAction(snapshot);
                    PreserveZoomOnNextBitmapChange = true;
                    replaceSourceBitmap(bitmap);
                    restoreTextElements(textElements);
                    if (snapshot.IncludesCanvasActions)
                    {
                        restoreCanvasActions(actions);
                    }
                    else
                    {
                        disposeCanvasActions(actions);
                    }
                }) },
                { "OnActionDelete", new Func<CanvasActionViewModel, Task>(action => {
                    clearRedoStack();
                    DeleteCanvasAction(action);
                    return Task.CompletedTask;
                }) },
                { "OnActionDuplicate", new Action<CanvasActionViewModel>(action => {
                    DuplicateCanvasAction(action);
                }) },
                { "OnTextDelete", new Func<TextElementViewModel, Task>(textElement => {
                    DeleteTextCommand.Execute(textElement);
                    return Task.CompletedTask;
                }) },
                { "OnTextDuplicate", new Action<TextElementViewModel>(textElement => {
                    DuplicateTextCommand.Execute(textElement);
                }) },
                { "OnClearMasks", new Action(() => {
                    clearRedoStack();
                }) },
                { "OnClearAll", new Func<Task>(async () => {
                    var firstSnapshot = CanvasActions.OfType<SnapshotCanvasActionViewModel>().FirstOrDefault();
                    if (firstSnapshot != null)
                    {
                        var (bitmap, actions, _) = await _canvasHistoryService.RestoreSnapshotAsync(firstSnapshot.SnapshotId);
                        disposeCanvasActions(actions);
                        if (bitmap != null)
                        {
                            PreserveZoomOnNextBitmapChange = true;
                            replaceSourceBitmap(bitmap);
                        }
                    }
                    await clearAllActionsAndHistoryAsync();
                }) }
            };

            await _popupService.ShowPopupAsync("CanvasHistoryPopup", parameters);
        }
        catch (Exception ex)
        {
            await _popupService.DisplayErrorAsync(ex, "Unable to open history. Please try again.");
        }
    }

    [RelayCommand]
    private async Task AddText(SKPoint location)
    {
        var text = await _popupService.DisplayPromptAsync("Add Text", "Enter text or emoji:", placeholder: "Hello 👋");
        if (string.IsNullOrWhiteSpace(text))
        {
            return;
        }

        var nextOrder = PushTextSnapshot();

        TextElements.Add(new TextElementViewModel(nextOrder)
        {
            Text = text.Trim(),
            X = location.X,
            Y = location.Y,
            Color = CurrentColor,
            Alpha = (float)CurrentAlpha,
            Noise = CurrentNoise,
            Scale = 1f,
            Rotation = 0f
        });
    }

    [RelayCommand]
    private void DeleteText(TextElementViewModel element)
    {
        if (element == null || !TextElements.Contains(element))
        {
            return;
        }

        PushTextSnapshot();
        TextElements.Remove(element);
    }

    [RelayCommand]
    private void DuplicateText(TextElementViewModel element)
    {
        if (element == null || !TextElements.Contains(element))
        {
            return;
        }

        var nextOrder = PushTextSnapshot();

        TextElements.Add(new TextElementViewModel(Guid.NewGuid().ToString(), nextOrder, element.BaseFontSize)
        {
            Text = element.Text,
            X = element.X,
            Y = element.Y,
            Scale = element.Scale,
            ScaleXMultiplier = element.ScaleXMultiplier,
            ScaleYMultiplier = element.ScaleYMultiplier,
            Rotation = element.Rotation,
            Color = element.Color,
            Alpha = element.Alpha,
            Noise = element.Noise
        });
    }

    [RelayCommand]
    private async Task EditText(TextElementViewModel element)
    {
        if (element == null || !TextElements.Contains(element))
        {
            return;
        }

        var updatedText = await _popupService.DisplayPromptAsync(
            "Edit Text",
            "Update text or emoji:",
            placeholder: "Hello 👋",
            initialValue: element.Text);

        if (string.IsNullOrWhiteSpace(updatedText))
        {
            return;
        }

        var trimmed = updatedText.Trim();
        if (string.Equals(element.Text, trimmed, StringComparison.Ordinal))
        {
            return;
        }

        PushTextSnapshot();
        element.Text = trimmed;
    }

    [RelayCommand(CanExecute = nameof(HasSelectedText))]
    private async Task EditSelectedTextAsync()
    {
        if (SelectedTextElement != null)
        {
            await EditText(SelectedTextElement);
        }
    }

    [RelayCommand(CanExecute = nameof(HasSelectedText))]
    private void DeleteSelectedText()
    {
        if (SelectedTextElement != null)
        {
            var element = SelectedTextElement;
            SelectedTextElement = null;
            DeleteText(element);
        }
    }

    private void DeleteCanvasAction(CanvasActionViewModel action)
    {
        if (action == null
            || action is SnapshotCanvasActionViewModel
            || !CanvasActions.Contains(action))
        {
            return;
        }

        removeCanvasAction(action);
    }

    private void DuplicateCanvasAction(CanvasActionViewModel action)
    {
        if (action == null
            || action is SnapshotCanvasActionViewModel
            || !CanvasActions.Contains(action))
        {
            return;
        }

        var duplicatedAction = action.Clone();
        duplicatedAction.Order = getNextCanvasOrder();

        CanvasActions.Add(duplicatedAction);
    }

    private int PushTextSnapshot()
    {
        var nextOrder = getNextCanvasOrder();
        CanvasActions.Add(new TextSnapshotCanvasActionViewModel
        {
            Order = nextOrder,
            TextElementsSnapshot = TextElements
                .Select(cloneTextElement)
                .ToList()
        });

        return nextOrder;
    }

    private async Task<string?> pushSnapshotAsync(string description, bool includeCanvasActions)
    {
        var sourceBitmap = SourceBitmap;
        if (sourceBitmap == null) return null;

        var actionsToSave = includeCanvasActions ? CanvasActions.ToList() : null;
        var textElementsToSave = TextElements.Count > 0
            ? TextElements.Select(cloneTextElement).ToList()
            : null;
        var snapshotId = await _canvasHistoryService.SaveSnapshotAsync(sourceBitmap, actionsToSave, textElementsToSave);

        return snapshotId;
    }

    private void insertSnapshotMarker(string snapshotId, string description, bool includeCanvasActions)
    {
        CanvasActions.Add(new SnapshotCanvasActionViewModel
        {
            Order = getNextCanvasOrder(),
            SnapshotId = snapshotId,
            Description = description,
            IncludesCanvasActions = includeCanvasActions
        });
    }

    private void removeCanvasAction(CanvasActionViewModel action)
    {
        if (CanvasActions.Remove(action))
        {
            (action as IDisposable)?.Dispose();
        }
    }

    private void clearCanvasActions()
    {
        if (CanvasActions.Count == 0)
        {
            return;
        }

        var previousActions = CanvasActions.ToList();
        CanvasActions.Clear();

        foreach (var action in previousActions)
        {
            (action as IDisposable)?.Dispose();
        }
    }

    private void restoreCanvasActions(IEnumerable<CanvasActionViewModel>? actions)
    {
        clearCanvasActions();

        if (actions == null)
        {
            return;
        }

        foreach (var action in actions.OrderBy(action => action.Order))
        {
            CanvasActions.Add(action);
        }
    }

    private void restoreTextElements(IEnumerable<TextElementViewModel>? textElements)
    {
        TextElements.Clear();

        if (textElements == null)
        {
            return;
        }

        foreach (var textElement in textElements.OrderBy(textElement => textElement.Order))
        {
            TextElements.Add(textElement);
        }
    }

    private async Task clearAllActionsAndHistoryAsync()
    {
        clearRedoStack(deleteSnapshotsFromHistoryService: false);
        await _canvasHistoryService.ClearAllAsync();
        clearCanvasActions();
        TextElements.Clear();
        SelectedTextElement = null;
    }

    private int getNextCanvasOrder()
    {
        var nextCanvasActionOrder = CanvasActions.Count == 0 ? 0 : CanvasActions.Max(canvasAction => canvasAction.Order) + 1;
        var nextTextOrder = TextElements.Count == 0 ? 0 : checked((int)(TextElements.Max(textElement => textElement.Order) + 1));

        return Math.Max(nextCanvasActionOrder, nextTextOrder);
    }

    private static TextElementViewModel cloneTextElement(TextElementViewModel textElement)
    {
        return new TextElementViewModel(textElement.Id, textElement.Order, textElement.BaseFontSize)
        {
            Text = textElement.Text,
            X = textElement.X,
            Y = textElement.Y,
            Scale = textElement.Scale,
            ScaleXMultiplier = textElement.ScaleXMultiplier,
            ScaleYMultiplier = textElement.ScaleYMultiplier,
            Rotation = textElement.Rotation,
            Color = textElement.Color,
            Alpha = textElement.Alpha,
            Noise = textElement.Noise,
            IsSelected = false
        };
    }
}