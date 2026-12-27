namespace GuitarProWizard.Core.Help;

/// <summary>The + and - buttons of a list that has a longest length: when each can be used, and what its tooltip says.</summary>
public static class ListButtons
{
    public static bool CanAdd(int count, int most) => count < most;

    public static bool CanRemove(int count) => count > 0;

    public static string AddTip(int most, string things) => $"At most {most} {things}.";

    public static string RemoveTip(int count) => CanRemove(count) ? "Take the last one off." : "There is none to take off.";
}
