namespace GuitarProWizard.Core.Editing;

/// <summary>
/// A click on a drawn pane: the spot under the mouse when the button went down, acted on only when it goes up on the same spot. A release
/// whose press was elsewhere (it closed a drop-down list, or began beside the pane) is no click.
/// </summary>
public sealed class SameSpotClick<T> where T : struct
{
    private T? pressed;

    /// <summary>A spot is pressed and not yet released.</summary>
    public bool IsHeld => pressed is not null;

    public void Press(T? spot) => pressed = spot;

    /// <summary>The mouse was taken away: the press no longer counts.</summary>
    public void Forget() => pressed = null;

    /// <summary>The spot clicked, or null when the button went up anywhere else than it went down.</summary>
    public T? Release(T? spot)
    {
        T? before = pressed;
        Forget();
        return Nullable.Equals(before, spot) ? spot : null;
    }
}
