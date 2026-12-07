namespace JJ.JewelCad.Customer;

/// <summary>
/// Choosing a file path for a library package.
///
/// Asynchronous rather than returning a string, because the caller is a command that must not block the dispatcher while
/// a dialog is open, and because the cancellation token has to reach the request: a user who cancels while a long
/// export is queued should get a cancellation, not a file written anyway.
///
/// Returning null means "the user declined". An empty string is deliberately not used for that, because an empty path
/// is also what a bug looks like.
/// </summary>
public interface IComponentLibraryFilePicker
{
    /// <summary>Asks where to write a package. Returns null when the user cancels.</summary>
    public Task<string?> ChooseSavePathAsync(string title, string suggestedFileName, CancellationToken cancellationToken);

    /// <summary>Asks which package to read. Returns null when the user cancels.</summary>
    public Task<string?> ChooseOpenPathAsync(string title, CancellationToken cancellationToken);
}
