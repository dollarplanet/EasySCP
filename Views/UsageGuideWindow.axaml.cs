using Avalonia.Controls;
using Avalonia.Interactivity;

namespace EasySCP.Views;

public partial class UsageGuideWindow : Window
{
    public UsageGuideWindow()
    {
        InitializeComponent();
    }

    private void Close_Click(object? sender, RoutedEventArgs e)
    {
        Close();
    }
}
