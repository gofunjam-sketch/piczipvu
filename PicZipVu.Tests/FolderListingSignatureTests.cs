using System.IO;

namespace PicZipVu.Tests;

/// <summary>폴더 목록 지문(FolderListingSignature)이 "목록에 영향을 주는 변경만" 감지하는지 검증합니다.</summary>
[TestClass]
public class FolderListingSignatureTests
{
    private static readonly DateTime T0 = new(2026, 10, 5, 12, 0, 0);

    [TestMethod]
    public void Compute_SameEntriesInDifferentOrder_SameSignature()
    {
        var a = FolderListingSignature.Entry.ForFile("a.jpg", 10, T0);
        var b = FolderListingSignature.Entry.ForFile("b.png", 20, T0);

        Assert.AreEqual(
            FolderListingSignature.Compute(new[] { a, b }),
            FolderListingSignature.Compute(new[] { b, a }));
    }

    [TestMethod]
    public void Compute_FileSizeChanged_DifferentSignature()
    {
        var before = FolderListingSignature.Compute(new[] { FolderListingSignature.Entry.ForFile("a.jpg", 10, T0) });
        var after = FolderListingSignature.Compute(new[] { FolderListingSignature.Entry.ForFile("a.jpg", 11, T0) });

        Assert.AreNotEqual(before, after);
    }

    [TestMethod]
    public void Compute_LastWriteTimeChanged_DifferentSignature()
    {
        // 외부 편집기가 같은 크기로 덮어써도 수정 시각이 바뀌면 감지해야 한다.
        var before = FolderListingSignature.Compute(new[] { FolderListingSignature.Entry.ForFile("a.jpg", 10, T0) });
        var after = FolderListingSignature.Compute(new[] { FolderListingSignature.Entry.ForFile("a.jpg", 10, T0.AddSeconds(1)) });

        Assert.AreNotEqual(before, after);
    }

    [TestMethod]
    public void Compute_FileAddedOrRemoved_DifferentSignature()
    {
        var one = FolderListingSignature.Compute(new[] { FolderListingSignature.Entry.ForFile("a.jpg", 10, T0) });
        var two = FolderListingSignature.Compute(new[]
        {
            FolderListingSignature.Entry.ForFile("a.jpg", 10, T0),
            FolderListingSignature.Entry.ForFile("b.jpg", 10, T0)
        });

        Assert.AreNotEqual(one, two);
        Assert.AreNotEqual(FolderListingSignature.Compute(Array.Empty<FolderListingSignature.Entry>()), one);
    }

    [TestMethod]
    public void Compute_RenamedFile_DifferentSignature()
    {
        var before = FolderListingSignature.Compute(new[] { FolderListingSignature.Entry.ForFile("a.jpg", 10, T0) });
        var after = FolderListingSignature.Compute(new[] { FolderListingSignature.Entry.ForFile("b.jpg", 10, T0) });

        Assert.AreNotEqual(before, after);
    }

    [TestMethod]
    public void Compute_DirectoryEntryDoesNotDependOnItsTimestamp()
    {
        // 폴더 항목은 이름만 지문에 들어간다 — 안에서 무슨 일이 있어도 목록 갱신 사유가 아니다.
        var a = FolderListingSignature.Compute(new[] { FolderListingSignature.Entry.ForDirectory("sub") });
        var b = FolderListingSignature.Compute(new[] { FolderListingSignature.Entry.ForDirectory("sub") });

        Assert.AreEqual(a, b);
        Assert.AreNotEqual(a, FolderListingSignature.Compute(new[] { FolderListingSignature.Entry.ForDirectory("other") }));
    }

    [TestMethod]
    public void Compute_FileAndDirectoryWithSameName_Differ()
    {
        var file = FolderListingSignature.Compute(new[] { FolderListingSignature.Entry.ForFile("x", 0, default) });
        var dir = FolderListingSignature.Compute(new[] { FolderListingSignature.Entry.ForDirectory("x") });

        Assert.AreNotEqual(file, dir);
    }

    [TestMethod]
    public void ComputeForDirectory_DetectsOnlyChangesThatAffectTheListing()
    {
        var dir = Path.Combine(Path.GetTempPath(), $"PicZipVu-{Guid.NewGuid():N}");
        Directory.CreateDirectory(dir);

        try
        {
            var image = Path.Combine(dir, "a.jpg");
            File.WriteAllText(image, "one");
            var baseline = FolderListingSignature.ComputeForDirectory(dir);
            Assert.AreEqual(baseline, FolderListingSignature.ComputeForDirectory(dir), "변경이 없으면 같은 값이어야 한다.");

            // 목록에 나오지 않는 파일은 무시한다.
            File.WriteAllText(Path.Combine(dir, "notes.txt"), "ignored");
            Assert.AreEqual(baseline, FolderListingSignature.ComputeForDirectory(dir), "텍스트 파일 추가는 목록에 영향이 없다.");

            // 외부 편집기가 이미지를 저장한 경우(내용·수정 시각 변경).
            File.WriteAllText(image, "edited and longer");
            File.SetLastWriteTime(image, DateTime.Now.AddMinutes(5));
            var afterEdit = FolderListingSignature.ComputeForDirectory(dir);
            Assert.AreNotEqual(baseline, afterEdit, "이미지 수정은 감지해야 한다.");

            // 새 이미지, 압축파일, 하위 폴더 추가.
            File.WriteAllText(Path.Combine(dir, "b.png"), "new");
            var afterNewImage = FolderListingSignature.ComputeForDirectory(dir);
            Assert.AreNotEqual(afterEdit, afterNewImage, "이미지 추가는 감지해야 한다.");

            File.WriteAllText(Path.Combine(dir, "c.zip"), "z");
            var afterZip = FolderListingSignature.ComputeForDirectory(dir);
            Assert.AreNotEqual(afterNewImage, afterZip, "압축파일 추가는 감지해야 한다.");

            Directory.CreateDirectory(Path.Combine(dir, "sub"));
            var afterSubDir = FolderListingSignature.ComputeForDirectory(dir);
            Assert.AreNotEqual(afterZip, afterSubDir, "하위 폴더 추가는 감지해야 한다.");

            // 하위 폴더 안의 변경은 이 폴더 목록과 무관하다.
            File.WriteAllText(Path.Combine(dir, "sub", "inner.jpg"), "inner");
            Assert.AreEqual(afterSubDir, FolderListingSignature.ComputeForDirectory(dir), "하위 폴더 안의 변경은 무시해야 한다.");

            // 삭제도 감지한다.
            File.Delete(image);
            Assert.AreNotEqual(afterSubDir, FolderListingSignature.ComputeForDirectory(dir), "이미지 삭제는 감지해야 한다.");
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }

    [TestMethod]
    public void ComputeForDirectory_MissingDirectory_Throws()
    {
        // 드라이브 연결이 끊긴 경우 호출자가 예외로 구분해 화면을 그대로 둘 수 있어야 한다.
        var missing = Path.Combine(Path.GetTempPath(), $"PicZipVu-{Guid.NewGuid():N}");

        Assert.ThrowsException<DirectoryNotFoundException>(() => FolderListingSignature.ComputeForDirectory(missing));
    }
}
