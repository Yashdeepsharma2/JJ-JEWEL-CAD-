using JJ.JewelCad.Presentation;

namespace JJ.JewelCad.Customer;

public sealed class TextAttachmentViewModel : ObservableObject
{
    public TextAttachmentViewModel(string fileName, string content, Action<TextAttachmentViewModel> remove)
    {
        FileName = string.IsNullOrWhiteSpace(fileName) ? throw new ArgumentException("A file name is required.", nameof(fileName)) : fileName;
        Content = content ?? throw new ArgumentNullException(nameof(content));
        RemoveCommand = new RelayCommand(() => remove(this));
    }

    public string FileName { get; }
    public string SizeLabel => $"{Content.Length:N0} characters · local until consented send";
    public RelayCommand RemoveCommand { get; }
    internal string Content { get; }
}
