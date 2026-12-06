using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace PicZipVu.Tests;

/// <summary>ArchiveImageHelper 아카이브(ZIP/CBZ, RAR/CBR) 유틸리티 및 가드를 검증하는 테스트 클래스입니다.</summary>
[TestClass]
public class ArchiveImageHelperTests
{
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
    public void IsArchiveFile_ValidArchiveExtensions_ReturnsTrue()
    {
        Assert.IsTrue(ArchiveImageHelper.IsArchiveFile("sample.zip"));
        Assert.IsTrue(ArchiveImageHelper.IsArchiveFile("sample.cbz"));
        Assert.IsTrue(ArchiveImageHelper.IsArchiveFile("sample.rar"));
        Assert.IsTrue(ArchiveImageHelper.IsArchiveFile("sample.cbr"));
    }

    [TestMethod]
    public void IsArchiveFile_NonArchiveExtensions_ReturnsFalse()
    {
        Assert.IsFalse(ArchiveImageHelper.IsArchiveFile("sample.jpg"));
        Assert.IsFalse(ArchiveImageHelper.IsArchiveFile("sample.png"));
        Assert.IsFalse(ArchiveImageHelper.IsArchiveFile("sample.txt"));
        Assert.IsFalse(ArchiveImageHelper.IsArchiveFile(""));
    }

    [TestMethod]
    public void GetImageEntries_ZipFile_ReturnsOrderedImageEntries()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), $"ArchiveTest-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);

        try
        {
            var zipPath = CreateTestZip(tempDir, new[] { "z_photo.jpg", "a_photo.png", "doc.txt" });
            var entries = ArchiveImageHelper.GetImageEntries(zipPath);

            Assert.AreEqual(2, entries.Count);
            Assert.AreEqual("a_photo.png", entries[0]);
            Assert.AreEqual("z_photo.jpg", entries[1]);
        }
        finally
        {
            Directory.Delete(tempDir, true);
        }
    }

    [TestMethod]
    public void GetImageEntries_CorruptedOrNonExistentArchive_ReturnsEmptyList()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), $"ArchiveTest-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);

        try
        {
            var invalidPath = Path.Combine(tempDir, "corrupt.rar");
            File.WriteAllText(invalidPath, "not a real rar archive");

            var entries = ArchiveImageHelper.GetImageEntries(invalidPath);
            Assert.AreEqual(0, entries.Count);
        }
        finally
        {
            Directory.Delete(tempDir, true);
        }
    }

    [TestMethod]
    public void GetEntryFileName_ReturnsExtractedFileName()
    {
        Assert.AreEqual("photo.jpg", ArchiveImageHelper.GetEntryFileName("subfolder/photo.jpg"));
        Assert.AreEqual("photo.png", ArchiveImageHelper.GetEntryFileName("a\\b\\c\\photo.png"));
    }

    [TestMethod]
    public void RemoveEntryFromArchive_RarArchive_ThrowsNotSupportedException()
    {
        // UnRAR 라이선스 고지 및 제약 검증: RAR 쓰기/삭제 작업은 거부되어야 함 (D-009 가드)
        var tempDir = Path.Combine(Path.GetTempPath(), $"ArchiveTest-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);

        try
        {
            var rarPath = Path.Combine(tempDir, "test.rar");
            File.WriteAllText(rarPath, "dummy rar");

            Assert.ThrowsException<NotSupportedException>(() =>
            {
                ArchiveImageHelper.RemoveEntryFromArchive(rarPath, "photo.jpg");
            });
        }
        finally
        {
            Directory.Delete(tempDir, true);
        }
    }

    [TestMethod]
    public void RemoveEntryFromArchive_ZipArchive_RemovesEntry()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), $"ArchiveTest-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);

        try
        {
            var zipPath = CreateTestZip(tempDir, ["keep.jpg", "remove.jpg"]);

            ArchiveImageHelper.RemoveEntryFromArchive(zipPath, "remove.jpg");

            var entries = ArchiveImageHelper.GetImageEntries(zipPath);
            Assert.AreEqual(1, entries.Count);
            Assert.IsTrue(entries.Any(e => e.Contains("keep.jpg")));
        }
        finally
        {
            Directory.Delete(tempDir, true);
        }
    }
}
