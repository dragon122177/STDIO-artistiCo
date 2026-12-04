using System.Windows;
using Microsoft.Win32;

namespace VCVH.Desktop;

public partial class MainWindow
{
    private void ToolsReinterpretImage_Click(object sender, RoutedEventArgs e)
    {
        if (_uiBusyDepth != 0 || _installingUpdate) return;
        var dialog = new OpenFileDialog
        {
            Title = "Select an image to reinterpret",
            Filter = "Images|*.png;*.jpg;*.jpeg;*.bmp;*.webp",
            CheckFileExists = true
        };
        if (dialog.ShowDialog(this) != true) return;
        new ImageReinterpretationWindow(this, dialog.FileName).ShowDialog();
    }
}
