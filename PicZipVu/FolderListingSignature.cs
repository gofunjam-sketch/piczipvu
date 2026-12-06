using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace PicZipVu;

/// <summary>파일 목록에 보이는 폴더 내용이 디스크의 현재 상태와 같은지 싸게 비교하기 위한 지문입니다.
/// 목록에 나오는 항목(하위 폴더, 지원 이미지, 압축파일)의 이름·크기·수정 시각을 하나의 값으로 요약한다.
/// 창이 다시 활성화될 때 이 값만 비교해 바뀐 경우에만 목록을 다시 만들므로, 외부 편집기에서 파일을
/// 저장하고 돌아와도 상시 감시(FileSystemWatcher) 없이 반영할 수 있다.</summary>
public static class FolderListingSignature
{
    /// <summary>지문 계산에 쓰는 항목 하나입니다.</summary>
    public readonly record struct Entry(string Name, long Size, long LastWriteTicks, bool IsDirectory)
    {
        /// <summary>하위 폴더 항목을 만든다. 폴더의 수정 시각은 지문에 넣지 않는다 — 폴더 안에서 무엇이
        /// 바뀌어도 폴더 수정 시각이 변해 불필요한 갱신이 잦아지고, 링크(reparse point) 폴더는 읽는 경로에
        /// 따라 값이 달라질 수 있다. 목록 갱신에 필요한 건 폴더의 이름뿐이다.</summary>
        public static Entry ForDirectory(string name) => new(name, 0, 0, true);

        /// <summary>파일 항목을 만든다.</summary>
        public static Entry ForFile(string name, long size, DateTime lastWriteTime) => new(name, size, lastWriteTime.Ticks, false);
    }

    /// <summary>파일 목록에 나오는 파일(지원 이미지 또는 압축파일)인지 반환합니다.
    /// MainWindow.UpdateFileListView가 목록에 올리는 기준과 같아야 한다.</summary>
    public static bool IsListedFile(string path) =>
        ImageFileHelper.IsSupportedImageFile(path) || ImageFileHelper.IsArchiveFile(path);

    /// <summary>항목들의 지문을 계산합니다. 항목 순서와 무관하다.</summary>
    public static long Compute(IEnumerable<Entry> entries)
    {
        // FNV-1a 64비트. 프로세스마다 시드가 달라지는 HashCode 대신 쓰면 값이 결정적이라 테스트하기 쉽다.
        ulong hash = 14695981039346656037UL;

        foreach (var entry in entries.OrderBy(e => e.Name, StringComparer.OrdinalIgnoreCase))
        {
            foreach (var ch in entry.Name)
            {
                hash = Mix(hash, ch);
            }

            hash = Mix(hash, unchecked((ulong)entry.Size));
            hash = Mix(hash, unchecked((ulong)entry.LastWriteTicks));
            hash = Mix(hash, entry.IsDirectory ? 1UL : 0UL);
            // 항목 사이 구분자: 이름 끝과 다음 항목 값이 이어 붙어 다른 조합이 같은 값이 되는 것을 막는다.
            hash = Mix(hash, 0xFFFFUL);
        }

        return unchecked((long)hash);
    }

    /// <summary>폴더의 현재 디스크 상태에서 지문을 계산합니다. 파일 I/O를 하므로 UI 스레드 밖에서 호출한다.</summary>
    /// <exception cref="IOException">폴더가 없어졌거나 읽을 수 없는 경우입니다(연결이 끊긴 드라이브 포함).</exception>
    public static long ComputeForDirectory(string path)
    {
        var entries = new List<Entry>();
        foreach (var info in new DirectoryInfo(path).EnumerateFileSystemInfos())
        {
            if (info is DirectoryInfo)
            {
                entries.Add(Entry.ForDirectory(info.Name));
            }
            else if (info is FileInfo file && IsListedFile(file.Name))
            {
                entries.Add(Entry.ForFile(file.Name, file.Length, file.LastWriteTime));
            }
        }

        return Compute(entries);
    }

    private static ulong Mix(ulong hash, ulong value)
    {
        unchecked
        {
            hash ^= value;
            hash *= 1099511628211UL;
        }

        return hash;
    }
}
