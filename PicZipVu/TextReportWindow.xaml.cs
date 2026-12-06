using System.Windows;

namespace PicZipVu;

/// <summary>텍스트 보고서 표시 창입니다. 읽기 전용 텍스트를 보여주고 클립보드 복사를 지원합니다.</summary>
public partial class TextReportWindow : Window
{
    /// <summary>지정된 제목과 내용으로 텍스트 보고서 창을 초기화합니다.</summary>
    /// <param name="title">창 제목입니다.</param>
    /// <param name="reportText">표시할 텍스트 내용입니다.</param>
    public TextReportWindow(string title, string reportText)
    {
        InitializeComponent();
        Title = title;
        ReportTextBox.Text = reportText ?? string.Empty;
        ReportTextBox.CaretIndex = 0;
        ReportTextBox.ScrollToHome();
        Loaded += (_, _) =>
        {
            try
            {
                Activate();
                Focus();

                // Some window managers/themes may not bring modal windows to front reliably.
                Topmost = true;
                Topmost = false;
                Activate();
            }
            catch
            {
                // ignore
            }
        };
    }

    private void Copy_Click(object sender, RoutedEventArgs e)
    {
        Clipboard.SetText(ReportTextBox.Text ?? string.Empty);
    }

    private void Close_Click(object sender, RoutedEventArgs e) => Close();
}
