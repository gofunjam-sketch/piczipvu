namespace PicZipVu;

/// <summary>이미지 리사이즈 시 너비/높이 계산 방식입니다.</summary>
public enum ResizeFitMode
{
    /// <summary>너비 또는 높이 중 하나만 입력하면 나머지는 원본 비율대로 자동 계산합니다.</summary>
    KeepAspect,

    /// <summary>너비와 높이를 모두 입력해, 그 박스 안에 비율을 유지한 채 맞춥니다(넘치지 않게 축소/확대).</summary>
    FitBox
}

/// <summary>리사이즈한 파일을 저장할 위치입니다.</summary>
public enum ResizeSaveMode
{
    /// <summary>원본과 같은 폴더에 저장합니다.</summary>
    SameFolder,

    /// <summary>원본 폴더 안의 고정 이름 하위 폴더("resized")에 저장합니다.</summary>
    BackupSubfolder,

    /// <summary>사용자가 지정한 다른 폴더에 저장합니다.</summary>
    OtherFolder
}

/// <summary>저장 파일명에 붙일 문자열을 앞/뒤 중 어디에 붙일지입니다.</summary>
public enum ResizeAffixPosition
{
    Prefix,
    Suffix
}

/// <summary>이미지 리사이즈 대화상자의 설정 한 벌입니다. 이름을 붙여 AppSettings에 저장해두고 재사용합니다.</summary>
public class ResizeImageProfile
{
    /// <summary>프리셋 이름입니다.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>true면 %(비율) 모드, false면 픽셀 모드입니다.</summary>
    public bool UsePercent { get; set; }

    /// <summary>너비 입력값(픽셀 모드는 px, %모드는 퍼센트)입니다. 비어있으면 0입니다.</summary>
    public double WidthValue { get; set; }

    /// <summary>높이 입력값입니다. 비어있으면 0입니다.</summary>
    public double HeightValue { get; set; }

    /// <summary>픽셀 모드에서의 크기 계산 방식입니다. %모드에서는 항상 KeepAspect로 취급합니다.</summary>
    public ResizeFitMode FitMode { get; set; } = ResizeFitMode.KeepAspect;

    /// <summary>저장 위치입니다.</summary>
    public ResizeSaveMode SaveMode { get; set; } = ResizeSaveMode.SameFolder;

    /// <summary>SaveMode가 OtherFolder일 때의 대상 폴더 경로입니다.</summary>
    public string OtherFolderPath { get; set; } = string.Empty;

    /// <summary>붙일 문자열의 위치(접두/접미)입니다.</summary>
    public ResizeAffixPosition AffixPosition { get; set; } = ResizeAffixPosition.Prefix;

    /// <summary>파일명에 붙일 문자열입니다.</summary>
    public string AffixText { get; set; } = string.Empty;
}
