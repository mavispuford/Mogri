using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.Mvvm.Messaging;
using Moq;
using Mogri.Enums;
using Mogri.Interfaces.Coordinators;
using Mogri.Interfaces.Services;
using Mogri.Messages;
using Mogri.Models;
using Mogri.ViewModels;
using SkiaSharp;
using Xunit;

namespace Mogri.Tests.ViewModels;

public class CanvasPageViewModelTests
{
    [Fact]
    public async Task UndoAndRedo_MaskStroke_RestoresWithoutDisposingUntilCleared()
    {
        // Arrange
        using var ctx = CreateViewModel();
        var stroke = CreateMaskStroke(order: 1);
        ctx.ViewModel.CanvasActions.Add(stroke);

        // Act
        await ctx.ViewModel.UndoCommand.ExecuteAsync(null);

        // Assert
        Assert.Empty(ctx.ViewModel.CanvasActions);
        Assert.False(ctx.ViewModel.CanUndo);
        Assert.True(ctx.ViewModel.CanRedo);

        // Act
        await ctx.ViewModel.RedoCommand.ExecuteAsync(null);

        // Assert
        Assert.Single(ctx.ViewModel.CanvasActions);
        Assert.Same(stroke, ctx.ViewModel.CanvasActions[0]);
        Assert.True(ctx.ViewModel.CanUndo);
        Assert.False(ctx.ViewModel.CanRedo);
    }

    [Fact]
    public async Task UndoAndRedo_TextEdit_RoundTripsTextElements()
    {
        // Arrange
        using var ctx = CreateViewModel();
        var textElement = new TextElementViewModel("text-1", 1) { Text = "Original", Color = Colors.White, Alpha = 1f };
        ctx.ViewModel.TextElements.Add(textElement);

        ctx.PopupService
            .Setup(p => p.DisplayPromptAsync("Edit Text", It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<int>(), It.IsAny<Keyboard?>(), "Original"))
            .ReturnsAsync("Updated");

        // Act
        await ctx.ViewModel.EditTextCommand.ExecuteAsync(textElement);
        Assert.Equal("Updated", ctx.ViewModel.TextElements[0].Text);

        await ctx.ViewModel.UndoCommand.ExecuteAsync(null);
        Assert.Equal("Original", ctx.ViewModel.TextElements[0].Text);

        await ctx.ViewModel.RedoCommand.ExecuteAsync(null);
        Assert.Equal("Updated", ctx.ViewModel.TextElements[0].Text);
    }

    [Fact]
    public async Task UndoAndRedo_BitmapSnapshot_SavesAndRestoresViaHistoryService()
    {
        // Arrange
        using var ctx = CreateViewModel();
        using var initialBitmap = CreateBitmap(SKColors.Red);
        using var restoredBitmap = CreateBitmap(SKColors.Blue);
        using var redoneBitmap = CreateBitmap(SKColors.Green);

        ctx.ViewModel.SourceBitmap?.Dispose();
        ctx.ViewModel.SourceBitmap = initialBitmap.Copy();
        ctx.ViewModel.CanvasActions.Add(new SnapshotCanvasActionViewModel
        {
            Order = 1,
            SnapshotId = "undo-snap",
            Description = "Smart Remove",
            IncludesCanvasActions = false
        });

        ctx.HistoryService
            .Setup(h => h.SaveSnapshotAsync(It.IsAny<SKBitmap>(), It.IsAny<IList<CanvasActionViewModel>?>(), It.IsAny<IList<TextElementViewModel>?>()))
            .ReturnsAsync("redo-snap");
        ctx.HistoryService
            .Setup(h => h.RestoreSnapshotAsync("undo-snap"))
            .ReturnsAsync((restoredBitmap.Copy(), (List<CanvasActionViewModel>?)null, (List<TextElementViewModel>?)null));
        ctx.HistoryService
            .Setup(h => h.RestoreSnapshotAsync("redo-snap"))
            .ReturnsAsync((redoneBitmap.Copy(), (List<CanvasActionViewModel>?)null, (List<TextElementViewModel>?)null));

        // Act
        await ctx.ViewModel.UndoCommand.ExecuteAsync(null);

        // Assert
        Assert.Equal(SKColors.Blue, ctx.ViewModel.SourceBitmap!.GetPixel(0, 0));
        Assert.True(ctx.ViewModel.CanRedo);

        // Act
        await ctx.ViewModel.RedoCommand.ExecuteAsync(null);

        // Assert
        Assert.Equal(SKColors.Green, ctx.ViewModel.SourceBitmap!.GetPixel(0, 0));
        Assert.True(ctx.ViewModel.CanUndo);
        Assert.False(ctx.ViewModel.CanRedo);
    }

    [Fact]
    public async Task NewActionAfterUndo_ClearsRedoStack()
    {
        // Arrange
        using var ctx = CreateViewModel();
        ctx.ViewModel.CanvasActions.Add(CreateMaskStroke(order: 1));
        await ctx.ViewModel.UndoCommand.ExecuteAsync(null);
        Assert.True(ctx.ViewModel.CanRedo);

        // Act
        ctx.ViewModel.CanvasActions.Add(CreateMaskStroke(order: 2));

        // Assert
        Assert.False(ctx.ViewModel.CanRedo);
    }

    [Fact]
    public void SelectedTextElement_ColorAlphaNoiseChanges_LiveUpdateSelectedElement()
    {
        // Arrange
        using var ctx = CreateViewModel();
        var textTool = ctx.ViewModel.AvailableTools.First(t => t.Type == ToolType.Text);
        ctx.ViewModel.CurrentTool = textTool;
        var textElement = new TextElementViewModel("text-1", 1)
        {
            Text = "Hello",
            Color = Colors.White,
            Alpha = 1f,
            Noise = 0.0
        };
        ctx.ViewModel.TextElements.Add(textElement);
        ctx.ViewModel.SelectedTextElement = textElement;

        // Act
        ctx.ViewModel.CurrentColor = Colors.Coral;
        ctx.ViewModel.CurrentAlpha = 0.4;
        ctx.ViewModel.CurrentAlpha = 0.6;
        ctx.ViewModel.ResetSelectedTextStyleUndoCapture();
        ctx.ViewModel.CurrentNoise = 0.7;

        // Assert
        Assert.Equal(Colors.Coral, textElement.Color);
        Assert.Equal(0.6f, textElement.Alpha, precision: 3);
        Assert.Equal(0.7, textElement.Noise, precision: 3);
        Assert.Equal(3, ctx.ViewModel.CanvasActions.OfType<TextSnapshotCanvasActionViewModel>().Count());
    }

    [Fact]
    public async Task SaveCommand_WithUnflattenedMasks_PromptsAndRespectsChoice()
    {
        // Arrange
        using var ctx = CreateViewModel();
        ctx.ViewModel.CanvasActions.Add(CreateMaskStroke(order: 1));
        ctx.PopupService
            .Setup(p => p.DisplayActionSheetAsync("Unflattened Paint/Masks", "Cancel", null, "Include Paint & Masks", "Base Image Only"))
            .ReturnsAsync("Include Paint & Masks");
        ctx.WorkflowCoordinator
            .Setup(w => w.SaveImageAsync(It.IsAny<SKBitmap>(), It.IsAny<IReadOnlyList<ICanvasRenderAction>?>(), true))
            .ReturnsAsync("saved.png");

        // Act
        await ctx.ViewModel.SaveCommand.ExecuteAsync(null);

        // Assert
        ctx.WorkflowCoordinator.Verify(
            w => w.SaveImageAsync(It.IsAny<SKBitmap>(), It.Is<IReadOnlyList<ICanvasRenderAction>?>(a => a != null && a.Count == 1), true),
            Times.Once);
    }

    [Fact]
    public async Task ApplyPaintAndMasksCommand_FlattensWithoutConfirmationAlertAndShowsToast()
    {
        // Arrange
        using var ctx = CreateViewModel();
        ctx.ViewModel.CanvasActions.Add(CreateMaskStroke(order: 1));
        ctx.HistoryService
            .Setup(h => h.SaveSnapshotAsync(It.IsAny<SKBitmap>(), It.IsAny<IList<CanvasActionViewModel>?>(), It.IsAny<IList<TextElementViewModel>?>()))
            .ReturnsAsync("flat-snap");
        ctx.WorkflowCoordinator
            .Setup(w => w.ApplyPaintAndMasksAsync(It.IsAny<CanvasFlattenWorkflowRequest>()))
            .ReturnsAsync(new CanvasFlattenWorkflowResult(CreateBitmap(SKColors.Gray), false));

        // Act
        await ctx.ViewModel.ApplyPaintAndMasksCommand.ExecuteAsync(null);

        // Assert
        ctx.PopupService.Verify(
            p => p.DisplayAlertAsync("Flatten Canvas?", It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>()),
            Times.Never);
        ctx.ToastService.Verify(t => t.ShowAsync("Canvas flattened. Tap Undo to revert."), Times.Once);
    }

    [Fact]
    public async Task SendToImageToImageCommand_WithMasks_DefaultsToInpaintWithoutActionSheet()
    {
        // Arrange
        using var ctx = CreateViewModel();
        ctx.ViewModel.CanvasActions.Add(CreateMaskStroke(order: 1));
        CanvasWorkflowRequest? captured = null;
        ctx.WorkflowCoordinator
            .Setup(w => w.CreateImageToImageNavigationAsync(It.IsAny<CanvasWorkflowRequest>()))
            .Callback<CanvasWorkflowRequest>(r => captured = r)
            .ReturnsAsync((CanvasWorkflowNavigationResult?)null);

        // Act
        await ctx.ViewModel.SendToImageToImageCommand.ExecuteAsync(null);

        // Assert
        Assert.NotNull(captured);
        Assert.Equal(CanvasUseMode.Inpaint, captured!.CanvasUseMode);
        ctx.PopupService.Verify(
            p => p.DisplayActionSheetAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<string[]>()),
            Times.Never);
        ctx.PopupService.Verify(
            p => p.ShowPopupForResultAsync("CanvasSendModePopup", It.IsAny<IDictionary<string, object>?>()),
            Times.Never);
    }

    [Fact]
    public async Task SendToImageToImageWithOptionsCommand_WithMasks_OpensModePopupAndUsesSelectedMode()
    {
        // Arrange
        using var ctx = CreateViewModel();
        ctx.ViewModel.CanvasActions.Add(CreateMaskStroke(order: 1));
        IDictionary<string, object>? popupParams = null;
        CanvasWorkflowRequest? capturedRequest = null;

        ctx.PopupService
            .Setup(p => p.ShowPopupForResultAsync("CanvasSendModePopup", It.IsAny<IDictionary<string, object>?>()))
            .Callback<string, IDictionary<string, object>?>((_, parameters) => popupParams = parameters)
            .ReturnsAsync(CanvasUseMode.MaskOnly);
        ctx.WorkflowCoordinator
            .Setup(w => w.CreateImageToImageNavigationAsync(It.IsAny<CanvasWorkflowRequest>()))
            .Callback<CanvasWorkflowRequest>(request => capturedRequest = request)
            .ReturnsAsync((CanvasWorkflowNavigationResult?)null);

        // Act
        await ctx.ViewModel.SendToImageToImageWithOptionsCommand.ExecuteAsync(null);

        // Assert
        Assert.NotNull(popupParams);
        Assert.Equal("Send Canvas As", popupParams![NavigationParams.OptionTitle]);
        Assert.False(Assert.IsType<bool>(popupParams[NavigationParams.IsBoundingBoxSnip]));
        Assert.NotNull(capturedRequest);
        Assert.Equal(CanvasUseMode.MaskOnly, capturedRequest!.CanvasUseMode);
    }

    [Fact]
    public async Task BeginCropImageRectWithOptionsCommand_WithMasks_OpensModePopupAndRespectsCancel()
    {
        // Arrange
        using var ctx = CreateViewModel();
        ctx.ViewModel.CanvasActions.Add(CreateMaskStroke(order: 1));
        IDictionary<string, object>? popupParams = null;

        ctx.PopupService
            .Setup(p => p.ShowPopupForResultAsync("CanvasSendModePopup", It.IsAny<IDictionary<string, object>?>()))
            .Callback<string, IDictionary<string, object>?>((_, parameters) => popupParams = parameters)
            .ReturnsAsync((object?)null);

        // Act
        await ctx.ViewModel.BeginCropImageRectWithOptionsCommand.ExecuteAsync(null);

        // Assert
        Assert.NotNull(popupParams);
        Assert.Equal("Snip Selection As", popupParams![NavigationParams.OptionTitle]);
        Assert.True(Assert.IsType<bool>(popupParams[NavigationParams.IsBoundingBoxSnip]));
        ctx.WorkflowCoordinator.Verify(w => w.CreateCropNavigationAsync(It.IsAny<CanvasCropWorkflowRequest>()), Times.Never);
    }

    [Fact]
    public async Task BeginCropImageRectCommand_ReturnAfterSwitchingTool_StitchesIntoOriginalBoundingBox()
    {
        // Arrange
        using var ctx = CreateViewModel();
        ctx.ViewModel.BoundingBox = new SKRect(10, 20, 110, 120);
        ctx.ViewModel.BoundingBoxScale = 2.0;

        ctx.WorkflowCoordinator
            .Setup(w => w.CreateCropNavigationAsync(It.IsAny<CanvasCropWorkflowRequest>()))
            .ReturnsAsync((CanvasWorkflowNavigationResult?)null);

        using var stitchSource = CreateBitmap(SKColors.Red);
        using var stitchImage = SKImage.FromBitmap(stitchSource);
        using var data = stitchImage.Encode(SKEncodedImageFormat.Png, 100);
        var pngBytes = data.ToArray();
        ctx.ImageService
            .Setup(s => s.GetStreamFromContentTypeStringAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => new MemoryStream(pngBytes));
        ctx.HistoryService
            .Setup(h => h.SaveSnapshotAsync(It.IsAny<SKBitmap>(), It.IsAny<IList<CanvasActionViewModel>?>(), It.IsAny<IList<TextElementViewModel>?>()))
            .ReturnsAsync("stitch-snap");
        var stitchedBitmap = CreateBitmap(SKColors.Green);
        var sourceBitmapReplaced = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        ctx.ViewModel.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName == nameof(CanvasPageViewModel.SourceBitmap) &&
                ReferenceEquals(ctx.ViewModel.SourceBitmap, stitchedBitmap))
            {
                sourceBitmapReplaced.TrySetResult(true);
            }
        };

        ctx.CanvasBitmapService
            .Setup(s => s.StitchBitmapIntoSource(It.IsAny<SKBitmap>(), It.IsAny<SKBitmap>(), new SKRect(10, 20, 110, 120), 2.0, It.IsAny<double>()))
            .Returns(stitchedBitmap);

        await ctx.ViewModel.BeginCropImageRectCommand.ExecuteAsync(null);
        // Switch away from BoundingBox tool before returning!
        ctx.ViewModel.CurrentTool = ctx.ViewModel.AvailableTools.First(t => t.Type == ToolType.PaintBrush);

        // Act
        ctx.ViewModel.ApplyQueryAttributes(new Dictionary<string, object>
        {
            { NavigationParams.CanvasImageString, "data:image/png;base64," + Convert.ToBase64String(pngBytes) },
            { NavigationParams.IsBoundingBoxSnip, true }
        });
        await sourceBitmapReplaced.Task.WaitAsync(TimeSpan.FromSeconds(2));

        // Assert
        Assert.Same(stitchedBitmap, ctx.ViewModel.SourceBitmap);
        ctx.CanvasBitmapService.Verify(
            s => s.StitchBitmapIntoSource(It.IsAny<SKBitmap>(), It.IsAny<SKBitmap>(), new SKRect(10, 20, 110, 120), 2.0, It.IsAny<double>()),
            Times.Once);
    }

    [Fact]
    public void ToggleSegmentationAddCommand_DoesNotResetCoordinator()
    {
        // Arrange
        using var ctx = CreateViewModel();

        // Act
        ctx.ViewModel.ToggleSegmentationAddCommand.Execute(null);

        // Assert
        Assert.False(ctx.ViewModel.SegmentationAdd);
        Assert.Equal("Sub", ctx.ViewModel.SegmentationModeLabel);
        ctx.SegmentationCoordinator.Verify(c => c.Reset(), Times.Never);
    }

    [Fact]
    public async Task PatchCommand_WithOnlySnapshotActions_ShowsNothingToRemoveAlert()
    {
        // Arrange
        using var ctx = CreateViewModel();
        ctx.ViewModel.CanvasActions.Add(new SnapshotCanvasActionViewModel { Order = 1, SnapshotId = "s1", Description = "Snap" });

        // Act
        await ctx.ViewModel.PatchCommand.ExecuteAsync(null);

        // Assert
        ctx.PopupService.Verify(
            p => p.DisplayAlertAsync("Info", "Nothing to remove! Paint or select a mask first.", "OK"),
            Times.Once);
        ctx.WorkflowCoordinator.Verify(w => w.PatchAsync(It.IsAny<CanvasPatchWorkflowRequest>()), Times.Never);
    }

    [Fact]
    public async Task PatchCommand_AwaitsPendingSetImageViaCoordinator()
    {
        // Arrange
        using var ctx = CreateViewModel();
        ctx.ViewModel.CanvasActions.Add(CreateMaskStroke(order: 1));
        ctx.SegmentationCoordinator
            .Setup(c => c.WaitForPendingSetImageAsync(It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);
        ctx.HistoryService
            .Setup(h => h.SaveSnapshotAsync(It.IsAny<SKBitmap>(), It.IsAny<IList<CanvasActionViewModel>?>(), It.IsAny<IList<TextElementViewModel>?>()))
            .ReturnsAsync("patch-snap");
        ctx.WorkflowCoordinator
            .Setup(w => w.PatchAsync(It.IsAny<CanvasPatchWorkflowRequest>()))
            .ReturnsAsync(new CanvasPatchWorkflowResult(CreateBitmap(SKColors.Yellow)));

        // Act
        await ctx.ViewModel.PatchCommand.ExecuteAsync(null);

        // Assert
        ctx.SegmentationCoordinator.Verify(c => c.WaitForPendingSetImageAsync(It.IsAny<CancellationToken>()), Times.Once);
        ctx.WorkflowCoordinator.Verify(w => w.PatchAsync(It.IsAny<CanvasPatchWorkflowRequest>()), Times.Once);
    }

    [Fact]
    public async Task UndoAndRedo_FlattenSnapshot_DoesNotIncludeDeletedSnapshotMarkerInRedoSnapshot()
    {
        // Arrange
        using var ctx = CreateViewModel();
        using var initialBitmap = CreateBitmap(SKColors.Red);
        using var restoredBitmap = CreateBitmap(SKColors.Blue);
        using var redoneBitmap = CreateBitmap(SKColors.Green);
        List<CanvasActionViewModel>? capturedRedoActions = null;

        ctx.ViewModel.SourceBitmap?.Dispose();
        ctx.ViewModel.SourceBitmap = initialBitmap.Copy();
        var flattenSnapshot = new SnapshotCanvasActionViewModel
        {
            Order = 1,
            SnapshotId = "flatten-snap",
            Description = "Flatten",
            IncludesCanvasActions = true
        };
        ctx.ViewModel.CanvasActions.Add(flattenSnapshot);

        ctx.HistoryService
            .Setup(h => h.SaveSnapshotAsync(It.IsAny<SKBitmap>(), It.IsAny<IList<CanvasActionViewModel>?>(), It.IsAny<IList<TextElementViewModel>?>()))
            .Callback<SKBitmap, IList<CanvasActionViewModel>?, IList<TextElementViewModel>?>((_, actions, _) =>
            {
                capturedRedoActions = actions?.ToList();
            })
            .ReturnsAsync("redo-flatten-snap");
        ctx.HistoryService
            .Setup(h => h.RestoreSnapshotAsync("flatten-snap"))
            .ReturnsAsync((restoredBitmap.Copy(), new List<CanvasActionViewModel>(), new List<TextElementViewModel>()));
        ctx.HistoryService
            .Setup(h => h.RestoreSnapshotAsync("redo-flatten-snap"))
            .ReturnsAsync((redoneBitmap.Copy(), new List<CanvasActionViewModel>(), new List<TextElementViewModel>()));

        // Act
        await ctx.ViewModel.UndoCommand.ExecuteAsync(null);
        await ctx.ViewModel.RedoCommand.ExecuteAsync(null);

        // Assert
        Assert.NotNull(capturedRedoActions);
        Assert.DoesNotContain(capturedRedoActions!, a => a is SnapshotCanvasActionViewModel s && s.SnapshotId == "flatten-snap");
        Assert.Single(ctx.ViewModel.CanvasActions.OfType<SnapshotCanvasActionViewModel>());
    }

    [Fact]
    public async Task Undo_WhenSnapshotMissingOrEvicted_PreservesActiveTextAndActions()
    {
        // Arrange
        using var ctx = CreateViewModel();
        var textElement = new TextElementViewModel("text-1", 1) { Text = "Keep me" };
        ctx.ViewModel.TextElements.Add(textElement);
        ctx.ViewModel.CanvasActions.Add(new SnapshotCanvasActionViewModel
        {
            Order = 2,
            SnapshotId = "evicted-snap",
            Description = "Flatten",
            IncludesCanvasActions = true
        });

        ctx.HistoryService
            .Setup(h => h.SaveSnapshotAsync(It.IsAny<SKBitmap>(), It.IsAny<IList<CanvasActionViewModel>?>(), It.IsAny<IList<TextElementViewModel>?>()))
            .ReturnsAsync("temp-redo-snap");
        ctx.HistoryService
            .Setup(h => h.RestoreSnapshotAsync("evicted-snap"))
            .ReturnsAsync(((SKBitmap?)null, (List<CanvasActionViewModel>?)null, (List<TextElementViewModel>?)null));

        // Act
        await ctx.ViewModel.UndoCommand.ExecuteAsync(null);

        // Assert
        Assert.Single(ctx.ViewModel.TextElements);
        Assert.Equal("Keep me", ctx.ViewModel.TextElements[0].Text);
        Assert.Empty(ctx.ViewModel.CanvasActions);
        Assert.False(ctx.ViewModel.CanRedo);
        ctx.HistoryService.Verify(h => h.SaveSnapshotAsync(It.IsAny<SKBitmap>(), It.IsAny<IList<CanvasActionViewModel>?>(), It.IsAny<IList<TextElementViewModel>?>()), Times.Never);
        ctx.HistoryService.Verify(h => h.DeleteSnapshotAsync("temp-redo-snap"), Times.Never);
    }

    [Fact]
    public async Task UndoAndRedo_BitmapSnapshot_RestoresBeforeSavingNewSnapshot()
    {
        // Arrange
        using var ctx = CreateViewModel();
        var callOrder = new List<string>();
        ctx.ViewModel.CanvasActions.Add(new SnapshotCanvasActionViewModel
        {
            Order = 1,
            SnapshotId = "orig-snap",
            Description = "Flatten",
            IncludesCanvasActions = false
        });

        ctx.HistoryService
            .Setup(h => h.RestoreSnapshotAsync(It.IsAny<string>()))
            .Callback<string>(id => callOrder.Add($"restore:{id}"))
            .ReturnsAsync((CreateBitmap(SKColors.Blue), (List<CanvasActionViewModel>?)null, (List<TextElementViewModel>?)null));
        ctx.HistoryService
            .Setup(h => h.SaveSnapshotAsync(It.IsAny<SKBitmap>(), It.IsAny<IList<CanvasActionViewModel>?>(), It.IsAny<IList<TextElementViewModel>?>()))
            .Callback(() => callOrder.Add("save"))
            .ReturnsAsync("redo-snap");

        // Act
        await ctx.ViewModel.UndoCommand.ExecuteAsync(null);
        await ctx.ViewModel.RedoCommand.ExecuteAsync(null);

        // Assert
        Assert.Equal(["restore:orig-snap", "save", "restore:redo-snap", "save"], callOrder);
    }

    [Fact]
    public async Task ShowHistoryCommand_WhenTopSnapshotUnavailable_RemovesDeadMarker()
    {
        // Arrange
        using var ctx = CreateViewModel();
        var deadSnapshot = new SnapshotCanvasActionViewModel
        {
            Order = 1,
            SnapshotId = "missing-snap",
            Description = "Flatten"
        };
        ctx.ViewModel.CanvasActions.Add(deadSnapshot);
        Func<SnapshotCanvasActionViewModel, Task>? onSnapshotDelete = null;

        ctx.PopupService
            .Setup(p => p.ShowPopupAsync("CanvasHistoryPopup", It.IsAny<IDictionary<string, object>>()))
            .Callback<string, IDictionary<string, object>>((_, parameters) =>
            {
                onSnapshotDelete = parameters["OnSnapshotDelete"] as Func<SnapshotCanvasActionViewModel, Task>;
            })
            .Returns(Task.CompletedTask);
        ctx.HistoryService
            .Setup(h => h.RestoreSnapshotAsync("missing-snap"))
            .ReturnsAsync(((SKBitmap?)null, (List<CanvasActionViewModel>?)null, (List<TextElementViewModel>?)null));

        await ctx.ViewModel.ShowHistoryCommand.ExecuteAsync(null);
        Assert.NotNull(onSnapshotDelete);

        // Act
        await onSnapshotDelete!(deadSnapshot);

        // Assert
        Assert.Empty(ctx.ViewModel.CanvasActions);
        ctx.ToastService.Verify(t => t.ShowAsync("That checkpoint is no longer available."), Times.Once);
    }

    [Fact]
    public async Task BeginCropImageRectCommand_WhenStitchReturnsNull_PreservesSourceBitmap()
    {
        // Arrange
        using var ctx = CreateViewModel();
        var originalBitmap = ctx.ViewModel.SourceBitmap;
        ctx.ViewModel.BoundingBox = new SKRect(10, 20, 110, 120);
        ctx.ViewModel.BoundingBoxScale = 2.0;

        ctx.WorkflowCoordinator
            .Setup(w => w.CreateCropNavigationAsync(It.IsAny<CanvasCropWorkflowRequest>()))
            .ReturnsAsync((CanvasWorkflowNavigationResult?)null);

        using var stitchSource = CreateBitmap(SKColors.Red);
        using var stitchImage = SKImage.FromBitmap(stitchSource);
        using var data = stitchImage.Encode(SKEncodedImageFormat.Png, 100);
        var pngBytes = data.ToArray();
        ctx.ImageService
            .Setup(s => s.GetStreamFromContentTypeStringAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => new MemoryStream(pngBytes));
        ctx.HistoryService
            .Setup(h => h.SaveSnapshotAsync(It.IsAny<SKBitmap>(), It.IsAny<IList<CanvasActionViewModel>?>(), It.IsAny<IList<TextElementViewModel>?>()))
            .ReturnsAsync("stitch-snap");

        var stitchCalled = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        ctx.CanvasBitmapService
            .Setup(s => s.StitchBitmapIntoSource(It.IsAny<SKBitmap>(), It.IsAny<SKBitmap>(), It.IsAny<SKRect>(), It.IsAny<double>(), It.IsAny<double>()))
            .Returns(() =>
            {
                stitchCalled.TrySetResult(true);
                return null!;
            });

        await ctx.ViewModel.BeginCropImageRectCommand.ExecuteAsync(null);

        // Act
        ctx.ViewModel.ApplyQueryAttributes(new Dictionary<string, object>
        {
            { NavigationParams.CanvasImageString, "data:image/png;base64," + Convert.ToBase64String(pngBytes) },
            { NavigationParams.IsBoundingBoxSnip, true }
        });
        await stitchCalled.Task.WaitAsync(TimeSpan.FromSeconds(2));
        await Task.Delay(50);

        // Assert
        Assert.Same(originalBitmap, ctx.ViewModel.SourceBitmap);
        Assert.Empty(ctx.ViewModel.CanvasActions);
    }

    [Fact]
    public async Task ShowColorPickerCommand_WithSelectedTextElement_UpdatesSelectedTextColorAndPushesUndoSnapshot()
    {
        // Arrange
        using var ctx = CreateViewModel();
        ctx.ViewModel.CurrentTool = ctx.ViewModel.AvailableTools.First(t => t.Type == ToolType.Text);
        var textElement = new TextElementViewModel("text-color-1", 1)
        {
            Text = "Hello",
            Color = Colors.White
        };
        ctx.ViewModel.TextElements.Add(textElement);
        ctx.ViewModel.SelectedTextElement = textElement;

        ctx.PopupService
            .Setup(p => p.ShowPopupForResultAsync("ColorPickerPopup", It.IsAny<IDictionary<string, object>>()))
            .ReturnsAsync(Colors.Coral);

        // Act
        await ctx.ViewModel.ShowColorPickerCommand.ExecuteAsync(null);

        // Assert
        Assert.Equal(Colors.Coral, textElement.Color);
        Assert.Equal(Colors.Coral, ctx.ViewModel.CurrentColor);
        var snapshot = Assert.Single(ctx.ViewModel.CanvasActions.OfType<TextSnapshotCanvasActionViewModel>());
        Assert.Equal(Colors.White, snapshot.TextElementsSnapshot[0].Color);
    }

    [Fact]
    public async Task ShowColorPickerCommand_ExtractsPaletteLazilyAndCachesPerSourceBitmapVersion()
    {
        // Arrange
        using var ctx = CreateViewModel();
        var extractedPalette = new List<Color> { Colors.Red, Colors.Blue };
        List<Color>? passedPalette = null;

        ctx.ImageService
            .Setup(s => s.ExtractColorPalette(It.IsAny<SKBitmap>(), It.IsAny<int>()))
            .Returns(extractedPalette);
        ctx.PopupService
            .Setup(p => p.ShowPopupForResultAsync("ColorPickerPopup", It.IsAny<IDictionary<string, object>>()))
            .Callback<string, IDictionary<string, object>>((_, parameters) =>
            {
                passedPalette = parameters[NavigationParams.ColorPalette] as List<Color>;
            })
            .ReturnsAsync((object?)null);

        // Assert: SourceBitmap set during constructor must not trigger eager extraction.
        ctx.ImageService.Verify(s => s.ExtractColorPalette(It.IsAny<SKBitmap>(), It.IsAny<int>()), Times.Never);

        // Act: first open extracts once.
        await ctx.ViewModel.ShowColorPickerCommand.ExecuteAsync(null);
        // Second open on same SourceBitmap reuses cached palette.
        await ctx.ViewModel.ShowColorPickerCommand.ExecuteAsync(null);

        // Assert
        ctx.ImageService.Verify(s => s.ExtractColorPalette(It.IsAny<SKBitmap>(), It.IsAny<int>()), Times.Once);
        Assert.Same(extractedPalette, passedPalette);

        // Act: replacing SourceBitmap invalidates cache; next open re-extracts.
        var previousBitmap = ctx.ViewModel.SourceBitmap;
        ctx.ViewModel.SourceBitmap = CreateBitmap(SKColors.Green);
        previousBitmap?.Dispose();
        ctx.ImageService.Verify(s => s.ExtractColorPalette(It.IsAny<SKBitmap>(), It.IsAny<int>()), Times.Once);

        await ctx.ViewModel.ShowColorPickerCommand.ExecuteAsync(null);

        // Assert
        ctx.ImageService.Verify(s => s.ExtractColorPalette(It.IsAny<SKBitmap>(), It.IsAny<int>()), Times.Exactly(2));
    }

    [Fact]
    public void MaskLineViewModel_IncrementalPointAppend_MatchesFullPathAndDisposesCleanly()
    {
        // Arrange
        var points = new List<SKPoint>
        {
            new(5, 10),
            new(20, 15),
            new(35, 30),
            new(48, 22),
            new(58, 45)
        };

        using var incrementalLine = new MaskLineViewModel
        {
            CanvasActionType = CanvasActionType.Mask,
            Alpha = 1f,
            BrushSize = 6f,
            Color = Colors.Red,
            MaskEffect = MaskEffect.Paint
        };

        var info = new SKImageInfo(64, 64, SKColorType.Rgba8888, SKAlphaType.Premul);
        using var incrementalBitmap = new SKBitmap(info);
        using var incrementalCanvas = new SKCanvas(incrementalBitmap);

        // Act: append incrementally and render after each point, then finalize.
        incrementalCanvas.Clear(SKColors.Transparent);
        incrementalLine.Path.Add(points[0]);
        incrementalLine.Execute(incrementalCanvas, info, isSaving: true);
        incrementalLine.Path.Add(points[1]);
        incrementalLine.Execute(incrementalCanvas, info, isSaving: true);
        incrementalLine.Path.Add(points[2]);
        incrementalLine.Execute(incrementalCanvas, info, isSaving: true);
        incrementalLine.Path.Add(points[3]);
        incrementalLine.Execute(incrementalCanvas, info, isSaving: true);
        incrementalLine.Path.Add(points[4]);
        incrementalLine.FinalizePath();

        incrementalCanvas.Clear(SKColors.Transparent);
        incrementalLine.Execute(incrementalCanvas, info, isSaving: true);

        using var referenceBitmap = new SKBitmap(info);
        using var referenceCanvas = new SKCanvas(referenceBitmap);
        referenceCanvas.Clear(SKColors.Transparent);
        using var referencePath = Mogri.Helpers.MaskStrokePathHelper.BuildStrokePath(points);
        using var referencePaint = new SKPaint
        {
            IsAntialias = false,
            Style = SKPaintStyle.Stroke,
            StrokeWidth = 6f,
            StrokeCap = SKStrokeCap.Round,
            StrokeMiter = 0,
            StrokeJoin = SKStrokeJoin.Round,
            BlendMode = SKBlendMode.SrcOver,
            Color = new SKColor(255, 0, 0, 255)
        };
        referenceCanvas.DrawPath(referencePath!, referencePaint);

        // Assert
        Assert.Equal(referenceBitmap.GetPixelSpan().ToArray(), incrementalBitmap.GetPixelSpan().ToArray());
    }

    [Fact]
    public void SegmentationMaskViewModel_SolidTintFastPath_TintsOpaquePixelsAndDisposesBitmap()
    {
        // Arrange
        var maskBitmap = new SKBitmap(8, 8, SKColorType.Rgba8888, SKAlphaType.Premul);
        maskBitmap.Erase(SKColors.Transparent);
        maskBitmap.SetPixel(2, 2, SKColors.White);

        using var target = new SKBitmap(8, 8, SKColorType.Rgba8888, SKAlphaType.Premul);
        using var canvas = new SKCanvas(target);
        canvas.Clear(SKColors.Transparent);

        var viewModel = new SegmentationMaskViewModel
        {
            CanvasActionType = CanvasActionType.Mask,
            Alpha = 1f,
            Color = Colors.Red,
            Noise = 0d,
            Bitmap = maskBitmap
        };

        // Act
        viewModel.Execute(canvas, target.Info, isSaving: true);
        var tintedPixel = target.GetPixel(2, 2);
        var emptyPixel = target.GetPixel(0, 0);
        viewModel.Dispose();

        // Assert
        Assert.Equal((byte)255, tintedPixel.Red);
        Assert.Equal((byte)0, tintedPixel.Green);
        Assert.Equal((byte)0, tintedPixel.Blue);
        Assert.Equal((byte)255, tintedPixel.Alpha);
        Assert.Equal((byte)0, emptyPixel.Alpha);
        Assert.Equal(IntPtr.Zero, maskBitmap.Handle);
    }

    [Fact]
    public void Constructor_WithDefaultPaintBrushTool_DoesNotStartSegmentationOnBlankCanvas()
    {
        // Arrange & Act
        using var ctx = CreateViewModel();

        // Assert
        Assert.Equal(ToolType.PaintBrush, ctx.ViewModel.CurrentTool.Type);
        ctx.SegmentationCoordinator.Verify(c => c.SetImageAsync(It.IsAny<SKBitmap>()), Times.Never);
    }

    [Fact]
    public async Task SelectTool_MagicWandOnBlankCanvas_TriggersSetImage()
    {
        // Arrange
        using var ctx = CreateViewModel();
        var setImageCalled = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        ctx.SegmentationCoordinator
            .Setup(c => c.SetImageAsync(It.IsAny<SKBitmap>()))
            .Callback(() => setImageCalled.TrySetResult(true))
            .Returns(Task.CompletedTask);
        var magicWandTool = ctx.ViewModel.AvailableTools.First(t => t.Type == ToolType.MagicWand);

        // Act
        ctx.ViewModel.SelectToolCommand.Execute(magicWandTool);
        await setImageCalled.Task.WaitAsync(TimeSpan.FromSeconds(2));

        // Assert
        ctx.SegmentationCoordinator.Verify(c => c.SetImageAsync(It.IsAny<SKBitmap>()), Times.Once);
    }

    [Fact]
    public async Task SelectTool_SwitchAwayAndBackWithoutBitmapChange_DoesNotReEncode()
    {
        // Arrange
        using var ctx = CreateViewModel();
        var setImageCalled = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        ctx.SegmentationCoordinator
            .Setup(c => c.SetImageAsync(It.IsAny<SKBitmap>()))
            .Returns(() =>
            {
                ctx.SegmentationCoordinator.Raise(
                    c => c.ImageStateChanged += null,
                    new CanvasSegmentationImageStateChangedEventArgs(isSettingImage: false, hasSegmentationImage: true));
                setImageCalled.TrySetResult(true);
                return Task.CompletedTask;
            });

        var magicWandTool = ctx.ViewModel.AvailableTools.First(t => t.Type == ToolType.MagicWand);
        var brushTool = ctx.ViewModel.AvailableTools.First(t => t.Type == ToolType.PaintBrush);

        // Act
        ctx.ViewModel.SelectToolCommand.Execute(magicWandTool);
        await setImageCalled.Task.WaitAsync(TimeSpan.FromSeconds(2));
        ctx.ViewModel.SelectToolCommand.Execute(brushTool);
        ctx.ViewModel.SelectToolCommand.Execute(magicWandTool);

        // Assert
        ctx.SegmentationCoordinator.Verify(c => c.SetImageAsync(It.IsAny<SKBitmap>()), Times.Once);
    }

    [Fact]
    public async Task OnNavigatedFromAsync_UnloadsSegmentationCoordinator()
    {
        // Arrange
        using var ctx = CreateViewModel();
        ctx.SegmentationCoordinator
            .Setup(c => c.UnloadAsync())
            .Returns(Task.CompletedTask);

        // Act
        await ctx.ViewModel.OnNavigatedFromAsync();

        // Assert
        ctx.SegmentationCoordinator.Verify(c => c.UnloadAsync(), Times.Once);
    }

    [Fact]
    public void AppLifecycleMessage_WhenBackgrounded_UnloadsSegmentationCoordinator()
    {
        // Arrange
        using var ctx = CreateViewModel();
        ctx.SegmentationCoordinator
            .Setup(c => c.UnloadAsync())
            .Returns(Task.CompletedTask);

        // Act
        WeakReferenceMessenger.Default.Send(new AppLifecycleMessage(false));

        // Assert
        ctx.SegmentationCoordinator.Verify(c => c.UnloadAsync(), Times.Once);
    }

    [Fact]
    public async Task DoSegmentationCommand_WhileSettingImage_WaitsAndSegmentsWithoutAlert()
    {
        // Arrange
        using var ctx = CreateViewModel();
        var isReady = false;
        ctx.ViewModel.SettingSegmentationImage = true;
        ctx.SegmentationCoordinator
            .SetupGet(c => c.HasSegmentationImage)
            .Returns(() => isReady);
        ctx.SegmentationCoordinator
            .Setup(c => c.WaitForPendingSetImageAsync(It.IsAny<CancellationToken>()))
            .Callback(() =>
            {
                isReady = true;
                ctx.ViewModel.HasSegmentationImage = true;
                ctx.ViewModel.SettingSegmentationImage = false;
            })
            .Returns(Task.CompletedTask);
        ctx.SegmentationCoordinator
            .Setup(c => c.DoSegmentationAsync(It.IsAny<CanvasSegmentationRequest>()))
            .ReturnsAsync(new CanvasSegmentationMaskUpdateResult(CreateBitmap(SKColors.Red)));

        // Act
        await ctx.ViewModel.DoSegmentationCommand.ExecuteAsync([new SKPoint(5, 5)]);

        // Assert
        ctx.SegmentationCoordinator.Verify(c => c.WaitForPendingSetImageAsync(It.IsAny<CancellationToken>()), Times.Once);
        ctx.SegmentationCoordinator.Verify(c => c.DoSegmentationAsync(It.IsAny<CanvasSegmentationRequest>()), Times.Once);
        ctx.PopupService.Verify(p => p.DisplayAlertAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>()), Times.Never);
    }

    [Fact]
    public async Task MaskAndSegmentationActions_ConcurrentExecute_CompletesWithoutException()
    {
        // Arrange
        using var maskLine = new MaskLineViewModel
        {
            Alpha = 1f,
            BrushSize = 4f,
            Color = Colors.White,
            MaskEffect = MaskEffect.Paint,
            Path = [new SKPoint(0, 0), new SKPoint(10, 10), new SKPoint(20, 5), new SKPoint(30, 15)]
        };
        using var segMask = new SegmentationMaskViewModel
        {
            Alpha = 0.8f,
            Color = Colors.Red,
            Bitmap = CreateBitmap(SKColors.White)
        };
        var info = new SKImageInfo(32, 32, SKColorType.Rgba8888, SKAlphaType.Premul);

        // Act
        var tasks = Enumerable.Range(0, 8)
            .Select(_ => Task.Run(() =>
            {
                using var surface = SKSurface.Create(info);
                maskLine.Execute(surface.Canvas, info, isSaving: false);
                segMask.Execute(surface.Canvas, info, isSaving: true);
            }))
            .ToArray();

        var exception = await Record.ExceptionAsync(() => Task.WhenAll(tasks));

        // Assert
        Assert.Null(exception);
    }

    private sealed class TestContext(
        CanvasPageViewModel viewModel,
        Mock<ICanvasSegmentationCoordinator> segmentationCoordinator,
        Mock<ICanvasWorkflowCoordinator> workflowCoordinator,
        Mock<ICanvasBitmapService> canvasBitmapService,
        Mock<ICanvasHistoryService> historyService,
        Mock<IImageService> imageService,
        Mock<IPopupService> popupService,
        Mock<IToastService> toastService) : IDisposable
    {
        public CanvasPageViewModel ViewModel { get; } = viewModel;
        public Mock<ICanvasSegmentationCoordinator> SegmentationCoordinator { get; } = segmentationCoordinator;
        public Mock<ICanvasWorkflowCoordinator> WorkflowCoordinator { get; } = workflowCoordinator;
        public Mock<ICanvasBitmapService> CanvasBitmapService { get; } = canvasBitmapService;
        public Mock<ICanvasHistoryService> HistoryService { get; } = historyService;
        public Mock<IImageService> ImageService { get; } = imageService;
        public Mock<IPopupService> PopupService { get; } = popupService;
        public Mock<IToastService> ToastService { get; } = toastService;

        public void Dispose()
        {
            WeakReferenceMessenger.Default.UnregisterAll(ViewModel);
            foreach (var action in ViewModel.CanvasActions)
            {
                (action as IDisposable)?.Dispose();
            }

            ViewModel.SegmentationBitmap?.Dispose();
            ViewModel.SegmentationBitmap = null;
            ViewModel.SourceBitmap?.Dispose();
            ViewModel.SourceBitmap = null;
        }
    }

    private static TestContext CreateViewModel()
    {
        var segmentationCoordinator = new Mock<ICanvasSegmentationCoordinator>();
        var workflowCoordinator = new Mock<ICanvasWorkflowCoordinator>();
        var canvasBitmapService = new Mock<ICanvasBitmapService>();
        var historyService = new Mock<ICanvasHistoryService>();
        var imageService = new Mock<IImageService>();
        var popupService = new Mock<IPopupService>();
        var toastService = new Mock<IToastService>();
        var mainThreadService = new Mock<IMainThreadService>();

        mainThreadService
            .Setup(m => m.InvokeOnMainThreadAsync(It.IsAny<Action>()))
            .Returns<Action>(action =>
            {
                action();
                return Task.CompletedTask;
            });

        var viewModel = new CanvasPageViewModel(
            new Mock<ICanvasActionBitmapService>().Object,
            segmentationCoordinator.Object,
            workflowCoordinator.Object,
            new Mock<IFileService>().Object,
            popupService.Object,
            imageService.Object,
            canvasBitmapService.Object,
            new Mock<IPatchService>().Object,
            historyService.Object,
            toastService.Object,
            new Mock<IHapticsService>().Object,
            mainThreadService.Object,
            new Mock<INavigationService>().Object,
            new Mock<ILoadingCoordinator>().Object);

        viewModel.PrepareForSavingCommand = new AsyncRelayCommand<IAsyncRelayCommand>(async callback =>
        {
            if (callback != null)
            {
                await callback.ExecuteAsync(new CanvasCaptureResult());
            }
        });

        return new TestContext(viewModel, segmentationCoordinator, workflowCoordinator, canvasBitmapService, historyService, imageService, popupService, toastService);
    }

    private static MaskLineViewModel CreateMaskStroke(int order)
    {
        return new MaskLineViewModel
        {
            CanvasActionType = CanvasActionType.Mask,
            Order = order,
            Alpha = 0.5f,
            BrushSize = 10f,
            Color = Colors.Red,
            MaskEffect = MaskEffect.Paint,
            Path = [new SKPoint(1, 1), new SKPoint(5, 5)]
        };
    }

    private static SKBitmap CreateBitmap(SKColor color)
    {
        var bitmap = new SKBitmap(16, 16);
        using var canvas = new SKCanvas(bitmap);
        canvas.Clear(color);
        return bitmap;
    }
}
