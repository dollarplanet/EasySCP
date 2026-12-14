using Avalonia.Controls;
using Avalonia.Interactivity;

namespace EasySCP.Views;

public partial class MessageDialogWindow : Window
{
    public MessageDialogWindow()
        : this("Easy SCP", string.Empty, isConfirm: false)
    {
    }

    public MessageDialogWindow(string title, string message, bool isConfirm)
    {
        InitializeComponent();
        Title = title;
        MessageText.Text = message;
        OkButton.Content = isConfirm ? "Ya, lanjutkan" : "OK";
        CancelButton.IsVisible = isConfirm;
    }

    private void Ok_Click(object? sender, RoutedEventArgs e)
    {
        Close(true);
    }

    private void Cancel_Click(object? sender, RoutedEventArgs e)
    {
        Close(false);
    }
}
