using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Windows.Data;

namespace SmartGroupClashes.ViewModels
{
    public sealed class ClashExclusionReportViewModel : ViewModelBase
    {
        private string _filterText = string.Empty;
        private readonly List<SkippedClash> _rows;
        public string SummaryText { get; }
        public ICollectionView SkippedClashes { get; }
        public string CountText => "Пропущено: " + _rows.Count + ". Показано: " + SkippedClashes.Cast<SkippedClash>().Count() + ".";
        public string FilterText
        {
            get { return _filterText; }
            set
            {
                if (!SetProperty(ref _filterText, value)) return;
                SkippedClashes.Refresh();
                OnPropertyChanged(nameof(CountText));
            }
        }

        internal ClashExclusionReportViewModel(string summary, IEnumerable<SkippedClash> rows)
        {
            SummaryText = summary ?? string.Empty;
            _rows = rows.ToList();
            SkippedClashes = new ListCollectionView(_rows);
            SkippedClashes.Filter = row => ((SkippedClash)row).MatchesFilter(_filterText);
        }
    }
}
