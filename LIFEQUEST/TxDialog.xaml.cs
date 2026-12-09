using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace LIFEQUEST
{
    public partial class TxDialog : UserControl
    {
        public event Action? Closed;
        public event Action? Changed;

        private readonly FinanceTransaction _t;
        private readonly HistoryRow _row;
        private readonly bool _canEdit;

        public TxDialog(HistoryRow row, FinanceTransaction t)
        {
            InitializeComponent();
            _row = row;
            _t = t;

            bool distribution = t.IncomeId != null;
            bool closing = t.Comment == "Закрытие конверта";
            _canEdit = !distribution && !closing;

            TitleText.Text = t.Type switch
            {
                TransactionType.Income => "Доход",
                TransactionType.Expense => "Расход",
                TransactionType.AccountTransfer => "Перевод между счетами",
                _ => "Перевод между конвертами"
            };

            AmountText.Text = row.AmountText;
            AmountText.Foreground = row.IconBrush;
            DateText.Text = t.Date.ToString("dd.MM.yyyy  HH:mm");
            DescText.Text = row.Description;

            var accounts = DBAFinance.GetAccounts(true);
            var acc = accounts.FirstOrDefault(a => a.Id == t.AccountId);

            var lines = new List<string>();
            if (acc != null)
                lines.Add((t.Type == TransactionType.Income ? "Зачислено на счёт: " : "Счёт: ") + acc.Name);
            if (t.Type == TransactionType.AccountTransfer)
            {
                var to = accounts.FirstOrDefault(a => a.Id == t.ToAccountId);
                lines.Add($"{acc?.Name ?? "?"} → {to?.Name ?? "?"}");
            }
            if (t.Type == TransactionType.Income)
            {
                var allocs = DBAFinance.GetAllocations(t.Id);
                if (allocs.Count == 0) lines.Add("Вся сумма лежит в «Нераспределённом».");
                else
                {
                    lines.Add("Распределено:");
                    foreach (var a in allocs) lines.Add($"• {a.Name}: {Money.Format(a.Cents)}");
                    lines.Add($"Осталось в «Нераспределённом»: {Money.Format(t.AmountCents - allocs.Sum(x => x.Cents))}");
                }
            }
            DetailText.Text = string.Join("\n", lines);
            DetailText.Visibility = lines.Count == 0 ? Visibility.Collapsed : Visibility.Visible;

            if (!_canEdit)
            {
                ViewButtons.Visibility = Visibility.Collapsed;
                NoteText.Text = distribution
                    ? "Это часть распределения дохода. Чтобы изменить или удалить, найди сам доход в истории «Нераспределённого»."
                    : "Это служебная операция закрытия конверта, её нельзя менять.";
                NoteText.Visibility = Visibility.Visible;
            }
        }

        // ---------- Правка ----------
        private void Edit_Click(object sender, RoutedEventArgs e)
        {
            TitleText.Text = "Изменить операцию";
            AmountBox.Text = (_t.AmountCents / 100m).ToString("0.##", CultureInfo.InvariantCulture);
            DateBox.Text = _t.Date.ToString("dd.MM.yyyy");
            CommentBox.Text = _t.Comment;

            bool expense = _t.Type == TransactionType.Expense;
            bool hasAccount = _t.Type is TransactionType.Income or TransactionType.Expense;

            CatPanel.Visibility = expense ? Visibility.Visible : Visibility.Collapsed;
            AccPanel.Visibility = hasAccount ? Visibility.Visible : Visibility.Collapsed;

            if (expense)
            {
                var cats = DBAFinance.GetCategories();
                CatBox.ItemsSource = cats;
                CatBox.SelectedItem = cats.FirstOrDefault(c => c.Id == _t.CategoryId);
            }
            if (hasAccount)
            {
                var accs = DBAFinance.GetAccounts(true);
                AccBox.ItemsSource = accs;
                AccBox.SelectedItem = accs.FirstOrDefault(a => a.Id == _t.AccountId);
            }

            EditError.Visibility = Visibility.Collapsed;
            ViewPanel.Visibility = Visibility.Collapsed;
            EditPanel.Visibility = Visibility.Visible;
        }

        private void EditCancel_Click(object sender, RoutedEventArgs e)
        {
            TitleText.Text = _t.Type switch
            {
                TransactionType.Income => "Доход",
                TransactionType.Expense => "Расход",
                TransactionType.AccountTransfer => "Перевод между счетами",
                _ => "Перевод между конвертами"
            };
            EditPanel.Visibility = Visibility.Collapsed;
            ViewPanel.Visibility = Visibility.Visible;
        }

        private void EditErr(string text)
        {
            EditError.Text = text;
            EditError.Visibility = Visibility.Visible;
        }

        private void Save_Click(object sender, RoutedEventArgs e)
        {
            EditError.Visibility = Visibility.Collapsed;

            if (!Money.TryParseCents(AmountBox.Text, out long cents) || cents <= 0)
            { EditErr("Введи сумму больше нуля, например 12,50."); return; }

            if (!DateTime.TryParseExact(DateBox.Text.Trim(), "dd.MM.yyyy", CultureInfo.InvariantCulture,
                    DateTimeStyles.None, out var day))
            { EditErr("Дата должна быть в формате дд.мм.гггг."); return; }

            if (day.Date > DateTime.Today)
            { EditErr("Дата не может быть в будущем."); return; }

            bool expense = _t.Type == TransactionType.Expense;
            bool hasAccount = _t.Type is TransactionType.Income or TransactionType.Expense;

            var n = new FinanceTransaction
            {
                Id = _t.Id,
                Type = _t.Type,
                Date = day.Date + _t.Date.TimeOfDay,
                AmountCents = cents,
                Comment = CommentBox.Text.Trim(),
                CategoryId = expense ? (CatBox.SelectedItem as Category)?.Id ?? _t.CategoryId : _t.CategoryId,
                AccountId = hasAccount ? (AccBox.SelectedItem as Account)?.Id ?? _t.AccountId : _t.AccountId
            };

            try
            {
                DBAFinance.UpdateTransaction(n);
                Changed?.Invoke();
                Closed?.Invoke();
            }
            catch (Exception ex)
            {
                EditErr(ex.Message);
            }
        }

        // ---------- Удаление ----------
        private void Delete_Click(object sender, RoutedEventArgs e)
        {
            string msg = "Операция будет удалена, балансы пересчитаются.";
            if (_t.Type == TransactionType.Income)
            {
                int n = DBAFinance.GetAllocations(_t.Id).Count;
                if (n > 0) msg = $"Доход и {n} связанных распределений будут удалены, балансы пересчитаются.";
            }

            (Application.Current.MainWindow as MainWindow)?.Confirm(
                "Удалить операцию?", msg + " Отменить это нельзя.", "Удалить", DoDelete);
        }

        private void DoDelete()
        {
            try
            {
                DBAFinance.DeleteTransaction(_t.Id);
                Changed?.Invoke();
                Closed?.Invoke();
            }
            catch (Exception ex)
            {
                ViewError.Text = ex.Message;
                ViewError.Visibility = Visibility.Visible;
            }
        }

        private void Close_Click(object sender, RoutedEventArgs e) => Closed?.Invoke();
    }

    // Открывает окно операции поверх всего приложения
    public static class TxUi
    {
        public static void Open(HistoryRow r, Action onChanged)
        {
            if (r.TxId == 0) return;
            if (Application.Current.MainWindow is not MainWindow main) return;

            var t = DBAFinance.GetTransaction(r.TxId);
            if (t == null) return;

            var d = new TxDialog(r, t);
            d.Changed += onChanged;
            d.Closed += () => main.CloseOverlay(d);
            main.ShowOverlay(d);
        }
    }
}