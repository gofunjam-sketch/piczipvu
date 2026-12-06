using System.Collections.Generic;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace PicZipVu.Tests;

/// <summary>아카이브 캐시 상한 및 인덱스 기반 Trim 로직을 검증하는 테스트 클래스입니다.
/// <see cref="ImageViewerWindow.SelectCacheEvictionKeys"/>(프로덕션 코드)를 직접 호출한다 — 로직을
/// 테스트에 재구현하면 실제 코드가 바뀌어도 테스트가 따라가지 못한다.</summary>
[TestClass]
public class ArchiveCacheTests
{
    [TestMethod]
    public void SelectCacheEvictionKeys_ExceedsMaxCapacity_EvictsFurthestEntries()
    {
        const int maxCacheSize = 35;
        var orderedFiles = Enumerable.Range(0, 100).Select(i => $"entry_{i:D3}.png").ToList();
        var cacheKeys = orderedFiles.Take(50).ToList(); // 50개 항목이 캐시에 있다고 가정
        int currentIndex = 25; // 현재 탐색 위치

        var keysToRemove = ImageViewerWindow.SelectCacheEvictionKeys(cacheKeys, orderedFiles, currentIndex, maxCacheSize);

        Assert.AreEqual(cacheKeys.Count - maxCacheSize, keysToRemove.Count);
        // 현재 인덱스(25) 부근의 항목(예: entry_025.png)은 제거 대상이 아니어야 함
        CollectionAssert.DoesNotContain(keysToRemove, "entry_025.png");
        // 거리가 가장 먼 항목(예: entry_000.png)은 제거 대상이어야 함
        CollectionAssert.Contains(keysToRemove, "entry_000.png");
    }

    [TestMethod]
    public void SelectCacheEvictionKeys_UnderCapacity_ReturnsEmpty()
    {
        var orderedFiles = new List<string> { "a.png", "b.png", "c.png" };
        var result = ImageViewerWindow.SelectCacheEvictionKeys(orderedFiles, orderedFiles, currentIndex: 0, maxCacheSize: 35);

        Assert.AreEqual(0, result.Count);
    }
}
