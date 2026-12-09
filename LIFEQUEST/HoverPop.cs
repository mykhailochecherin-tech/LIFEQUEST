using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace LIFEQUEST
{
    // При наведении плавно увеличивает элемент вместе с его местом в раскладке,
    // поэтому соседи сдвигаются
    public static class HoverPop
    {
        public static readonly DependencyProperty ScaleProperty =
            DependencyProperty.RegisterAttached("Scale", typeof(double), typeof(HoverPop),
                new PropertyMetadata(1.0, OnScaleChanged));

        public static double GetScale(DependencyObject d) => (double)d.GetValue(ScaleProperty);
        public static void SetScale(DependencyObject d, double v) => d.SetValue(ScaleProperty, v);

        private static void OnScaleChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            if (d is not FrameworkElement fe) return;

            fe.MouseEnter -= Enter;
            fe.MouseLeave -= Leave;

            if ((double)e.NewValue > 1.0)
            {
                fe.MouseEnter += Enter;
                fe.MouseLeave += Leave;
            }
        }

        private static void Enter(object sender, System.Windows.Input.MouseEventArgs e)
        {
            var fe = (FrameworkElement)sender;
            Animate(fe, GetScale(fe));
        }

        private static void Leave(object sender, System.Windows.Input.MouseEventArgs e)
        {
            Animate((FrameworkElement)sender, 1.0);
        }

        private static void Animate(FrameworkElement fe, double to)
        {
            if (fe.LayoutTransform is not ScaleTransform st || st.IsFrozen)
            {
                st = new ScaleTransform(1, 1);
                fe.LayoutTransform = st;
            }

            var anim = new DoubleAnimation(to, TimeSpan.FromMilliseconds(150))
            {
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
            };
            st.BeginAnimation(ScaleTransform.ScaleXProperty, anim);
            st.BeginAnimation(ScaleTransform.ScaleYProperty, anim.Clone());
        }
    }
}