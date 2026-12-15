using ExtremeUltraDeepCleaner.Services;
using System.Windows.Input;

namespace ExtremeUltraDeepCleaner.ViewModels
{
    /// <summary>
    /// An ICommand implementation that wraps async operations with proper
    /// cancellation support, re-entrancy prevention, busy state tracking, and exception handling.
    /// </summary>
    public class AsyncRelayCommand : ICommand
    {
        private readonly Func<CancellationToken, Task> _execute;
        private readonly Func<bool>? _canExecute;
        private readonly Action<Exception>? _onError;
        private CancellationTokenSource? _cts;
        private int _isBusyFlag;

        public event EventHandler? CanExecuteChanged
        {
            add    { CommandManager.RequerySuggested += value; }
            remove { CommandManager.RequerySuggested -= value; }
        }

        /// <summary>Whether an async operation is currently running.</summary>
        public bool IsBusy => Interlocked.CompareExchange(ref _isBusyFlag, 0, 0) == 1;

        /// <summary>Creates an AsyncRelayCommand with cancellation support.</summary>
        public AsyncRelayCommand(
            Func<CancellationToken, Task> execute,
            Func<bool>? canExecute = null,
            Action<Exception>? onError = null)
        {
            _execute = execute ?? throw new ArgumentNullException(nameof(execute));
            _canExecute = canExecute;
            _onError = onError;
        }

        /// <summary>Creates an AsyncRelayCommand without cancellation parameter.</summary>
        public AsyncRelayCommand(
            Func<Task> execute,
            Func<bool>? canExecute = null,
            Action<Exception>? onError = null)
            : this(_ => execute(), canExecute, onError)
        {
        }

        public bool CanExecute(object? parameter)
        {
            return !IsBusy && (_canExecute == null || _canExecute());
        }

        public async void Execute(object? parameter)
        {
            await ExecuteAsync(parameter);
        }

        /// <summary>
        /// Awaited execution entry point (also useful in automated tests to avoid async-void timing races).
        /// Prevents concurrent double-execution atomically.
        /// </summary>
        public async Task ExecuteAsync(object? parameter = null)
        {
            if (_canExecute != null && !_canExecute())
                return;

            if (Interlocked.CompareExchange(ref _isBusyFlag, 1, 0) != 0)
                return;

            _cts = new CancellationTokenSource();
            RaiseCanExecuteChanged();

            try
            {
                await _execute(_cts.Token);
            }
            catch (OperationCanceledException)
            {
                // Normal cancellation — not an error
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[AsyncRelayCommand] Exception: {ex}");
                if (_onError != null)
                {
                    _onError(ex);
                }
                else
                {
                    throw;
                }
            }
            finally
            {
                _cts?.Dispose();
                _cts = null;
                Interlocked.Exchange(ref _isBusyFlag, 0);
                RaiseCanExecuteChanged();
            }
        }

        /// <summary>Requests cancellation of the currently running operation.</summary>
        public void Cancel()
        {
            try { _cts?.Cancel(); }
            catch (ObjectDisposedException) { }
        }

        /// <summary>Raises CanExecuteChanged to refresh command bindings safely.</summary>
        public void RaiseCanExecuteChanged()
        {
            try
            {
                DispatcherHelper.Invoke(CommandManager.InvalidateRequerySuggested);
            }
            catch
            {
                // Safe no-op in headless unit tests without a WPF dispatcher
            }
        }
    }
}
