using System.Windows.Input;

namespace Mogri.Controls;

public partial class PillControl : ContentView
{

    public static readonly BindableProperty TextProperty =
        BindableProperty.Create(nameof(Text), typeof(string), typeof(PillControl), string.Empty);

    public string Text
    {
        get => (string)GetValue(TextProperty);
        set => SetValue(TextProperty, value);
    }

    public static readonly BindableProperty TooltipTextProperty =
        BindableProperty.Create(nameof(TooltipText), typeof(string), typeof(PillControl), string.Empty);

    public string TooltipText
    {
        get => (string)GetValue(TooltipTextProperty);
        set => SetValue(TooltipTextProperty, value);
    }

    public static readonly BindableProperty CommandProperty =
        BindableProperty.Create(nameof(Command), typeof(ICommand), typeof(PillControl), default);

    public ICommand Command
    {
        get => (ICommand)GetValue(CommandProperty);
        set => SetValue(CommandProperty, value);
    }

    public static readonly BindableProperty CommandParameterProperty =
        BindableProperty.Create(nameof(CommandParameter), typeof(object), typeof(PillControl), default);

    public object CommandParameter
    {
        get => GetValue(CommandParameterProperty);
        set => SetValue(CommandParameterProperty, value);
    }

    private CancellationTokenSource? _animateCts;

    public PillControl()
    {
        InitializeComponent();

        Loaded += onLoaded;
        Unloaded += onUnloaded;
    }

    private async void onLoaded(object? sender, EventArgs e)
    {
        if (Scale >= 1)
        {
            return;
        }

        cancelAndDisposeAnimateCts();
        var cts = new CancellationTokenSource();
        _animateCts = cts;
        var token = cts.Token;

        try
        {
            await Task.Delay(300, token);

            await MainThread.InvokeOnMainThreadAsync(async () =>
            {
                if (!token.IsCancellationRequested && Handler != null)
                {
                    try
                    {
                        await this.ScaleToAsync(1, 250u, Easing.CubicInOut);
                    }
                    finally
                    {
                        if (!token.IsCancellationRequested && Handler != null && Scale < 1)
                        {
                            Scale = 1;
                        }
                    }
                }
            });
        }
        catch (OperationCanceledException)
        {
            // Unloaded before animation completed; will retry on next Loaded event.
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Error animating PillControl: {ex}");
        }
        finally
        {
            if (ReferenceEquals(Interlocked.CompareExchange(ref _animateCts, null, cts), cts))
            {
                cts.Dispose();
            }
        }
    }

    private void onUnloaded(object? sender, EventArgs e)
    {
        cancelAndDisposeAnimateCts();
    }

    private void cancelAndDisposeAnimateCts()
    {
        var cts = Interlocked.Exchange(ref _animateCts, null);
        if (cts == null)
        {
            return;
        }

        cts.Cancel();
        cts.Dispose();
    }
}
