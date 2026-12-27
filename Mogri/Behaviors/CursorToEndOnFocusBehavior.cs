namespace Mogri.Behaviors;

/// <summary>
/// Moves an <see cref="Entry"/> cursor to the end of its text when focused.
/// </summary>
public class CursorToEndOnFocusBehavior : Behavior<Entry>
{
    protected override void OnAttachedTo(Entry bindable)
    {
        base.OnAttachedTo(bindable);
        bindable.Focused += onEntryFocused;
    }

    protected override void OnDetachingFrom(Entry bindable)
    {
        bindable.Focused -= onEntryFocused;
        base.OnDetachingFrom(bindable);
    }

    private static void onEntryFocused(object? sender, FocusEventArgs e)
    {
        if (sender is not Entry entry)
        {
            return;
        }

        // Dispatch so cursor positioning runs after the native tap placement on iOS and Android.
        entry.Dispatcher.Dispatch(() =>
        {
            if (!entry.IsFocused)
            {
                return;
            }

            var length = entry.Text?.Length ?? 0;
            entry.CursorPosition = length;
            entry.SelectionLength = 0;
        });
    }
}
