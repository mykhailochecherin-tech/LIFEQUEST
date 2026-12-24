using System.Windows;
using System.Windows.Controls;

namespace LIFEQUEST
{
    public partial class OperationPage : UserControl
    {
        private readonly TransactionType _type;
        public event Action? Cancelled;
        public event Action<FinanceTransaction>? Done;

        private static void Lock(ComboBox box)
        {
            box.IsEnabled = false;
            box.Opacity = 0.6;
        }

        public OperationPage(TransactionType type, List<Envelope> envelopes,
                             List<Category> categories, int? selectedId, bool toSelected = false)
        {
            InitializeComponent();
            _type = type;

            HeaderText.Text = type switch
            {
                TransactionType.Income => "Доход",
                TransactionType.Expense => "Расход",
                _ => "Перевод между конвертами"
            };

            FromBox.ItemsSource = envelopes;
            ToBox.ItemsSource = envelopes;
            CategoryBox.ItemsSource = categories;
            CategoryBox.SelectedIndex = 0;

            // Счёт выбирается только для расхода
            var accounts = DBAFinance.GetAccounts(false);
            AccountBox.ItemsSource = accounts;
            AccountBox.SelectedItem = accounts.FirstOrDefault(a => a.IsDefault) ?? accounts.FirstOrDefault();
            AccountPanel.Visibility = type == TransactionType.Expense ? Visibility.Visible : Visibility.Collapsed;

            FromPanel.Visibility = type == TransactionType.Income ? Visibility.Collapsed : Visibility.Visible;
            ToPanel.Visibility = type == TransactionType.Expense ? Visibility.Collapsed : Visibility.Visible;
            CategoryPanel.Visibility = type == TransactionType.Expense ? Visibility.Visible : Visibility.Collapsed;

            var unassigned = envelopes.FirstOrDefault(e => e.IsSystem && e.Name == "Нераспределённое");
            var expenses = envelopes.FirstOrDefault(e => e.IsSystem && e.Name == "Расходы");
            var selected = envelopes.FirstOrDefault(e => e.Id == selectedId);

            if (type == TransactionType.Income)
                ToBox.SelectedItem = selected ?? unassigned;

            if (type == TransactionType.Expense)
            {
                FromBox.SelectedItem = selected ?? expenses;
                if (selected != null) Lock(FromBox);          // расход из конверта: откуда менять нельзя
            }

            if (type == TransactionType.Transfer)
            {
                if (toSelected && selected != null)
                {
                    ToBox.SelectedItem = selected;
                    FromBox.SelectedItem = unassigned;
                }
                else if (selected != null)
                {
                    // Перевод изнутри конверта: «Откуда» закрыто на него
                    FromBox.SelectedItem = selected;
                    Lock(FromBox);

                    if (unassigned != null && selected.Id == unassigned.Id)
                    {
                        // Из «Нераспределённого» можно в любой другой конверт
                        var others = envelopes.Where(e => e.Id != selected.Id).ToList();
                        ToBox.ItemsSource = others;
                        ToBox.SelectedItem = others.FirstOrDefault();
                    }
                    else if (unassigned != null)
                    {
                        // Из остальных конвертов деньги возвращаются в «Нераспределённое»
                        ToBox.ItemsSource = new List<Envelope> { unassigned };
                        ToBox.SelectedItem = unassigned;
                        Lock(ToBox);
                    }
                }
                else
                {
                    FromBox.SelectedItem = unassigned;
                }
            }
        }

        private void Back_Click(object sender, RoutedEventArgs e) => Cancelled?.Invoke();

        private void Error(string text)
        {
            ErrorText.Text = text;
            ErrorText.Visibility = Visibility.Visible;
        }

        public void ShowError(string text) => Error(text);

        private void Ok_Click(object sender, RoutedEventArgs e)
        {
            if (!Money.TryParseCents(AmountBox.Text, out long cents) || cents <= 0)
            { Error("Введи сумму больше нуля, например 12,50"); return; }

            var from = FromBox.SelectedItem as Envelope;
            var to = ToBox.SelectedItem as Envelope;
            var account = AccountBox.SelectedItem as Account;

            if (_type != TransactionType.Income && from == null) { Error("Выбери, откуда списать."); return; }
            if (_type != TransactionType.Expense && to == null) { Error("Выбери, куда зачислить."); return; }
            if (_type == TransactionType.Transfer && from!.Id == to!.Id)
            { Error("Откуда и куда должны отличаться."); return; }
            if (_type != TransactionType.Income && from!.BalanceCents < cents)
            { Error($"Не хватает денег. На «{from.Name}» сейчас {from.BalanceText}."); return; }

            if (_type == TransactionType.Expense)
            {
                if (account == null) { Error("Выбери счёт, с которого оплачено."); return; }
                if (account.BalanceCents < cents)
                { Error($"На счёте «{account.Name}» не хватает денег: сейчас {account.BalanceText}."); return; }
            }

            Done?.Invoke(new FinanceTransaction
            {
                Date = DateTime.Now,
                AmountCents = cents,
                Type = _type,
                FromEnvelopeId = _type == TransactionType.Income ? null : from!.Id,
                ToEnvelopeId = _type == TransactionType.Expense ? null : to!.Id,
                CategoryId = _type == TransactionType.Expense ? (CategoryBox.SelectedItem as Category)?.Id : null,
                AccountId = _type == TransactionType.Expense ? account!.Id : null,
                Comment = CommentBox.Text.Trim()
            });
        }
    }
}