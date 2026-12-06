# PicZipVu

[English](README.md) | **한국어**

폴더와 ZIP 파일 안의 이미지를 압축을 풀지 않고 바로 넘겨 보는 Windows용 이미지 뷰어입니다.
C# / WPF / .NET 8.0 으로 만들었습니다.

## 주요 기능

- **폴더 + ZIP 탐색** — 일반 폴더와 ZIP 안의 이미지를 같은 방식으로 열고 넘겨 봅니다. `[` / `]`로 형제 폴더·ZIP 사이를 이동합니다.
- **키보드 중심 뷰어** — Fit / Fit Height / Fit Width / Actual 보기, 확대·축소, 슬라이드쇼, 전체화면, 2페이지 보기. 단축키는 설정에서 바꿀 수 있습니다.
- **다양한 포맷** — WebP, AVIF 등을 Magick.NET으로 지원합니다.
- **메타데이터 오버레이** — 뷰어에서 `T` / `W` / `X`로 PNG 텍스트, WD14 태그, EXIF를 확인하고, `Tab`으로 파일명·해상도를 표시합니다.
- **파일 목록 도구** (우클릭 메뉴)
  - **Resize Image** — 선택한 이미지 크기 변경
  - **Convert Image** — PNG / JPG 변환
  - **Remove All Tags** — WD14, PNG 텍스트, EXIF를 한 번에 제거 (AI 생성 이미지의 프롬프트 제거용)
  - 저장 위치는 같은 폴더(덮어쓰기), 보관 폴더, 다른 폴더 중에서 고릅니다.
- **워크스페이스** — 작업 공간과 설정을 저장합니다.
- **드래그 앤 드롭** — 폴더나 파일을 창에 끌어다 놓아 바로 엽니다.

## 요구 사항

- Windows 10 / 11 (x64)
- .NET 8.0 Runtime (self-contained 빌드가 아닌 경우)

## 빌드

Visual Studio 2022 이상 또는 .NET 8 SDK가 필요합니다.

```powershell
dotnet build PicZipVu.sln -c Release
dotnet test PicZipVu.Tests
```

저장소 루트의 `verify.bat`는 전체 빌드와 테스트를 한 번에 실행합니다.

### MSIX 로컬 배포

관리자 PowerShell에서 실행합니다. MSIX를 빌드하고 자체 서명한 뒤 기존 설치본을 지우고 설치합니다.

```powershell
.\buildlocal.ps1
```

기존 패키지를 제거하므로 패키지 앱의 설정이 함께 삭제될 수 있습니다.

## 기술 스택

- C# (.NET 8.0), WPF
- [Magick.NET](https://github.com/dlemstra/Magick.NET) (Q8, AnyCPU) — 이미지 디코딩과 변환
- MSTest — 단위 테스트

## 라이선스

[`LICENSE`](LICENSE) 와 서드파티 고지 [`THIRD-PARTY-NOTICES.md`](THIRD-PARTY-NOTICES.md)를 참고하세요.
