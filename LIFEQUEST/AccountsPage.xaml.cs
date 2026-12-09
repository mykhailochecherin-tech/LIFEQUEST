using System.Globalization;
using System.Windows;
using System.Windows.Controls;

namespace LIFEQUEST
{
    public class AccountEdit
    {
        public int Id { get; set; }
        public string Kind { get; set; } = "card";
        public string Color { get; set; } = "#3AC4FF";
        public string Name { get; set; } = "";
        public string OpeningText { get; set; } = "0";
        public bool IsDefault { get; set; }
        public bool IsHidden { get; set; }
        public long BalanceCents { get; set; }
        public string OpeningNote { get; set; } = "";

        public string BalanceInfo => $"Сейчас: {Money.Format(BalanceCents)}" + (IsHidden ? "  ·  скрыт" : "");
        public Visibility OpeningVis => IsDefault ? Visibility.Collapsed : Visibility.Visible;
        public Visibility NoteVis => IsDefault ? Visibility.Visible : Visibility.Collapsed;
        public Visibility ToggleVis => IsDefault ? Visibility.Collapsed : Visibility.Visible;
        public string ToggleText => IsHidden ? "Показать" : "Скрыть";
        public double RowOpacity => IsHidden ? 0.5 : 1.0;
    }

    public partial class AccountsPage : UserControl
    {
        public event Action? Back;
        private List<AccountEdit> _rows = new();

        public AccountsPage()
        {
            InitializeComponent();
            KindList.ItemsSource = new[] { "card", "cash" };
            KindList.SelectedIndex = 0;
            Load();
        }

        private void Load()
        {
            long required = DBAFinance.RequiredOpeningCents();

            _rows = DBAFinance.GetAccounts(true).Select(a => new AccountEdit
            {
                Id = a.Id,
                Kind = a.Kind,
                Color = a.Color,
                Name = a.Name,
                IsDefault = a.IsDefault,
                IsHidden = a.IsHidden,
                BalanceCents = a.BalanceCents,
                OpeningText = (a.OpeningCents / 100m).ToString("0.##", CultureInfo.InvariantCulture),
                OpeningNote = $"Стартовый остаток считается сам: деньги, что были до включения счетов " +
                              $"({Money.Format(required)}), минус стартовые остатки других счетов."
            }).ToList();

            List.ItemsSource = _rows;
            Recon();
        }

        private void Recon()
        {
            long env = DBAFinance.GetEnvelopes(true).Sum(e => e.BalanceCents);
            long acc = DBAFinance.GetAccounts(true).Sum(a => a.BalanceCents);

            ReconText.Text = env == acc
                ? $"Всё сходится: по конвертам {Money.Format(env)}, по счетам {Money.Format(acc)}."
                : $"Не сходится: по конвертам {Money.Format(env)}, по счетам {Money.Format(acc)} " +
                  $"(разница {Money.Format(acc - env)}). Проверь стартовые остатки.";
        }

        private void Save_Click(object sender, RoutedEventArgs e)
        {
            ErrorText.Visibility = Visibility.Collapsed;
            OkText.Visibility = Visibility.Collapsed;

            long required = DBAFinance.RequiredOpeningCents();
            long others = 0;
            var items = new List<(int Id, string Name, long Opening)>();
            int? defaultIndex = null;

            foreach (var r in _rows)
            {
                if (string.IsNullOrWhiteSpace(r.Name)) { Fail("У каждого счёта должно быть название."); return; }

                long opening = 0;
                if (!r.IsDefault)
                {
                    if (!string.IsNullOrWhiteSpace(r.OpeningText) &&
                        (!Money.TryParseCents(r.OpeningText, out opening) || opening < 0))
                    { Fail($"Стартовый остаток «{r.Name}» должен быть числом, например 150."); return; }
                    others += opening;
                }
                else defaultIndex = items.Count;

                items.Add((r.Id, r.Name.Trim(), opening));
            }

            if (others > required)
            {
                Fail($"Стартовые остатки других счетов ({Money.Format(others)}) больше, чем денег было до включения " +
                     $"счетов ({Money.Format(required)}). Если наличные лежат дополнительно, запиши их доходом " +
                     $"на счёт «Наличные».");
                return;
            }

            if (defaultIndex is int di)
                items[di] = (items[di].Id, items[di].Name, required - others);

            try
            {
                DBAFinance.SaveAccounts(items);
                Load();
                OkText.Text = "Сохранено.";
                OkText.Visibility = Visibility.Visible;
            }
            catch (Exception ex) { Fail("Не удалось сохранить: " + ex.Message); }
        }

        private void Fail(string text)
        {
            ErrorText.Text = text;
            ErrorText.Visibility = Visibility.Visible;
        }

        private void Toggle_Click(object sender, RoutedEventArgs e)
        {
            if (sender is not FrameworkElement { DataContext: AccountEdit r }) return;

            if (!r.IsHidden && r.BalanceCents != 0)
            {
                Fail($"Счёт «{r.Name}» нельзя скрыть, пока на нём {Money.Format(r.BalanceCents)}. Сначала переведи деньги на другой счёт.");
                return;
            }

            DBAFinance.SetAccountHidden(r.Id, !r.IsHidden);
            Load();
        }

        private void Add_Click(object sender, RoutedEventArgs e)
        {
            AddError.Visibility = Visibility.Collapsed;

            if (string.IsNullOrWhiteSpace(NewNameBox.Text))
            {
                AddError.Text = "Введи название счёта.";
                AddError.Visibility = Visibility.Visible;
                return;
            }

            string kind = (string)(KindList.SelectedItem ?? "card");
            DBAFinance.AddAccount(NewNameBox.Text.Trim(), kind, kind == "cash" ? "#3AFF78" : "#3AC4FF");
            NewNameBox.Text = "";
            Load();
        }

        private void Back_Click(object sender, RoutedEventArgs e) => Back?.Invoke();
    }
}