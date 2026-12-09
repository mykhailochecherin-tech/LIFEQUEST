using System.Windows;
using System.Windows.Media;

namespace LIFEQUEST
{
    public class Account
    {
        public int Id { get; set; }
        public string Name { get; set; } = "";
        public string Kind { get; set; } = "card";      // card | cash
        public string Color { get; set; } = "#3AC4FF";
        public bool IsHidden { get; set; }
        public bool IsDefault { get; set; }
        public long OpeningCents { get; set; }
        public long BalanceCents { get; set; }
        public string BalanceText => Money.Format(BalanceCents);
        public string Label => $"{Name} ({BalanceText})";
    }

    // Значок счёта: карта, наличные или «не указан»
    public class AccountIcon : FrameworkElement
    {
        public static readonly DependencyProperty KindProperty =
            DependencyProperty.Register(nameof(Kind), typeof(string), typeof(AccountIcon),
                new FrameworkPropertyMetadata("", FrameworkPropertyMetadataOptions.AffectsRender));

        public static readonly DependencyProperty FillProperty =
            DependencyProperty.Register(nameof(Fill), typeof(Brush), typeof(AccountIcon),
                new FrameworkPropertyMetadata(Brushes.White, FrameworkPropertyMetadataOptions.AffectsRender));

        public string Kind { get => (string)GetValue(KindProperty); set => SetValue(KindProperty, value); }
        public Brush Fill { get => (Brush)GetValue(FillProperty); set => SetValue(FillProperty, value); }

        private static readonly Dictionary<string, Geometry> Geo = Build();

        private static Dictionary<string, Geometry> Build()
        {
            var d = new Dictionary<string, Geometry>
            {
                ["card"] = Geometry.Parse(
                    "M0 4a2 2 0 0 1 2-2h12a2 2 0 0 1 2 2v1H0z m0 3v5a2 2 0 0 0 2 2h12a2 2 0 0 0 2-2V7z " +
                    "m3 2h1a1 1 0 0 1 1 1v1a1 1 0 0 1-1 1H3a1 1 0 0 1-1-1v-1a1 1 0 0 1 1-1"),
                ["cash"] = Geometry.Parse(
                    "M8 10a2 2 0 1 0 0-4 2 2 0 0 0 0 4 " +
                    "M0 4a1 1 0 0 1 1-1h14a1 1 0 0 1 1 1v8a1 1 0 0 1-1 1H1a1 1 0 0 1-1-1z " +
                    "m3 0a2 2 0 0 1-2 2v4a2 2 0 0 1 2 2h10a2 2 0 0 1 2-2V6a2 2 0 0 1-2-2z"),
                ["none"] = Geometry.Parse(
                    "F1 M8 3 a5 5 0 1 0 0 10 A5 5 0 0 0 8 3 z m0 1.5 a3.5 3.5 0 1 1 0 7 a3.5 3.5 0 0 1 0 -7 z")
            };
            foreach (var g in d.Values) g.Freeze();
            return d;
        }

        protected override Size MeasureOverride(Size availableSize) => new Size(16, 16);

        protected override void OnRender(DrawingContext dc)
        {
            if (!Geo.TryGetValue(Kind ?? "", out var g)) g = Geo["none"];
            double s = Math.Min(ActualWidth, ActualHeight) / 16.0;
            if (s <= 0) return;
            dc.PushTransform(new ScaleTransform(s, s));
            dc.DrawGeometry(Fill, null, g);
            dc.Pop();
        }
    }
}