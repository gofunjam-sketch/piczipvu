using System;
using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace PicZipVu;

/// <summary>
/// 파일 목록(ListView)에서 사용하는 항목 모델입니다.
/// 파일명, 크기, 날짜, 디렉터리 여부, 상위 폴더(..) 여부를 포함합니다.
/// </summary>
public class FileItem : INotifyPropertyChanged
{
    private string _name = string.Empty;
    private string _sizeText = string.Empty;
    private string _lastWriteText = string.Empty;

    /// <summary>파일 또는 디렉터리 이름입니다.</summary>
    public string Name
    {
        get => _name;
        set { if (_name != value) { _name = value; OnPropertyChanged(); } }
    }

    /// <summary>파일 크기 텍스트 (예: "1.2 MB")입니다. 디렉터리는 빈 문자열입니다.</summary>
    public string SizeText
    {
        get => _sizeText;
        set { if (_sizeText != value) { _sizeText = value; OnPropertyChanged(); } }
    }

    /// <summary>마지막 수정 시간 텍스트입니다.</summary>
    public string LastWriteText
    {
        get => _lastWriteText;
        set { if (_lastWriteText != value) { _lastWriteText = value; OnPropertyChanged(); } }
    }

    /// <summary>디렉터리 여부입니다.</summary>
    public bool IsDirectory { get; set; }

    /// <summary>상위 폴더(..) 항목 여부입니다.</summary>
    public bool IsParent { get; set; }

    /// <summary>전체 파일/디렉터리 경로입니다 (.. 및 디렉터리 항목에 사용).</summary>
    public string FullPath { get; set; } = string.Empty;

    /// <summary>정렬용 원시 파일 크기(바이트)입니다.</summary>
    public long SizeBytes { get; set; }

    /// <summary>정렬용 원시 수정 날짜입니다.</summary>
    public DateTime? LastWriteTime { get; set; }

    /// <summary>파일 크기를 바이트에서 사람이 읽기 쉬운 형식으로 변환합니다.</summary>
    public static string FormatSize(long bytes)
    {
        if (bytes < 1024) return $"{bytes} B";
        if (bytes < 1024 * 1024) return $"{bytes / 1024.0:F1} KB";
        if (bytes < 1024L * 1024 * 1024) return $"{bytes / (1024.0 * 1024.0):F1} MB";
        return $"{bytes / (1024.0 * 1024.0 * 1024.0):F2} GB";
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    protected void OnPropertyChanged([CallerMemberName] string? propertyName = null)
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }
}