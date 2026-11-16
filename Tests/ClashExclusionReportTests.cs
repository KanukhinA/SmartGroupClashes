using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Xml.Linq;
using SmartGroupClashes;
using SmartGroupClashes.ViewModels;

public static class ClashExclusionReportTests
{
    private static int _checks;
    private static void Check(bool condition, string message)
    {
        _checks++;
        if (!condition) throw new Exception(message);
    }

    private static IEnumerable<T> Find<T>(DependencyObject root) where T : DependencyObject
    {
        if (root is T) yield return (T)root;
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
            foreach (T child in Find<T>(VisualTreeHelper.GetChild(root, i))) yield return child;
    }

    private static void SummaryTests()
    {
        var summary = new ClashExclusionSummary { Examined = 7, Approved = 2 };
        summary.Skip(new SkippedClash("ВИС_ВИС", "Группа / Подгруппа", "Коллизия 1", "Утверждена", "guid-1", "Уже утверждена"), alreadyClosed: true);
        summary.Skip(new SkippedClash("ВИС_АР", "", "Коллизия 1", "Устранена", "guid-2", "Уже устранена"), alreadyClosed: true);
        summary.Skip(new SkippedClash("ВИС_ВИС", "Группа", "Коллизия 3", "Новая", "guid-3", "Нет диаметра"), missingData: true);
        summary.Skip(new SkippedClash("ВИС_ВИС", "", "Коллизия 4", "Активная", "guid-4", "Рядом есть сосед"));
        summary.Skip(new SkippedClash("ВИС_ВИС", "", "Коллизия 5", "Проверенная", "guid-5", "Рядом есть сосед"));
        Check(summary.SkippedClashes.Count == summary.Examined - summary.Approved, "Every unapproved result appears in report");
        Check(summary.AlreadyClosed == 2 && summary.MissingData == 1 && summary.OutsideRule == 2, "Summary categories remain distinct");
        Check(summary.DescribeSkips().Contains("Рядом есть сосед: 2"), "Aggregated reasons count rows");
        Check(summary.DescribeSkips().Contains("Уже утверждена: 1"), "Closed results have reasons");
        Check(summary.SkippedClashes[0].GroupPath == "Группа / Подгруппа", "Nested group path preserved");
        Check(summary.SkippedClashes.Take(2).Select(row => row.ClashId).Distinct().Count() == 2, "Duplicate names preserve both identities");
        var model = new ClashExclusionReportViewModel("Результат", summary.SkippedClashes);
        Check(model.SummaryText == "Результат" && model.SkippedClashes.Cast<SkippedClash>().Count() == 5, "Initial report contains every skip");
        foreach (string query in new[] { "вис_ар", "ПОДГРУППА", "guid-2", "УСТРАНЕНА", "Нет диаметра", "Коллизия 3" })
        {
            model.FilterText = query;
            Check(model.SkippedClashes.Cast<SkippedClash>().Count() == 1, "Search covers each displayed field: " + query);
        }
        model.FilterText = "Коллизия 1";
        Check(model.SkippedClashes.Cast<SkippedClash>().Count() == 2, "Search does not merge duplicate names");
        model.FilterText = "нет совпадений";
        Check(model.CountText == "Пропущено: 5. Показано: 0.", "Filtered counter matches empty view");
        model.FilterText = "  ";
        Check(model.CountText == "Пропущено: 5. Показано: 5.", "Clearing filter restores all rows");
        var empty = new ClashExclusionReportViewModel("Все утверждены", new SkippedClash[0]);
        Check(empty.CountText == "Пропущено: 0. Показано: 0.", "Empty report is explicit");
        var nullNames = new SkippedClash(null, null, null, null, null, null);
        Check(nullNames.MatchesFilter(null) && !nullNames.MatchesFilter("abc"), "Missing display names are safe to filter");
        bool rejected = false;
        try { summary.Skip(nullNames, missingData: true, alreadyClosed: true); }
        catch (ArgumentException) { rejected = true; }
        Check(rejected && summary.SkippedClashes.Count == 5, "Invalid skip does not corrupt counts");
    }

    [STAThread]
    public static int Main(string[] args)
    {
        try
        {
            var app = new Application();
            app.Resources.MergedDictionaries.Add((ResourceDictionary)XamlReader.Parse(File.ReadAllText(args[1])));
            SummaryTests();
            var rows = Enumerable.Range(1, 10000).Select(i => new SkippedClash("8.5_СС_AR", "Группа / Подгруппа", "Коллизия " + i,
                "Новая", "guid-" + i, i % 2 == 0 ? "Не найден диаметр или ширина и высота сечения" : "Рядом есть другая труба, воздуховод, лоток или короб (радиус 200 мм)")).ToList();
            var model = new ClashExclusionReportViewModel("Проверено коллизий: 10000\nПереведено в «Утверждено»: 0\nСписок содержит все пропущенные коллизии.", rows);
            rows.Clear();
            Check(model.SkippedClashes.Cast<SkippedClash>().Count() == 10000, "Report snapshots rows without truncating them");
            model.FilterText = "диаметр";
            Check(model.SkippedClashes.Cast<SkippedClash>().Count() == 5000, "Search works across complete large report");
            model.FilterText = "";

            XNamespace p = "http://schemas.microsoft.com/winfx/2006/xaml/presentation";
            var source = XDocument.Load(args[0]);
            XElement gridXml = source.Root.Element(p + "Grid");
            foreach (var button in gridXml.Descendants(p + "Button")) button.Attribute("Click")?.Remove();
            foreach (double width in new[] { 600d, 1100d })
            {
                var grid = (Grid)XamlReader.Parse(gridXml.ToString());
                var control = new Border { Background = new SolidColorBrush(Color.FromRgb(244, 247, 251)), Child = grid, DataContext = model };
                control.Measure(new Size(width, 650));
                control.Arrange(new Rect(0, 0, width, 650));
                control.UpdateLayout();
                var table = (DataGrid)grid.FindName("SkippedClashesGrid");
                Check(table.Items.Count == 10000 && table.Columns.Count == 6, "Table binds complete report and columns");
                Check(table.IsReadOnly && !table.CanUserAddRows && !table.CanUserDeleteRows, "Report is read-only");
                Check(table.ClipboardCopyMode == DataGridClipboardCopyMode.IncludeHeader, "Copy includes column headings");
                Check(table.ActualHeight > 100 && table.ActualHeight < 650 && table.ActualWidth <= width, "Table fits finite viewport");
                Check(table.ItemContainerGenerator.ContainerFromIndex(0) != null
                    && table.ItemContainerGenerator.ContainerFromIndex(9999) == null, "Large report virtualizes rows");
                Check(Find<ScrollViewer>(table).Any(scroll => scroll.ScrollableHeight > 0), "All report rows remain reachable by scrolling");
                var search = (TextBox)grid.FindName("ReportSearch");
                search.SetCurrentValue(TextBox.TextProperty, "Коллизия 10000");
                search.GetBindingExpression(TextBox.TextProperty).UpdateSource();
                Check(table.Items.Count == 1 && ((SkippedClash)table.Items[0]).ClashId == "guid-10000", "Search reaches final row through real UI binding");
                model.FilterText = "";
                search.GetBindingExpression(TextBox.TextProperty).UpdateTarget();
                control.UpdateLayout();
                if (width == 1100)
                {
                    var bitmap = new RenderTargetBitmap((int)width, 650, 96, 96, PixelFormats.Pbgra32);
                    bitmap.Render(control);
                    var png = new PngBitmapEncoder();
                    png.Frames.Add(BitmapFrame.Create(bitmap));
                    using (var stream = File.Create(args[2])) png.Save(stream);
                }
            }
            Console.WriteLine("PASS: " + _checks + " exclusion report checks");
            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine("FAIL: " + ex);
            return 1;
        }
    }
}
