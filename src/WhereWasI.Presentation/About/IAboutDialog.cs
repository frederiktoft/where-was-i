namespace WhereWasI.Presentation.About;

/// <summary>Front-end specific About box, so view models can show it without referencing a UI framework.</summary>
public interface IAboutDialog
{
    /// <summary>Shows the About box and returns when the user closes it.</summary>
    /// <param name="info">What to show.</param>
    void Show(AboutInfo info);
}
