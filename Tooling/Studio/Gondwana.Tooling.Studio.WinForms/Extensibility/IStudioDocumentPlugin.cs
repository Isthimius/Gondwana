using Gondwana.Tooling.Studio.WinForms.Documents;

namespace Gondwana.Tooling.Studio.WinForms.Extensibility;

/// <summary>Optional startup contribution. Existing panel and menu plugins need no changes.</summary>
public interface IStudioDocumentPlugin : Core.Extensibility.IStudioPlugin
{
    /// <summary>Enumerated once per Studio window after attaching host services and before restoring the workspace.</summary>
    /// <remarks>An exception during enumeration discards the entire enumeration. Invalid or duplicate extensions are skipped individually.</remarks>
    IEnumerable<StudioEditorRegistration> GetEditors();
}

/// <summary>Registers a loose-file editor. The tab disposes the returned control and invokes the document release callback.</summary>
/// <remarks>The factory must clean up any resources acquired before it throws. See <see cref="StudioDocument.Save"/> for file conflict protection.</remarks>
/// <param name="Extension">A filename extension without a leading dot. Built-in formats are reserved.</param>
/// <param name="Label">Label for the File and toolbar New menus.</param>
/// <param name="Open">Creates one document on the UI thread given the working directory and an absolute path, or null for New.</param>
public sealed record StudioEditorRegistration(string Extension, string Label, Func<string, string?, StudioDocument> Open);
