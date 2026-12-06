using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Input;

namespace PicZipVu;

/// <summary>파일 이름 변경 대화상자입니다. 기존 파일 이름을 표시하고 새 이름을 입력받습니다.</summary>
public partial class RenameFileDialog : Window
{
    /// <summary>확장자를 포함한 최종 결과 파일 이름입니다.</summary>
    public string ResultName { get; private set; } = string.Empty;
    private readonly string _extension;

    /// <summary>지정된 파일 이름으로 대화상자를 초기화합니다.</summary>
    /// <param name="currentFileName">확장자를 포함한 현재 파일 이름입니다.</param>
    public RenameFileDialog(string currentFileName)
    {
        InitializeComponent();

        var baseName = Path.GetFileNameWithoutExtension(currentFileName);
        _extension = Path.GetExtension(currentFileName);

        ExtensionLabel.Text = _extension;
        NameTextBox.Text = baseName;

        Loaded += (_, _) =>
        {
            NameTextBox.Focus();
            NameTextBox.SelectAll();
        };
    }

    private void Ok_Click(object sender, RoutedEventArgs e)
    {
        var baseName = (NameTextBox.Text ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(baseName))
        {
            MessageBox.Show("File name cannot be empty.", "Rename", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        if (baseName.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
        {
            MessageBox.Show("File name contains invalid characters.", "Rename", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        // Some reserved names still cause issues on Windows even without extensions.
        string[] reserved = ["CON", "PRN", "AUX", "NUL",
            "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
            "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9"];
        if (reserved.Contains(baseName, StringComparer.OrdinalIgnoreCase))
        {
            MessageBox.Show("That file name is reserved by Windows.", "Rename", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        ResultName = baseName + _extension;
        DialogResult = true;
        Close();
    }

    private void Window_KeyDown(object sender, KeyEventArgs e)
    {
        // Make ESC behave consistently even if focus is inside the TextBox.
        if (e.Key == Key.Escape)
        {
            DialogResult = false;
            Close();
            e.Handled = true;
        }
    }
}


