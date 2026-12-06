using System;
using System.IO;

namespace PicZipVu;

/// <summary>이미지 변환 대화상자가 지원하는 대상 포맷입니다.</summary>
public enum ConvertTargetFormat
{
    Png,
    Jpeg
}

/// <summary>이미지 포맷 변환의 출력 파일명·경로 규칙입니다. 대화상자와 테스트가 함께 쓰도록 UI에서 분리했습니다.</summary>
public static class ImageConvertNaming
{
    /// <summary>"변환 보관 폴더에 저장"을 선택했을 때 원본 폴더 안에 만드는 고정 하위 폴더 이름입니다.</summary>
    public const string BackupSubfolderName = "converted";

    /// <summary>대상 포맷으로 저장할 때 쓰는 확장자(점 포함)입니다. JPEG는 ".jpg"로 통일합니다.</summary>
    public static string GetExtension(ConvertTargetFormat format) =>
        format == ConvertTargetFormat.Png ? ".png" : ".jpg";

    /// <summary>원본이 이미 대상 포맷인지 확장자로 판단합니다(.jpeg도 JPEG로 본다).</summary>
    public static bool IsAlreadyTargetFormat(string sourcePath, ConvertTargetFormat format)
    {
        var ext = Path.GetExtension(sourcePath).ToLowerInvariant();
        return format == ConvertTargetFormat.Png
            ? ext == ".png"
            : ext == ".jpg" || ext == ".jpeg";
    }

    /// <summary>원본 파일명의 확장자만 대상 포맷의 확장자로 바꾼 이름을 만듭니다.</summary>
    public static string BuildOutputFileName(string sourceFileName, ConvertTargetFormat format) =>
        Path.GetFileNameWithoutExtension(sourceFileName) + GetExtension(format);

    /// <summary>탐색기의 "이름 (2).ext" 충돌 회피 규칙으로 targetDir 안에서 겹치지 않는 경로를 만듭니다.
    /// 변환은 원본을 지우거나 덮어쓰지 않는 것이 원칙이라 리사이즈와 달리 덮어쓰기 예외가 없습니다.
    /// <paramref name="reserved"/>에 든 경로(같은 배치에서 이미 배정한 출력)도 충돌로 취급합니다 —
    /// 같은 폴더의 a.jpg와 a.bmp를 한꺼번에 PNG로 바꾸면 둘 다 a.png가 되기 때문입니다.</summary>
    public static string GetUniqueDestinationPath(string targetDir, string fileName,
        System.Collections.Generic.ISet<string>? reserved = null)
    {
        bool Taken(string path) =>
            File.Exists(path) || Directory.Exists(path) ||
            (reserved != null && reserved.Contains(path));

        var destPath = Path.Combine(targetDir, fileName);
        if (!Taken(destPath)) return destPath;

        var nameOnly = Path.GetFileNameWithoutExtension(fileName);
        var extension = Path.GetExtension(fileName);
        for (int counter = 2; ; counter++)
        {
            var candidate = Path.Combine(targetDir, $"{nameOnly} ({counter}){extension}");
            if (!Taken(candidate)) return candidate;
        }
    }
}
