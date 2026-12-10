using System.Windows.Input;

namespace ParentalControl.UI.WPF;

// Executes an asynchronous action without overlapping runs: the command is disabled while it
// runs and failures are reported through onError instead of being lost in a discarded Task.
public sealed class RelayCommand : ICommand
{
    private readonly Func<object?, Task> _execute;
    private readonly Action<Exception>? _onError;
    private readonly Func<bool>? _canExecute;
    private bool _isExecuting;

    public RelayCommand(
        Func<Task> execute,
        Action<Exception>? onError = null,
        Func<bool>? canExecute = null)
        : this(_ => execute(), onError, canExecute)
    {
    }

    public RelayCommand(
        Func<object?, Task> execute,
        Action<Exception>? onError = null,
        Func<bool>? canExecute = null)
    {
        _execute = execute;
        _onError = onError;
        _canExecute = canExecute;
    }

    public event EventHandler? CanExecuteChanged;

    public bool IsExecuting => _isExecuting;

    public bool CanExecute(object? parameter) =>
        !_isExecuting && (_canExecute?.Invoke() ?? true);

    public void Execute(object? parameter)
    {
        _ = ExecuteAsync(parameter);
    }

    public async Task ExecuteAsync(object? parameter = null)
    {
        if (_isExecuting)
        {
            return;
        }

        SetExecuting(true);
        try
        {
            await _execute(parameter);
        }
        catch (Exception exception) when (_onError is not null)
        {
            _onError(exception);
        }
        finally
        {
            SetExecuting(false);
        }
    }

    public void RaiseCanExecuteChanged()
    {
        CanExecuteChanged?.Invoke(this, EventArgs.Empty);
    }

    private void SetExecuting(bool value)
    {
        _isExecuting = value;
        RaiseCanExecuteChanged();
    }
}
