using System.Windows.Input;

namespace JJ.JewelCad.Presentation;

public sealed class RelayCommand : ICommand
{
    private readonly Action _execute;
    private readonly Func<bool>? _canExecute;

    public RelayCommand(Action execute, Func<bool>? canExecute = null)
    {
        _execute = execute ?? throw new ArgumentNullException(nameof(execute));
        _canExecute = canExecute;
    }

    public event EventHandler? CanExecuteChanged;
    public bool CanExecute(object? parameter) => _canExecute?.Invoke() ?? true;
    /// <summary>
    /// Runs the command, but only when it can run.
    ///
    /// A WPF button will not raise this when the command is disabled, but a keyboard gesture, an automation call or a test can,
    /// and a command that ran anyway would make <see cref="CanExecute"/> advisory rather than binding.
    /// </summary>
    public void Execute(object? parameter)
    {
        if (CanExecute(parameter)) { _execute(); }
    }
    public void RaiseCanExecuteChanged() => CanExecuteChanged?.Invoke(this, EventArgs.Empty);
}
