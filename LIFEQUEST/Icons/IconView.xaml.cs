using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using SharpVectors.Converters;
using SharpVectors.Renderers.Wpf;

namespace LIFEQUEST
{
    public static class IconCatalog
    {
        public static readonly string[] Choosable =
        {
            "piggy-bank-fill", "vacation", "car-front-fill", "house-fill", "gift-fill",
            "hearts", "food", "health", "education", "game", "phone-fill", "mobile",
            "gold", "star-fill", "shield-fill", "diagram-3-fill"
        };
    }

    public partial class IconView : UserControl
    {
        private static readonly Dictionary<string, DrawingGroup> Cache = new();

        public static readonly DependencyProperty IconNameProperty =
            DependencyProperty.Register(nameof(IconName), typeof(string), typeof(IconView),
                new PropertyMetadata("", (d, _) => ((IconView)d).UpdateIcon()));

        public static readonly DependencyProperty TintProperty =
            DependencyProperty.Register(nameof(Tint), typeof(Brush), typeof(IconView),
                new PropertyMetadata(Brushes.White, (d, _) => ((IconView)d).UpdateIcon()));

        public string IconName { get => (string)GetValue(IconNameProperty); set => SetValue(IconNameProperty, value); }
        public Brush Tint { get => (Brush)GetValue(TintProperty); set => SetValue(TintProperty, value); }

        public IconView() => InitializeComponent();

        private void UpdateIcon()
        {
            var source = Load(IconName);
            if (source == null) { Pic.Source = null; return; }

            var copy = (DrawingGroup)source.Clone();
            Recolor(copy, Tint);
            Pic.Source = new DrawingImage(copy);
        }

        private static void Recolor(Drawing d, Brush tint)
        {
            if (d is DrawingGroup g)
            {
                foreach (var child in g.Children) Recolor(child, tint);
            }
            else if (d is GeometryDrawing gd)
            {
                if (gd.Pen != null) gd.Pen.Brush = tint;
                gd.Brush = gd.Pen != null && gd.Brush == null ? null : tint;
            }
        }

        private static DrawingGroup? Load(string name)
        {
            if (string.IsNullOrEmpty(name)) return null;
            if (Cache.TryGetValue(name, out var cached)) return cached;
            try
            {
                var info = Application.GetResourceStream(
                    new Uri($"pack://application:,,,/Icons/{name}.svg"));

                string svg;
                using (var sr = new System.IO.StreamReader(info.Stream))
                    svg = sr.ReadToEnd();

                svg = svg.Replace("currentColor", "#FFFFFF");

                using var ms = new System.IO.MemoryStream(System.Text.Encoding.UTF8.GetBytes(svg));
                using var reader = new FileSvgReader(new WpfDrawingSettings());
                var group = reader.Read(ms);
                Cache[name] = group;
                return group;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"ICON {name}: {ex.Message}");
                return null;
            }
        }
    }
}