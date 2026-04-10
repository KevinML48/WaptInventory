using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using WaptInventory.Desktop.ViewModels;

namespace WaptInventory.Desktop.Views;

public partial class SettingsView : UserControl
{
    private bool _isSynchronizingConnectionPassword;
    private bool _isSynchronizingClientPkcs12Password;
    private SettingsViewModel? _observedViewModel;

    public SettingsView()
    {
        InitializeComponent();
    }

    private void SettingsView_OnDataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (_observedViewModel is not null)
        {
            _observedViewModel.PropertyChanged -= SettingsViewModel_OnPropertyChanged;
        }

        _observedViewModel = e.NewValue as SettingsViewModel;

        if (_observedViewModel is not null)
        {
            _observedViewModel.PropertyChanged += SettingsViewModel_OnPropertyChanged;
        }

        SynchronizeConnectionPassword();
        SynchronizeClientPkcs12Password();
    }

    private void ConnectionPasswordBox_OnLoaded(object sender, RoutedEventArgs e)
    {
        SynchronizeConnectionPassword();
    }

    private void ClientPkcs12PasswordBox_OnLoaded(object sender, RoutedEventArgs e)
    {
        SynchronizeClientPkcs12Password();
    }

    private void ConnectionPasswordBox_OnPasswordChanged(object sender, RoutedEventArgs e)
    {
        if (_isSynchronizingConnectionPassword
            || sender is not PasswordBox passwordBox
            || DataContext is not SettingsViewModel viewModel)
        {
            return;
        }

        if (!string.Equals(viewModel.ConnectionPassword, passwordBox.Password, StringComparison.Ordinal))
        {
            viewModel.ConnectionPassword = passwordBox.Password;
        }
    }

    private void ClientPkcs12PasswordBox_OnPasswordChanged(object sender, RoutedEventArgs e)
    {
        if (_isSynchronizingClientPkcs12Password
            || sender is not PasswordBox passwordBox
            || DataContext is not SettingsViewModel viewModel)
        {
            return;
        }

        if (!string.Equals(viewModel.ClientPkcs12Password, passwordBox.Password, StringComparison.Ordinal))
        {
            viewModel.ClientPkcs12Password = passwordBox.Password;
        }
    }

    private void SettingsViewModel_OnPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (string.Equals(e.PropertyName, nameof(SettingsViewModel.ConnectionPassword), StringComparison.Ordinal))
        {
            SynchronizeConnectionPassword();
        }

        if (string.Equals(e.PropertyName, nameof(SettingsViewModel.ClientPkcs12Password), StringComparison.Ordinal))
        {
            SynchronizeClientPkcs12Password();
        }
    }

    private void SynchronizeConnectionPassword()
    {
        if (DataContext is not SettingsViewModel viewModel)
        {
            return;
        }

        var expectedPassword = viewModel.ConnectionPassword ?? string.Empty;
        if (string.Equals(ConnectionPasswordBox.Password, expectedPassword, StringComparison.Ordinal))
        {
            return;
        }

        _isSynchronizingConnectionPassword = true;
        ConnectionPasswordBox.Password = expectedPassword;
        _isSynchronizingConnectionPassword = false;
    }

    private void SynchronizeClientPkcs12Password()
    {
        if (DataContext is not SettingsViewModel viewModel)
        {
            return;
        }

        var expectedPassword = viewModel.ClientPkcs12Password ?? string.Empty;
        if (string.Equals(ClientPkcs12PasswordBox.Password, expectedPassword, StringComparison.Ordinal))
        {
            return;
        }

        _isSynchronizingClientPkcs12Password = true;
        ClientPkcs12PasswordBox.Password = expectedPassword;
        _isSynchronizingClientPkcs12Password = false;
    }
}