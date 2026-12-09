using System;
using System.Windows;
using System.Windows.Controls;

namespace LIFEQUEST
{
    public class ColumnsPanel : Panel
    {
        public static readonly DependencyProperty MinColumnWidthProperty =
            DependencyProperty.Register(nameof(MinColumnWidth), typeof(double), typeof(ColumnsPanel),
                new FrameworkPropertyMetadata(240.0, FrameworkPropertyMetadataOptions.AffectsMeasure));

        public double MinColumnWidth
        {
            get => (double)GetValue(MinColumnWidthProperty);
            set => SetValue(MinColumnWidthProperty, value);
        }

        private const double Gap = 14;

        private (int cols, double colW) Calc(double width)
        {
            int cols = Math.Max(1, (int)Math.Floor((width + Gap) / (MinColumnWidth + Gap)));
            double colW = Math.Max(0, (width - Gap * (cols - 1)) / cols);
            return (cols, colW);
        }

        protected override Size MeasureOverride(Size available)
        {
            double width = double.IsInfinity(available.Width) ? MinColumnWidth : available.Width;
            var (cols, colW) = Calc(width);
            var ys = new double[cols];

            for (int i = 0; i < InternalChildren.Count; i++)
            {
                var ch = InternalChildren[i];
                ch.Measure(new Size(colW, double.PositiveInfinity));
                ys[i % cols] += ch.DesiredSize.Height + Gap;
            }
            return new Size(width, Math.Max(0, ys.Max() - Gap));
        }

        protected override Size ArrangeOverride(Size finalSize)
        {
            var (cols, colW) = Calc(finalSize.Width);
            var ys = new double[cols];

            for (int i = 0; i < InternalChildren.Count; i++)
            {
                var ch = InternalChildren[i];
                int c = i % cols;
                ch.Arrange(new Rect(c * (colW + Gap), ys[c], colW, ch.DesiredSize.Height));
                ys[c] += ch.DesiredSize.Height + Gap;
            }
            return finalSize;
        }
    }
}