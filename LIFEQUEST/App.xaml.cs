using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace LIFEQUEST
{
    public partial class App : Application
    {
        protected override void OnStartup(StartupEventArgs e)
        {
            // Поля суммы принимают только цифры, запятую и точку
            EventManager.RegisterClassHandler(typeof(TextBox), UIElement.PreviewTextInputEvent,
                new TextCompositionEventHandler(MoneyInput));
            EventManager.RegisterClassHandler(typeof(TextBox), DataObject.PastingEvent,
                new DataObjectPastingEventHandler(MoneyPaste));

            base.OnStartup(e);
        }

        private static bool IsMoney(object s) =>
            s is TextBox tb && (tb.Tag as string == "money" || tb.Name is "AmountBox" or "GoalBox");

        private static void MoneyInput(object s, TextCompositionEventArgs e)
        {
            if (IsMoney(s)) e.Handled = !Regex.IsMatch(e.Text, @"^[0-9.,]+$");
        }

        private static void MoneyPaste(object s, DataObjectPastingEventArgs e)
        {
            if (!IsMoney(s)) return;
            var text = e.DataObject.GetData(DataFormats.UnicodeText) as string ?? "";
            if (!Regex.IsMatch(text, @"^[0-9.,\s]*$")) e.CancelCommand();
        }
    }
}