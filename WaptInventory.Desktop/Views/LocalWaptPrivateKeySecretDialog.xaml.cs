using System.Windows;
using System.Windows.Controls;

namespace WaptInventory.Desktop.Views;

public partial class LocalWaptPrivateKeySecretDialog : Window
{
    public LocalWaptPrivateKeySecretDialog(string title, string promptText)
    {
        InitializeComponent();
        Title = title;
        PromptTextBlock.Text = promptText;
        Loaded += OnLoaded;
    }

    public string? EnteredSecret { get; private set; }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        SecretPasswordBox.Focus();
    }

    private void SecretPasswordBox_OnPasswordChanged(object sender, RoutedEventArgs e)
    {
        ConfirmButton.IsEnabled = !string.IsNullOrEmpty(SecretPasswordBox.Password);
    }

    private void ConfirmButton_OnClick(object sender, RoutedEventArgs e)
    {
        EnteredSecret = SecretPasswordBox.Password;
        DialogResult = true;
    }

    private void CancelButton_OnClick(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
    }
}