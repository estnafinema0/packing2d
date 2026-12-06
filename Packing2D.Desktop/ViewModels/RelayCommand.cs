using System;
using System.Windows.Input;

namespace Packing2D.Desktop.ViewModels
{
    /// <summary>
    /// Команда, вызывающая переданный обработчик. В Avalonia нет CommandManager,
    /// поэтому о том, что доступность команды изменилась, сообщает сама модель
    /// представления вызовом <see cref="RaiseCanExecuteChanged"/>.
    /// </summary>
    public sealed class RelayCommand : ICommand
    {
        private readonly Action execute;
        private readonly Func<bool>? canExecute;

        public RelayCommand(Action execute, Func<bool>? canExecute = null)
        {
            this.execute = execute;
            this.canExecute = canExecute;
        }

        public event EventHandler? CanExecuteChanged;

        public bool CanExecute(object? parameter) => canExecute is null || canExecute();

        public void Execute(object? parameter)
        {
            if (CanExecute(parameter))
                execute();
        }

        public void RaiseCanExecuteChanged() => CanExecuteChanged?.Invoke(this, EventArgs.Empty);
    }
}
