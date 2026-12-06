namespace PicZipVu;

/// <summary>이미지 뷰어의 2페이지 보기 레이아웃 모드를 정의합니다.</summary>
public enum TwoPageMode
{
    /// <summary>단일 페이지 모드 (기본값)</summary>
    SinglePage = 0,
    /// <summary>2페이지 좌→우 (LTR, 한국/서양 만화 관례)</summary>
    Ltr = 1,
    /// <summary>2페이지 우→좌 (RTL, 일본 만화 관례)</summary>
    Rtl = 2
}
