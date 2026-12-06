using System.IO;
using System.IO.Compression;

namespace PicZipVu.Tests;

/// <summary>ZipImageHelper 유틸리티 메서드를 검증하는 테스트 클래스입니다.</summary>
[TestClass]
public class ZipImageHelperTests
{
    /// <summary>테스트용 ZIP 파일을 생성합니다.</summary>
    private static string CreateTestZip(string destDir, string[] entries)
    {
        var zipPath = Path.Combine(destDir, "test.zip");
        using var archive = ZipFile.Open(zipPath, ZipArchiveMode.Create);
        foreach (var entry in entries)
        {
            var fileEntry = archive.CreateEntry(entry);
            using var writer = new StreamWriter(fileEntry.Open());
            writer.Write("dummy content");
        }

        return zipPath;
    }

    [TestMethod]
    public void GetImageEntries_ZipWithImages_ReturnsImageEntries()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), $"ZipTest-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);

        try
        {
            var zipPath = CreateTestZip(tempDir,
            [
                "photo1.jpg",
                "photo2.png",
                "doc.txt",
                "sub/image.gif",
                "note.md"
            ]);

            var entries = ZipImageHelper.GetImageEntries(zipPath);

            Assert.AreEqual(3, entries.Count);
            Assert.IsTrue(entries.Any(e => e.Contains("photo1.jpg")));
            Assert.IsTrue(entries.Any(e => e.Contains("photo2.png")));
            Assert.IsTrue(entries.Any(e => e.Contains("image.gif")));
            Assert.IsFalse(entries.Any(e => e.Contains("doc.txt")));
            Assert.IsFalse(entries.Any(e => e.Contains("note.md")));
        }
        finally
        {
            Directory.Delete(tempDir, true);
        }
    }

    [TestMethod]
    public void GetImageEntries_ZipWithNoImages_ReturnsEmptyList()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), $"ZipTest-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);

        try
        {
            var zipPath = CreateTestZip(tempDir, ["doc.txt", "readme.md"]);

            var entries = ZipImageHelper.GetImageEntries(zipPath);

            Assert.AreEqual(0, entries.Count);
        }
        finally
        {
            Directory.Delete(tempDir, true);
        }
    }

    [TestMethod]
    public void GetImageEntries_NonExistentZip_ReturnsEmptyList()
    {
        var entries = ZipImageHelper.GetImageEntries(@"C:\nonexistent\file.zip");

        Assert.AreEqual(0, entries.Count);
    }

    [TestMethod]
    public void GetImageEntries_EntriesAreOrderedAlphabetically()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), $"ZipTest-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);

        try
        {
            var zipPath = CreateTestZip(tempDir,
            [
                "zebra.jpg",
                "alpha.png",
                "beta.gif"
            ]);

            var entries = ZipImageHelper.GetImageEntries(zipPath);

            Assert.AreEqual(3, entries.Count);
            Assert.IsTrue(entries[0].Contains("alpha"));
            Assert.IsTrue(entries[1].Contains("beta"));
            Assert.IsTrue(entries[2].Contains("zebra"));
        }
        finally
        {
            Directory.Delete(tempDir, true);
        }
    }

    [TestMethod]
    public void GetFirstImageEntry_ZipWithImages_ReturnsFirstEntry()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), $"ZipTest-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);

        try
        {
            var zipPath = CreateTestZip(tempDir,
            [
                "delta.jpg",
                "charlie.png"
            ]);

            var first = ZipImageHelper.GetFirstImageEntry(zipPath);

            Assert.IsNotNull(first);
            Assert.IsTrue(first!.Contains("charlie")); // alphabetical
        }
        finally
        {
            Directory.Delete(tempDir, true);
        }
    }

    [TestMethod]
    public void GetFirstImageEntry_ZipWithNoImages_ReturnsNull()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), $"ZipTest-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);

        try
        {
            var zipPath = CreateTestZip(tempDir, ["doc.txt"]);

            Assert.IsNull(ZipImageHelper.GetFirstImageEntry(zipPath));
        }
        finally
        {
            Directory.Delete(tempDir, true);
        }
    }

    [TestMethod]
    public void GetEntryFileName_SimpleFileName_ReturnsFileName()
    {
        var result = ZipImageHelper.GetEntryFileName("photo.jpg");

        Assert.AreEqual("photo.jpg", result);
    }

    [TestMethod]
    public void GetEntryFileName_SubdirectoryPath_ReturnsFileNameOnly()
    {
        var result = ZipImageHelper.GetEntryFileName("subfolder/photo.jpg");

        Assert.AreEqual("photo.jpg", result);
    }

    [TestMethod]
    public void GetEntryFileName_DeepNestedPath_ReturnsFileNameOnly()
    {
        var result = ZipImageHelper.GetEntryFileName("a/b/c/d/photo.png");

        Assert.AreEqual("photo.png", result);
    }

    [TestMethod]
    public void GetEntryFileName_EmptyString_ReturnsEmpty()
    {
        var result = ZipImageHelper.GetEntryFileName("");

        Assert.AreEqual(string.Empty, result);
    }

    [TestMethod]
    public void RemoveEntryFromZip_RemovesSpecifiedEntry()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), $"ZipTest-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);

        try
        {
            var zipPath = CreateTestZip(tempDir,
            [
                "keep1.jpg",
                "remove.jpg",
                "keep2.png"
            ]);

            ZipImageHelper.RemoveEntryFromZip(zipPath, "remove.jpg");

            var entries = ZipImageHelper.GetImageEntries(zipPath);
            Assert.AreEqual(2, entries.Count);
            Assert.IsTrue(entries.Any(e => e.Contains("keep1.jpg")));
            Assert.IsTrue(entries.Any(e => e.Contains("keep2.png")));
            Assert.IsFalse(entries.Any(e => e.Contains("remove.jpg")));
        }
        finally
        {
            Directory.Delete(tempDir, true);
        }
    }

    [TestMethod]
    public void RemoveEntryFromZip_RemoveAllEntries_ResultsInEmptyZip()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), $"ZipTest-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);

        try
        {
            var zipPath = CreateTestZip(tempDir, ["only.jpg"]);

            ZipImageHelper.RemoveEntryFromZip(zipPath, "only.jpg");

            var entries = ZipImageHelper.GetImageEntries(zipPath);
            Assert.AreEqual(0, entries.Count);
        }
        finally
        {
            Directory.Delete(tempDir, true);
        }
    }

    [TestMethod]
    public void RemoveEntryFromZip_CaseInsensitiveMatch_RemovesEntry()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), $"ZipTest-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);

        try
        {
            var zipPath = CreateTestZip(tempDir,
            [
                "keep.jpg",
                "Photo.PNG"
            ]);

            ZipImageHelper.RemoveEntryFromZip(zipPath, "photo.png");

            var entries = ZipImageHelper.GetImageEntries(zipPath);
            Assert.AreEqual(1, entries.Count);
            Assert.IsTrue(entries.Any(e => e.Contains("keep.jpg")));
        }
        finally
        {
            Directory.Delete(tempDir, true);
        }
    }
}