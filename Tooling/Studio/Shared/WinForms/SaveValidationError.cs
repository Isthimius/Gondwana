namespace Gondwana.Tooling.Studio.Shared.WinForms;

internal static class SaveValidationError
{
    internal static InvalidDataException MachineDraft(string document, string reason) =>
        Describe(document, reason, "In State machines, correct the reported fields, click Apply, and save again.");

    internal static InvalidDataException Document(string document, InvalidDataException cause, bool archive = false) =>
        Describe(document, cause.Message, archive
            ? "Check the archive and the affected entries, correct the reported problem, and save again."
            : "Review the Validation pane, correct the reported problem, and save again.", cause);

    private static InvalidDataException Describe(string document, string reason, string guidance, Exception? cause = null) =>
        new($"Could not save '{document}'.{Environment.NewLine}{Environment.NewLine}{reason}{Environment.NewLine}{Environment.NewLine}{guidance}", cause);
}
