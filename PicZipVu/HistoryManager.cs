using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace PicZipVu
{
    /// <summary>디렉터리 탐색 기록을 관리합니다. 최대 개수를 초과하면 오래된 항목을 자동으로 제거합니다.</summary>
    public class HistoryManager
    {
        private readonly List<string> _paths = new();
        private readonly int _maxCount;

        /// <summary>현재 저장된 경로 목록을 읽기 전용으로 반환합니다.</summary>
        public IReadOnlyList<string> Paths => _paths.AsReadOnly();

        /// <summary>지정된 최대 개수로 HistoryManager를 초기화합니다.</summary>
        /// <param name="maxCount">보관할 최대 항목 수입니다. 기본값은 20입니다.</param>
        /// <exception cref="ArgumentOutOfRangeException">maxCount가 0 이하인 경우 발생합니다.</exception>
        public HistoryManager(int maxCount = 20)
        {
            if (maxCount <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(maxCount), "Max count must be a positive number.");
            }
            _maxCount = maxCount;
        }

        /// <summary>경로를 기록에 추가합니다. 이미 존재하면 맨 위로 이동시킵니다.</summary>
        /// <param name="path">추가할 디렉터리 경로입니다.</param>
        public void Add(string path)
        {
            if (string.IsNullOrWhiteSpace(path))
            {
                return;
            }

            // Remove if it exists to ensure it's moved to the top.
            _paths.Remove(path);

            // Add to the top of the list.
            _paths.Insert(0, path);

            // Trim the list if it exceeds the max count.
            while (_paths.Count > _maxCount)
            {
                _paths.RemoveAt(_paths.Count - 1);
            }
        }

        /// <summary>저장된 경로 목록을 불러옵니다. 존재하지 않는 디렉터리는 건너뜁니다.</summary>
        /// <param name="savedPaths">불러올 경로 컬렉션입니다.</param>
        public void Load(IEnumerable<string> savedPaths)
        {
            _paths.Clear();
            // We only load paths that still exist to keep the history clean.
            foreach (var path in savedPaths.Where(Directory.Exists))
            {
                if (_paths.Count < _maxCount)
                {
                    _paths.Add(path);
                }
            }
        }

        /// <summary>기록을 모두 지웁니다.</summary>
        public void Clear()
        {
            _paths.Clear();
        }
    }
}

