using System.Windows;

namespace WhereWasI.Desktop;

/// <summary>
/// Makes a data context reachable from places outside the visual tree, such as a <c>ContextMenu</c>.
/// Declared as a resource with <c>Data="{Binding}"</c>, it picks up the data context of the element that
/// owns the resources; bindings then use <c>Source={StaticResource …}, Path=Data.…</c>.
/// </summary>
/// <remarks>
/// It derives from <see cref="Freezable"/> because freezables in a resource dictionary inherit the owner's
/// data context, which plain objects do not.
/// </remarks>
public sealed class BindingProxy : Freezable
{
    /// <summary>Identifies the <see cref="Data"/> dependency property.</summary>
    public static readonly DependencyProperty DataProperty =
        DependencyProperty.Register(nameof(Data), typeof(object), typeof(BindingProxy));

    /// <summary>The object handed through, normally bound to the owner's data context.</summary>
    public object? Data
    {
        get => GetValue(DataProperty);
        set => SetValue(DataProperty, value);
    }

    /// <summary>Required by <see cref="Freezable"/>; creates an empty proxy.</summary>
    protected override Freezable CreateInstanceCore() => new BindingProxy();
}
