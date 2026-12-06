using System.Collections.Generic;
using System.Diagnostics;

namespace PicZipVu;

/// <summary>Preferences에 등록한 외부 편집 프로그램(3rd party)으로 이미지 파일을 여는 도우미입니다.</summary>
public static class ExternalEditorLauncher
{
    /// <summary>이 개수 이상의 이미지를 한 번에 편집하려 하면 실행 전에 사용자에게 확인한다.
    /// 실수로 많은 파일을 선택해 편집기 창/탭이 한꺼번에 열리는 것을 막기 위한 값이다.</summary>
    public const int ConfirmThreshold = 5;

    /// <summary>선택한 파일 수가 확인 대화상자를 거쳐야 하는 수인지 반환합니다.</summary>
    /// <param name="fileCount">편집하려는 이미지 파일 수입니다.</param>
    public static bool RequiresConfirmation(int fileCount) => fileCount >= ConfirmThreshold;

    /// <summary>편집 프로그램 실행 정보를 만듭니다. 파일 경로는 ArgumentList로 하나씩 넘겨 공백이나 특수문자가
    /// 있는 경로도 인용 처리가 틀리지 않게 한다. 프로세스는 시작하지 않는다(테스트 가능하도록 분리).</summary>
    /// <param name="editorPath">편집 프로그램 exe의 전체 경로입니다.</param>
    /// <param name="filePaths">편집할 이미지 파일의 전체 경로 목록입니다.</param>
    public static ProcessStartInfo BuildStartInfo(string editorPath, IEnumerable<string> filePaths)
    {
        var startInfo = new ProcessStartInfo
        {
            FileName = editorPath,
            UseShellExecute = false
        };

        foreach (var filePath in filePaths)
        {
            startInfo.ArgumentList.Add(filePath);
        }

        return startInfo;
    }

    /// <summary>편집 프로그램을 실행해 이미지 파일들을 연다. 한 프로세스에 모든 파일을 인자로 넘긴다.</summary>
    /// <exception cref="System.ComponentModel.Win32Exception">실행 파일을 시작하지 못했거나 명령줄이 너무 긴 경우입니다.</exception>
    public static void Launch(string editorPath, IEnumerable<string> filePaths)
    {
        Process.Start(BuildStartInfo(editorPath, filePaths))?.Dispose();
    }
}
