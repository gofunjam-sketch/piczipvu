using System.Collections.Generic;

namespace PicZipVu;

/// <summary>단일 워크스페이스의 상태(선택 경로, 즐겨찾기, 히스토리)를 나타냅니다.</summary>
public class Workspace
{
    /// <summary>마지막으로 선택된 디렉터리 경로입니다.</summary>
    public string? SelectedPath { get; set; }

    /// <summary>즐겨찾기 경로 목록입니다.</summary>
    public List<string> FavoritePaths { get; set; } = new();

    /// <summary>탐색 기록 경로 목록입니다.</summary>
    public List<string> HistoryPaths { get; set; } = new();

    /// <summary>입력 폴더 선택(좌측 창) 즐겨찾기 목록입니다.</summary>
    public List<string> InputFavoritePaths { get; set; } = new();

    /// <summary>입력 폴더 선택(좌측 창) 히스토리 목록입니다.</summary>
    public List<string> InputHistoryPaths { get; set; } = new();
}

/// <summary>응용 프로그램 전체 설정(스키마 버전, UI 언어, 테마, 워크스페이스)을 나타냅니다.</summary>
public class AppSettings
{
    /// <summary>설정 파일의 스키마 버전입니다.</summary>
    public int SchemaVersion { get; set; } = SettingsSchema.CurrentSchemaVersion;

    /// <summary>UI 언어 설정: "system", "en", "ko".</summary>
    public string? UiLanguage { get; set; }

    /// <summary>테마 설정: "dark", "light".</summary>
    public string? ColorTheme { get; set; }

    /// <summary>현재 활성 워크스페이스 이름입니다.</summary>
    public string? CurrentWorkspaceName { get; set; }

    /// <summary>워크스페이스 이름-상태 맵입니다.</summary>
    public Dictionary<string, Workspace> Workspaces { get; set; } = new();

    /// <summary>사용자 정의 단축키 및 마우스 매핑 목록입니다.</summary>
    public List<KeyBindingConfig> Keymaps { get; set; } = new();

    /// <summary>이미지 리사이즈 대화상자에 저장해둔 설정 프리셋 목록입니다.</summary>
    public List<ResizeImageProfile> ResizeImageProfiles { get; set; } = new();

    /// <summary>파일 목록 우클릭 "Edit"로 이미지를 열 외부 편집 프로그램(exe)의 전체 경로입니다.
    /// 등록하지 않았으면 null입니다.</summary>
    public string? ExternalEditorPath { get; set; }

    /// <summary>파일 목록 우클릭 "Adv. Edit"로 이미지를 열 두 번째 외부 편집 프로그램(exe)의 전체 경로입니다.
    /// 일반 편집(Edit)과 별개로, 고급 편집용 프로그램을 따로 등록해 쓰기 위한 슬롯이다. 등록하지 않았으면 null입니다.</summary>
    public string? AdvancedEditorPath { get; set; }
}


