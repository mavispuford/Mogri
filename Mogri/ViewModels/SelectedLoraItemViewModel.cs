using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Mogri.Helpers;
using Mogri.Interfaces.ViewModels;

namespace Mogri.ViewModels;

/// <summary>
/// Manages an active LoRA entry with a snapped <c>0.0–2.0</c> touch slider and an unbounded numeric text input.
/// </summary>
public partial class SelectedLoraItemViewModel : BaseViewModel, ISelectedLoraItemViewModel
{
    private const double SliderEchoTolerance = 0.001;

    private bool _isSyncingStrength;
    private double _lastProgrammaticSliderStrength;

    public ILoraViewModel Lora { get; private set; } = null!;

    public string Name => Lora.Name;

    public string Title { get; private set; } = string.Empty;

    public string? FolderSubtitle { get; private set; }

    public bool HasFolderSubtitle => !string.IsNullOrWhiteSpace(FolderSubtitle);

    public double SliderMinimum => LoraStrengthHelper.SliderMinimum;

    public double SliderMaximum => LoraStrengthHelper.SliderMaximum;

    [ObservableProperty]
    public partial double Strength { get; set; }

    [ObservableProperty]
    public partial string StrengthText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial double SliderStrength { get; set; }

    [ObservableProperty]
    public partial bool IsOutOfSliderRange { get; set; }

    public SelectedLoraItemViewModel()
    {
    }

    public SelectedLoraItemViewModel(ILoraViewModel lora)
    {
        InitWith(lora);
    }

    public void InitWith(ILoraViewModel lora)
    {
        Lora = lora ?? throw new ArgumentNullException(nameof(lora));

        var displaySource = string.IsNullOrWhiteSpace(lora.Alias) ? lora.Name : lora.Alias;
        var (title, subtitle) = SearchableOptionHelper.SplitDisplayPath(displaySource);
        Title = string.IsNullOrWhiteSpace(title) ? lora.Name : title;
        FolderSubtitle = subtitle;
        OnPropertyChanged(nameof(Lora));
        OnPropertyChanged(nameof(Name));
        OnPropertyChanged(nameof(Title));
        OnPropertyChanged(nameof(FolderSubtitle));
        OnPropertyChanged(nameof(HasFolderSubtitle));

        _isSyncingStrength = true;
        try
        {
            var initialStrength = double.IsFinite(lora.Strength) ? lora.Strength : 1.0;
            Strength = initialStrength;
            Lora.Strength = initialStrength;
            StrengthText = LoraStrengthHelper.FormatStrength(initialStrength);
            SliderStrength = LoraStrengthHelper.ClampToSliderRange(initialStrength);
            _lastProgrammaticSliderStrength = SliderStrength;
            IsOutOfSliderRange = isOutOfSliderRange(initialStrength);
        }
        finally
        {
            _isSyncingStrength = false;
        }
    }

    partial void OnSliderStrengthChanged(double value)
    {
        // Ignore programmatic updates and iOS UISlider 32-bit float echoes so loaded/typed
        // out-of-range or off-grid values are never silently clamped or snapped.
        if (_isSyncingStrength || Math.Abs(value - _lastProgrammaticSliderStrength) < SliderEchoTolerance)
        {
            return;
        }

        var snapped = LoraStrengthHelper.SnapToSliderStep(value);
        _isSyncingStrength = true;
        try
        {
            _lastProgrammaticSliderStrength = snapped;
            SliderStrength = snapped;
            Strength = snapped;
            Lora.Strength = snapped;
            StrengthText = LoraStrengthHelper.FormatStrength(snapped);
            IsOutOfSliderRange = false;
        }
        finally
        {
            _isSyncingStrength = false;
        }
    }

    partial void OnStrengthTextChanged(string value)
    {
        if (_isSyncingStrength || !LoraStrengthHelper.TryParseStrength(value, out var parsed))
        {
            return;
        }

        _isSyncingStrength = true;
        try
        {
            Strength = parsed;
            Lora.Strength = parsed;
            SliderStrength = LoraStrengthHelper.ClampToSliderRange(parsed);
            _lastProgrammaticSliderStrength = SliderStrength;
            IsOutOfSliderRange = isOutOfSliderRange(parsed);
        }
        finally
        {
            _isSyncingStrength = false;
        }
    }

    partial void OnStrengthChanged(double value)
    {
        if (_isSyncingStrength || !double.IsFinite(value))
        {
            return;
        }

        _isSyncingStrength = true;
        try
        {
            Lora.Strength = value;
            StrengthText = LoraStrengthHelper.FormatStrength(value);
            SliderStrength = LoraStrengthHelper.ClampToSliderRange(value);
            _lastProgrammaticSliderStrength = SliderStrength;
            IsOutOfSliderRange = isOutOfSliderRange(value);
        }
        finally
        {
            _isSyncingStrength = false;
        }
    }

    [RelayCommand]
    private void CommitStrengthText()
    {
        _isSyncingStrength = true;
        try
        {
            if (LoraStrengthHelper.TryParseStrength(StrengthText, out var parsed))
            {
                Strength = parsed;
                Lora.Strength = parsed;
                SliderStrength = LoraStrengthHelper.ClampToSliderRange(parsed);
                _lastProgrammaticSliderStrength = SliderStrength;
                IsOutOfSliderRange = isOutOfSliderRange(parsed);
                StrengthText = LoraStrengthHelper.FormatStrength(parsed);
            }
            else
            {
                StrengthText = LoraStrengthHelper.FormatStrength(Strength);
            }
        }
        finally
        {
            _isSyncingStrength = false;
        }
    }

    private static bool isOutOfSliderRange(double value)
    {
        return value < LoraStrengthHelper.SliderMinimum || value > LoraStrengthHelper.SliderMaximum;
    }
}
