namespace SkyCD.Plugin.Metadata.Notebook.Models;

/// <summary>One bounded line of preview text; a heading line is drawn larger and bold.</summary>
public sealed record NotebookPreviewLine(string Text, bool IsHeading);
