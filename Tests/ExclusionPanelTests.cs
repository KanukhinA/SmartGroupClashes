using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Xml.Linq;
using SmartGroupClashes.ViewModels;

// Настоящая разметка и тема панели, без запуска Navisworks и изменения модели.
public sealed class ExclusionPreviewModel : ViewModelBase
{
    private string _pipe = "50", _duct = "200", _tray = "150", _box = "100";
    public string PipeSizeLimitMmText { get { return _pipe; } set { SetProperty(ref _pipe, value); } }
    public string DuctSizeLimitMmText { get { return _duct; } set { SetProperty(ref _duct, value); } }
    public string CableTraySizeLimitMmText { get { return _tray; } set { SetProperty(ref _tray, value); } }
    public string BoxSizeLimitMmText { get { return _box; } set { SetProperty(ref _box, value); } }
    public string ExclusionDistanceMmText { get; set; } = "200";
    public string ExclusionSizeLimitError => string.Empty;
    public string ExclusionDistanceError => string.Empty;
    private bool _single = true;
    public bool IncludeSinglePipeExclusion { get { return _single; } set { SetProperty(ref _single, value); } }
    public System.Windows.Input.ICommand ExcludePipeClashesCommand => null;
    public int Saved { get; private set; }
    public int Loaded { get; private set; }
    public System.Windows.Input.ICommand SaveExclusionConfigurationCommand => new RelayCommand(() => Saved++);
    public System.Windows.Input.ICommand LoadExclusionConfigurationCommand => new RelayCommand(() => Loaded++);
    public string ExclusionConfigurationStatus => "Конфигурация исключений";
}

public static class ExclusionPanelTests
{
    private static int _checks;
    private static void Check(bool condition, string message)
    {
        _checks++;
        if (!condition) throw new Exception(message);
    }

    [STAThread]
    public static int Main(string[] args)
    {
        try
        {
            var app = new Application();
            if (args.Length > 4)
            {
                // Как в Navisworks: тема приложения ещё не загружена. Это должно работать
                // до проверки отдельного фрагмента с заранее подготовленными ресурсами.
                System.Reflection.Assembly.LoadFrom(args[4]);
                var compiled = (ResourceDictionary)Application.LoadComponent(new Uri("/SmartGroupClashes;component/Styles/ExclusionRuleDiagram.xaml", UriKind.Relative));
                foreach (string key in new[] { "ExclusionDiagram.Isolated", "ExclusionDiagram.Neighbor", "ExclusionDiagram.Pair" })
                    Check(compiled[key] is DrawingImage, "Compiled plugin contains diagram resource: " + key);
                Check(compiled["PluginBrush.Muted"] is Brush, "Diagram includes its own theme dependency");
                var fullMarkup = XDocument.Load(args[0]);
                XNamespace x = "http://schemas.microsoft.com/winfx/2006/xaml";
                fullMarkup.Root.Attribute(x + "Class").Remove();
                var fullPanel = (FrameworkElement)XamlReader.Parse(fullMarkup.ToString());
                fullPanel.Measure(new Size(800, 900));
                fullPanel.Arrange(new Rect(0, 0, 800, 900));
                fullPanel.UpdateLayout();
                Check(fullPanel.TryFindResource("PluginBrush.Muted") is Brush
                    && fullPanel.FindName("ExclusionRuleDiagram") != null, "Whole panel loads without global theme resources");
                Check(app.Resources.MergedDictionaries.Count == 0, "Cold start does not rely on application resources");
            }
            app.Resources.MergedDictionaries.Add((ResourceDictionary)XamlReader.Parse(File.ReadAllText(args[1])));
            app.Resources.MergedDictionaries.Add((ResourceDictionary)XamlReader.Parse(File.ReadAllText(args[3])));
            XNamespace p = "http://schemas.microsoft.com/winfx/2006/xaml/presentation";
            var source = XDocument.Load(args[0]);
            var card = source.Descendants(p + "Border").Single(e => e.Elements(p + "StackPanel")
                .Any(s => s.Elements(p + "TextBlock").Any(t => (string)t.Attribute("Text") == "Исключение элементов ВИС")));
            string[] fields = { "PipeSizeLimitInput", "DuctSizeLimitInput", "CableTraySizeLimitInput", "BoxSizeLimitInput" };
            string[] properties = { "PipeSizeLimitMmText", "DuctSizeLimitMmText", "CableTraySizeLimitMmText", "BoxSizeLimitMmText" };
            string[] initial = { "50", "200", "150", "100" };
            foreach (double width in new[] { 360d, 420d, 800d, 1615d, 2422d })
            {
                var model = new ExclusionPreviewModel();
                var control = (FrameworkElement)XamlReader.Parse(card.ToString());
                control.DataContext = model;
                control.Measure(new Size(width, double.PositiveInfinity));
                control.Arrange(new Rect(0, 0, width, control.DesiredSize.Height));
                control.UpdateLayout();
                foreach (string name in new[] { "IsolatedRuleImage", "NeighborRuleImage", "PairRuleImage" })
                {
                    var graphic = control.FindName(name) as Image;
                    Check(graphic != null && graphic.Source is DrawingImage && graphic.Visibility == Visibility.Visible,
                        "Diagram scene is available: " + name);
                    Point location = graphic.TranslatePoint(new Point(), control);
                    Check(location.X >= 0 && location.X + graphic.ActualWidth <= width
                        && graphic.ActualWidth >= 120 && graphic.ActualHeight >= 120,
                        "Diagram scene fits without shrinking: " + name);
                }
                var singleDiagram = (FrameworkElement)control.FindName("IsolatedDiagramSection");
                var pairDiagram = (FrameworkElement)control.FindName("PairDiagramSection");
                Point singlePosition = singleDiagram.TranslatePoint(new Point(), control);
                Point pairPosition = pairDiagram.TranslatePoint(new Point(), control);
                Check(width < 700 ? pairPosition.Y >= singlePosition.Y + singleDiagram.ActualHeight
                    : Math.Abs(pairPosition.Y - singlePosition.Y) < 1, "Diagram reflows with panel width");
                foreach (string name in new[] { "SaveExclusionConfigurationButton", "LoadExclusionConfigurationButton" })
                {
                    var button = control.FindName(name) as Button;
                    Check(button != null && button.IsEnabled && button.Command != null, "Configuration button is available: " + name);
                    Point position = button.TranslatePoint(new Point(), control);
                    Check(position.X >= 0 && position.X + button.ActualWidth <= width, "Configuration button fits panel: " + name);
                    button.Command.Execute(null);
                }
                Check(model.Saved == 1 && model.Loaded == 1, "Both configuration commands bind correctly");
                for (int i = 0; i < fields.Length; i++)
                {
                    var input = control.FindName(fields[i]) as TextBox;
                    Check(input != null, "Missing input: " + fields[i]);
                    Check(input.Visibility == Visibility.Visible && input.IsEnabled && !input.IsReadOnly && input.Focusable,
                        "Input must be editable: " + fields[i]);
                    Point position = input.TranslatePoint(new Point(), control);
                    Check(position.X >= 0 && position.X + input.ActualWidth <= width && input.ActualWidth >= 90,
                        "Input clipped at width " + width + ": " + fields[i]);
                    Check(position.X < 260, "Input moves away from its label at width " + width + ": " + fields[i]);
                    var binding = input.GetBindingExpression(TextBox.TextProperty);
                    Check(binding != null && binding.ParentBinding.Path.Path == properties[i] && input.Text == initial[i],
                        "Initial value binding failed: " + fields[i]);
                    string value = (75 + i).ToString() + ",5";
                    input.SetCurrentValue(TextBox.TextProperty, value);
                    binding.UpdateSource();
                    Check((string)model.GetType().GetProperty(properties[i]).GetValue(model) == value,
                        "Editing failed to update source: " + fields[i]);
                    string changed = (125 + i).ToString();
                    model.GetType().GetProperty(properties[i]).SetValue(model, changed);
                    binding.UpdateTarget();
                    Check(input.Text == changed, "Source failed to update field: " + fields[i]);
                }
                if ((width == 420 || width == 800) && args.Length > 2)
                {
                    var bitmap = new RenderTargetBitmap((int)width, (int)Math.Ceiling(control.ActualHeight), 96, 96, PixelFormats.Pbgra32);
                    bitmap.Render(control);
                    var png = new PngBitmapEncoder();
                    png.Frames.Add(BitmapFrame.Create(bitmap));
                    string outputPath = width == 420 ? args[2] : Path.Combine(Path.GetDirectoryName(args[2]), "exclusion-panel-wide.png");
                    using (var stream = File.Create(outputPath)) png.Save(stream);
                }
            }
            Console.WriteLine("PASS: " + _checks + " panel layout and editing checks");
            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine("FAIL: " + ex.Message);
            return 1;
        }
    }
}
