using System.Windows;
using System.Windows.Input;

namespace PicZipVu;

/// <summary>워크스페이스 이름 입력 대화상자입니다. 새 이름 또는 변경할 이름을 입력받습니다.</summary>
public partial class WorkspaceNameDialog : Window
{
    /// <summary>사용자가 입력한 최종 워크스페이스 이름입니다.</summary>
    public string ResultName { get; private set; } = string.Empty;

    /// <summary>워크스페이스 이름 입력 대화상자를 초기화합니다.</summary>
    /// <param name="title">창 제목입니다.</param>
    /// <param name="prompt">입력 필드 위에 표시할 프롬프트 텍스트입니다.</param>
    /// <param name="initialName">초기 입력값입니다.</param>
    public WorkspaceNameDialog(string title, string prompt, string initialName)
    {
        InitializeComponent();
        Title = title;
        PromptLabel.Text = prompt;
        NameTextBox.Text = initialName;
        NameTextBox.SelectAll();
        NameTextBox.Focus();
        UpdateOkState();
    }

    private void Ok_Click(object sender, RoutedEventArgs e)
    {
        ResultName = (NameTextBox.Text ?? string.Empty).Trim();
        DialogResult = true;
        Close();
    }

    private void NameTextBox_TextChanged(object sender, RoutedEventArgs e) => UpdateOkState();

    private void UpdateOkState()
    {
        var name = (NameTextBox.Text ?? string.Empty).Trim();
        OkButton.IsEnabled = name.Length > 0;
    }

    private void Window_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            DialogResult = false;
            Close();
        }
    }
}


