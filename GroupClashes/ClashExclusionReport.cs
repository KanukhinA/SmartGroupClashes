using System;
using System.Collections.Generic;
using System.Linq;

namespace SmartGroupClashes
{
    public sealed class SkippedClash
    {
        public string TestName { get; }
        public string GroupPath { get; }
        public string ClashName { get; }
        public string Status { get; }
        public string ClashId { get; }
        public string Reason { get; }

        internal SkippedClash(string testName, string groupPath, string clashName, string status, string clashId, string reason)
        {
            TestName = testName ?? string.Empty;
            GroupPath = groupPath ?? string.Empty;
            ClashName = clashName ?? string.Empty;
            Status = status ?? string.Empty;
            ClashId = clashId ?? string.Empty;
            Reason = reason ?? string.Empty;
        }

        internal bool MatchesFilter(string filter)
        {
            string query = (filter ?? string.Empty).Trim();
            return query.Length == 0 || new[] { TestName, GroupPath, ClashName, Status, ClashId, Reason }
                .Any(value => value.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0);
        }
    }

    internal sealed class ClashExclusionSummary
    {
        internal int Examined { get; set; }
        internal int Approved { get; set; }
        internal int AlreadyClosed { get; private set; }
        internal int MissingData { get; private set; }
        internal int OutsideRule => Examined - Approved - AlreadyClosed - MissingData;
        private readonly List<SkippedClash> _skipped = new List<SkippedClash>();
        private readonly Dictionary<string, int> _skipReasons = new Dictionary<string, int>();
        internal IReadOnlyList<SkippedClash> SkippedClashes => _skipped.AsReadOnly();

        internal void Skip(SkippedClash clash, bool missingData = false, bool alreadyClosed = false)
        {
            if (clash == null) throw new ArgumentNullException(nameof(clash));
            if (missingData && alreadyClosed) throw new ArgumentException("Причины пропуска должны относиться к одной категории.");
            if (missingData) MissingData++;
            if (alreadyClosed) AlreadyClosed++;
            _skipped.Add(clash);
            int count;
            _skipReasons.TryGetValue(clash.Reason, out count);
            _skipReasons[clash.Reason] = count + 1;
        }

        internal string DescribeSkips()
        {
            return string.Join("\n", _skipReasons.OrderByDescending(pair => pair.Value)
                .ThenBy(pair => pair.Key, StringComparer.Ordinal).Select(pair => pair.Key + ": " + pair.Value));
        }
    }
}
