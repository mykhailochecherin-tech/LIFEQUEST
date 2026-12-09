using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace LIFEQUEST
{
    public static class MoneyInput
    {
        public static readonly DependencyProperty EnabledProperty =
            DependencyProperty.RegisterAttached("Enabled", typeof(bool), typeof(MoneyInput),
                new PropertyMetadata(false, OnChanged));

        public static bool GetEnabled(DependencyObject d) => (bool)d.GetValue(EnabledProperty);
        public static void SetEnabled(DependencyObject d, bool v) => d.SetValue(EnabledProperty, v);

        private static void OnChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            if (d is not TextBox tb) return;
            if ((bool)e.NewValue)
            {
                tb.PreviewTextInput += OnInput;
                DataObject.AddPastingHandler(tb, OnPaste);
                InputMethod.SetIsInputMethodEnabled(tb, false);
            }
            else
            {
                tb.PreviewTextInput -= OnInput;
                DataObject.RemovePastingHandler(tb, OnPaste);
            }
        }

        // Допустимо: цифры, один разделитель (, или .), до двух знаков после него
        private static readonly Regex Valid = new(@"^\d*[.,]?\d{0,2}$");

        private static string After(TextBox tb, string insert)
        {
            string t = tb.Text.Remove(tb.SelectionStart, tb.SelectionLength);
            return t.Insert(tb.SelectionStart, insert);
        }

        private static void OnInput(object sender, TextCompositionEventArgs e)
        {
            var tb = (TextBox)sender;
            e.Handled = !Valid.IsMatch(After(tb, e.Text));
        }

        private static void OnPaste(object sender, DataObjectPastingEventArgs e)
        {
            var tb = (TextBox)sender;
            string? text = e.DataObject.GetData(DataFormats.Text) as string;
            if (text == null || !Valid.IsMatch(After(tb, text.Trim())))
                e.CancelCommand();
        }
    }
}