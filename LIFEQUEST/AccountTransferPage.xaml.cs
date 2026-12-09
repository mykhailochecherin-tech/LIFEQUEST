using System.Windows;
using System.Windows.Controls;

namespace LIFEQUEST
{
    public partial class AccountTransferPage : UserControl
    {
        public event Action? Cancelled;
        public event Action? Saved;

        public AccountTransferPage()
        {
            InitializeComponent();

            var accounts = DBAFinance.GetAccounts(false);
            FromBox.ItemsSource = accounts;
            ToBox.ItemsSource = accounts;

            var from = accounts.FirstOrDefault(a => a.IsDefault) ?? accounts.FirstOrDefault();
            FromBox.SelectedItem = from;
            ToBox.SelectedItem = accounts.FirstOrDefault(a => a.Id != from?.Id);
        }

        private void Error(string text)
        {
            ErrorText.Text = text;
            ErrorText.Visibility = Visibility.Visible;
        }

        private void Ok_Click(object sender, RoutedEventArgs e)
        {
            if (!Money.TryParseCents(AmountBox.Text, out long cents) || cents <= 0)
            { Error("Введи сумму больше нуля, например 100"); return; }

            var from = FromBox.SelectedItem as Account;
            var to = ToBox.SelectedItem as Account;

            if (from == null) { Error("Выбери счёт, откуда переводить."); return; }
            if (to == null) { Error("Выбери счёт, куда переводить."); return; }
            if (from.Id == to.Id) { Error("Откуда и куда должны отличаться."); return; }
            if (from.BalanceCents < cents)
            { Error($"На счёте «{from.Name}» не хватает денег: сейчас {from.BalanceText}."); return; }

            try
            {
                DBAFinance.AddAccountTransfer(DateTime.Now, cents, from.Id, to.Id, NoteBox.Text.Trim());
                Saved?.Invoke();
            }
            catch (Exception ex)
            {
                Error("Не удалось записать перевод, балансы не изменены. " + ex.Message);
            }
        }

        private void Cancel_Click(object sender, RoutedEventArgs e) => Cancelled?.Invoke();
    }
}