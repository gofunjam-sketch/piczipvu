namespace PicZipVu;

/// <summary>이미지 뷰어의 맞춤 모드를 정의합니다.</summary>
internal enum ViewerFitMode
{
    /// <summary>수동 모드 (기본값).</summary>
    Manual = 0,
    /// <summary>실제 크기로 표시합니다.</summary>
    Actual = 1,
    /// <summary>뷰어 영역에 맞게 크기를 조정합니다.</summary>
    Fit = 2,
    /// <summary>뷰어 너비에 맞게 크기를 조정합니다.</summary>
    FitWidth = 3,
    /// <summary>뷰어 높이에 맞게 크기를 조정합니다.</summary>
    FitHeight = 4
}