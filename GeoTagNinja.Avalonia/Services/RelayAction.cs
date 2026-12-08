using System;
using System.Windows.Input;

namespace GeoTagNinja.Avalonia.Services;

/// <summary>
///     The smallest possible <see cref="ICommand" /> that runs an action, for keyboard shortcuts that have no
///     view-model command behind them.
/// </summary>
internal sealed class RelayAction : ICommand
{
    private readonly Action _action;

    public RelayAction(Action action)
    {
        _action = action;
    }

    public event EventHandler CanExecuteChanged
    {
        add { }
        remove { }
    }

    public bool CanExecute(object parameter)
    {
        return true;
    }

    public void Execute(object parameter)
    {
        _action();
    }
}
