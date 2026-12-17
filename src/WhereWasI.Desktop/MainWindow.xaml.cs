using System.Windows;
using WhereWasI.Presentation;

namespace WhereWasI.Desktop;

public partial class MainWindow : Window
{
    public MainWindow(MainViewModel viewModel)
    {
        InitializeComponent();
        DataContext = viewModel;
    }
}
