using PicZipVu;
using System.IO;

namespace PicZipVu.Tests
{
    /// <summary>HistoryManager 클래스의 동작을 검증하는 테스트 클래스입니다.</summary>
    [TestClass]
    public class HistoryManagerTests
    {
        [TestMethod]
        public void Add_SinglePath_AddsPathToTop()
        {
            // Arrange
            var historyManager = new HistoryManager();
            var path = @"C:\test";

            // Act
            historyManager.Add(path);

            // Assert
            Assert.AreEqual(1, historyManager.Paths.Count);
            Assert.AreEqual(path, historyManager.Paths[0]);
        }

        [TestMethod]
        public void Add_ExistingPath_MovesPathToTop()
        {
            // Arrange
            var historyManager = new HistoryManager();
            var path1 = @"C:\path1";
            var path2 = @"C:\path2";
            historyManager.Add(path1);
            historyManager.Add(path2);

            // Act
            historyManager.Add(path1); // Re-add the first path

            // Assert
            Assert.AreEqual(2, historyManager.Paths.Count);
            Assert.AreEqual(path1, historyManager.Paths[0]);
            Assert.AreEqual(path2, historyManager.Paths[1]);
        }

        [TestMethod]
        public void Add_MoreThanMaxPaths_TrimsOldest()
        {
            // Arrange
            var historyManager = new HistoryManager(3); // Use a small max for testing
            var path1 = @"C:\path1";
            var path2 = @"C:\path2";
            var path3 = @"C:\path3";
            var path4 = @"C:\path4";

            // Act
            historyManager.Add(path1);
            historyManager.Add(path2);
            historyManager.Add(path3);
            historyManager.Add(path4); // This should push out path1

            // Assert
            Assert.AreEqual(3, historyManager.Paths.Count);
            Assert.AreEqual(path4, historyManager.Paths[0]);
            Assert.AreEqual(path3, historyManager.Paths[1]);
            Assert.AreEqual(path2, historyManager.Paths[2]);
            Assert.IsFalse(historyManager.Paths.Contains(path1));
        }

        [TestMethod]
        public void Add_NullOrWhitespacePath_DoesNotAdd()
        {
            // Arrange
            var historyManager = new HistoryManager();

            // Act
            historyManager.Add(null!);
            historyManager.Add("   ");
            historyManager.Add(string.Empty);

            // Assert
            Assert.AreEqual(0, historyManager.Paths.Count);
        }

        [TestMethod]
        public void Constructor_NonPositiveMaxCount_Throws()
        {
            Assert.ThrowsException<ArgumentOutOfRangeException>(() => new HistoryManager(0));
        }
        
        [TestMethod]
        public void Load_ExistingPaths_LoadsPaths()
        {
            // Arrange
            var historyManager = new HistoryManager();
            var tempDir = Path.Combine(Path.GetTempPath(), $"PicZipVuTest-{Guid.NewGuid():N}");
            Directory.CreateDirectory(tempDir);

            try
            {
                var path1 = Path.Combine(tempDir, "path1");
                Directory.CreateDirectory(path1);
                var path2 = Path.Combine(tempDir, "path2");
                Directory.CreateDirectory(path2);
                var nonExistentPath = Path.Combine(tempDir, "nonexistent");

                var savedPaths = new List<string> { path1, nonExistentPath, path2 };

                // Act
                historyManager.Load(savedPaths);

                // Assert
                Assert.AreEqual(2, historyManager.Paths.Count);
                Assert.IsTrue(historyManager.Paths.Contains(path1));
                Assert.IsTrue(historyManager.Paths.Contains(path2));
                Assert.IsFalse(historyManager.Paths.Contains(nonExistentPath));
            }
            finally
            {
                Directory.Delete(tempDir, true);
            }
        }

        [TestMethod]
        public void Load_MoreThanMaxCount_KeepsOnlyConfiguredCount()
        {
            var historyManager = new HistoryManager(2);
            var tempDir = Path.Combine(Path.GetTempPath(), $"PicZipVuTest-{Guid.NewGuid():N}");
            Directory.CreateDirectory(tempDir);

            try
            {
                var path1 = Directory.CreateDirectory(Path.Combine(tempDir, "path1")).FullName;
                var path2 = Directory.CreateDirectory(Path.Combine(tempDir, "path2")).FullName;
                var path3 = Directory.CreateDirectory(Path.Combine(tempDir, "path3")).FullName;

                historyManager.Load(new[] { path1, path2, path3 });

                Assert.AreEqual(2, historyManager.Paths.Count);
                CollectionAssert.AreEqual(new[] { path1, path2 }, historyManager.Paths.ToList());
            }
            finally
            {
                Directory.Delete(tempDir, true);
            }
        }

        [TestMethod]
        public void Clear_AfterAddingPaths_RemovesAllPaths()
        {
            var historyManager = new HistoryManager();
            historyManager.Add(@"C:\path1");
            historyManager.Add(@"C:\path2");
            historyManager.Add(@"C:\path3");

            historyManager.Clear();

            Assert.AreEqual(0, historyManager.Paths.Count);
        }

        [TestMethod]
        public void Clear_EmptyManager_NoOp()
        {
            var historyManager = new HistoryManager();

            historyManager.Clear();

            Assert.AreEqual(0, historyManager.Paths.Count);
        }

        [TestMethod]
        public void Add_DuplicatePath_MovesToTopAndPreservesUnique()
        {
            var historyManager = new HistoryManager(5);
            historyManager.Add(@"C:\a");
            historyManager.Add(@"C:\b");
            historyManager.Add(@"C:\c");

            historyManager.Add(@"C:\a"); // re-add

            Assert.AreEqual(3, historyManager.Paths.Count);
            Assert.AreEqual(@"C:\a", historyManager.Paths[0]); // moved to top
            Assert.AreEqual(@"C:\c", historyManager.Paths[1]); // shifted down
            Assert.AreEqual(@"C:\b", historyManager.Paths[2]);
        }

        [TestMethod]
        public void Add_ExceedsMaxCount_RemovesOldest()
        {
            var historyManager = new HistoryManager(3);
            historyManager.Add(@"C:\a");
            historyManager.Add(@"C:\b");
            historyManager.Add(@"C:\c");
            historyManager.Add(@"C:\d");

            Assert.AreEqual(3, historyManager.Paths.Count);
            Assert.AreEqual(@"C:\d", historyManager.Paths[0]);
            Assert.AreEqual(@"C:\c", historyManager.Paths[1]);
            Assert.AreEqual(@"C:\b", historyManager.Paths[2]);
            Assert.IsFalse(historyManager.Paths.Contains(@"C:\a"));
        }

        [TestMethod]
        public void Paths_ReturnedAsReadOnly_CannotModifyDirectly()
        {
            var historyManager = new HistoryManager();
            historyManager.Add(@"C:\test");

            var paths = historyManager.Paths;

            // The returned IReadOnlyList should not expose Add (compile-time check).
            // Verify it's the same data.
            Assert.AreEqual(1, paths.Count);
            Assert.AreEqual(@"C:\test", paths[0]);
        }

        [TestMethod]
        public void Add_MultiplePaths_MaintainsInsertionOrder()
        {
            var historyManager = new HistoryManager();
            historyManager.Add(@"C:\first");
            historyManager.Add(@"C:\second");
            historyManager.Add(@"C:\third");

            Assert.AreEqual(@"C:\third", historyManager.Paths[0]);
            Assert.AreEqual(@"C:\second", historyManager.Paths[1]);
            Assert.AreEqual(@"C:\first", historyManager.Paths[2]);
        }
    }
}


