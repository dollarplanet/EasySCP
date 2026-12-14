using Avalonia.Controls;
using Avalonia.Interactivity;

namespace EasySCP.Views;

public partial class FileNamePatternHelpWindow : Window
{
    public FileNamePatternHelpWindow()
    {
        InitializeComponent();
    }

    private void Close_Click(object? sender, RoutedEventArgs e)
    {
        Close();
    }
}
