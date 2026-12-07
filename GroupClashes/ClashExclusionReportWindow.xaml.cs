using System.Collections.Generic;
using System.Windows;
using SmartGroupClashes.ViewModels;

namespace SmartGroupClashes
{
    public partial class ClashExclusionReportWindow : Window
    {
        internal ClashExclusionReportWindow(string summary, IEnumerable<SkippedClash> rows)
        {
            InitializeComponent();
            DataContext = new ClashExclusionReportViewModel(summary, rows);
        }

        private void Close_Click(object sender, RoutedEventArgs e) => Close();
    }
}
