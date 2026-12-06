using System;
using System.IO;

namespace PicZipVu;

/// <summary>응용 프로그램 경로 및 이름 관련 상수와 헬퍼 메서드를 제공합니다.</summary>
public static class AppPaths
{
/// <summary>현재 응용 프로그램 이름입니다.</summary>
    public const string AppName = "PicZipVu";

    /// <summary>설정 파일 경로를 반환합니다.</summary>
    /// <returns>설정 파일의 전체 경로입니다.</returns>
    public static string GetSettingsPath()
    {
        var appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        return Path.Combine(appData, AppName, "settings.json");
    }
}

