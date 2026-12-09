using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Interop;

namespace Bohrer.Revit.Shared.UI;

/// <summary>Base dos ViewModels das janelas (MVVM).</summary>
public abstract class ViewModelBase : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;

    protected void OnPropertyChanged([CallerMemberName] string? propertyName = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));

    protected bool SetField<T>(ref T field, T value, [CallerMemberName] string? propertyName = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value))
            return false;

        field = value;
        OnPropertyChanged(propertyName);
        return true;
    }
}

/// <summary>Faz a janela do Bohrer abrir centralizada e "presa" à janela do Revit.</summary>
internal static class WindowOwner
{
    public static void Attach(Window window, IntPtr owner)
    {
        if (owner != IntPtr.Zero)
            _ = new WindowInteropHelper(window) { Owner = owner };
    }
}
