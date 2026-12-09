using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace LIFEQUEST
{
    public static class HistoryBuilder
    {
        private const string TransferBlue = "#3AC4FF";

        private static Brush B(string hex) => (Brush)new BrushConverter().ConvertFromString(hex)!;

        public static List<HistoryRow> Build(int? envId, IEnumerable<FinanceTransaction> items, bool months = false)
        {
            var cats = DBAFinance.GetCategories().ToDictionary(c => c.Id, c => c.Name);
            var names = DBAFinance.GetEnvelopes(true).ToDictionary(x => x.Id, x => x.Name);
            var sources = DBAFinance.GetIncomeSources(true).ToDictionary(s => s.Id, s => s.Name);
            var allocated = DBAFinance.GetAllocatedByIncome();
            var accounts = DBAFinance.GetAccounts(true).ToDictionary(a => a.Id);

            string Name(int? id) => id is int i && names.TryGetValue(i, out var n) ? n : "?";
            string AccName(int? id) => id is int i && accounts.TryGetValue(i, out var a) ? a.Name : "?";

            var rows = new List<HistoryRow>();
            int lastMonth = -1;

            foreach (var t in items)
            {
                if (months)
                {
                    int mk = t.Date.Year * 12 + t.Date.Month;
                    if (mk != lastMonth)
                    {
                        lastMonth = mk;
                        string title = t.Date.ToString("MMMM yyyy", new CultureInfo("ru-RU"));
                        rows.Add(new HistoryRow
                        {
                            HeaderText = char.ToUpper(title[0]) + title.Substring(1),
                            HeaderVis = Visibility.Visible,
                            RowVis = Visibility.Collapsed
                        });
                    }
                }

                var row = new HistoryRow { TxId = t.Id, IsIncome = t.Type == TransactionType.Income, AmountCents = t.AmountCents };
                string desc, status = "";
                bool incoming = t.ToEnvelopeId == envId;

                switch (t.Type)
                {
                    case TransactionType.Income:
                        desc = t.SourceId is int sid && sources.TryGetValue(sid, out var sn) ? $"Доход · {sn}" : "Доход";
                        if (t.SourceId != null)
                        {
                            allocated.TryGetValue(t.Id, out long a);
                            status = a <= 0 ? "не распределено"
                                   : a >= t.AmountCents ? "распределено полностью"
                                   : "распределено частично";
                        }
                        row.IconName = "plus";
                        row.IconBrush = Brushes.LightGreen;
                        row.AmountText = "+" + Money.Format(t.AmountCents);
                        break;

                    case TransactionType.Expense:
                        desc = t.CategoryId is int c && cats.TryGetValue(c, out var cn) ? cn : "Расход";
                        row.IconName = "minus";
                        row.IconBrush = Brushes.IndianRed;
                        row.AmountText = "−" + Money.Format(t.AmountCents);
                        break;

                    case TransactionType.AccountTransfer:
                        desc = $"Между счетами: {AccName(t.AccountId)} → {AccName(t.ToAccountId)}";
                        row.IconName = "arrow-left-right";
                        row.IconBrush = B(TransferBlue);
                        row.AmountText = Money.Format(t.AmountCents);
                        break;

                    default: // перевод между конвертами: всегда синий
                        row.IconName = "arrow-left-right";
                        row.IconBrush = B(TransferBlue);

                        if (envId == null)
                        {
                            desc = $"Перевод между конвертами: «{Name(t.FromEnvelopeId)}» → «{Name(t.ToEnvelopeId)}»";
                            row.AmountText = Money.Format(t.AmountCents);
                        }
                        else
                        {
                            // Из «Нераспределённого» деньги не уходят, а распределяются по конвертам
                            bool fromUnassigned = !incoming && Name(t.FromEnvelopeId) == "Нераспределённое";

                            desc = incoming ? $"Перевод из «{Name(t.FromEnvelopeId)}»"
                                 : fromUnassigned ? $"Распределено в «{Name(t.ToEnvelopeId)}»"
                                 : $"Перевод в «{Name(t.ToEnvelopeId)}»";
                            row.AmountText = fromUnassigned
                                ? Money.Format(t.AmountCents)
                                : (incoming ? "+" : "−") + Money.Format(t.AmountCents);
                        }
                        break;
                }

                if (!string.IsNullOrWhiteSpace(t.Comment)) desc += " — " + t.Comment;
                row.Description = desc;

                string date = t.Date.ToString("dd.MM.yyyy  HH:mm");
                row.DateText = status == "" ? date : date + "  ·  " + status;

                if (t.Type == TransactionType.AccountTransfer)
                {
                    accounts.TryGetValue(t.AccountId ?? -1, out var from);
                    accounts.TryGetValue(t.ToAccountId ?? -1, out var to);
                    row.AccountKind = from?.Kind ?? "none";
                    row.AccountKind2 = to?.Kind ?? "none";
                    row.AccountBrush = from != null ? B(from.Color) : B("#7F848C");
                    row.AccountBrush2 = to != null ? B(to.Color) : B("#7F848C");
                    row.AccountTip = $"{AccName(t.AccountId)} → {AccName(t.ToAccountId)}";
                    row.AccountVis = Visibility.Visible;
                    row.Account2Vis = Visibility.Visible;
                }
                else if (t.Type != TransactionType.Transfer)
                {
                    if (t.AccountId is int aid && accounts.TryGetValue(aid, out var acc))
                    {
                        row.AccountKind = acc.Kind;
                        row.AccountBrush = B(acc.Color);
                        row.AccountTip = (t.Type == TransactionType.Income ? "Зачислено: " : "Оплачено: ") + acc.Name;
                    }
                    else
                    {
                        row.AccountKind = "none";
                        row.AccountBrush = B("#7F848C");
                        row.AccountTip = "Счёт не указан";
                    }
                    row.AccountVis = Visibility.Visible;
                }

                rows.Add(row);
            }
            return rows;
        }
    }

    public partial class HistoryPage : UserControl
    {
        private readonly int? _id;
        private string _period = "All";
        private int? _acc;
        private readonly HashSet<string> _types = new() { "in", "out", "tr" };
        private readonly List<(Button Btn, string Key, string Color)> _typeBtns = new();
        private readonly bool _isUnassigned;
        private readonly bool _ready;

        public event Action? Back;
        public event Action? Changed;   // операцию изменили или удалили

        public HistoryPage(int? envelopeId, string name)
        {
            InitializeComponent();
            _id = envelopeId;
            _isUnassigned = name == "Нераспределённое";
            TitleText.Text = $"История: {name}";
            BuildAccountFilter();
            BuildTypeFilter();
            _ready = true;
            Render();
        }
        // Кнопки «Доходы / Расходы / Переводы»: включаются и выключаются независимо
        private void BuildTypeFilter()
        {
            void Paint()
            {
                var conv = new BrushConverter();
                foreach (var (btn, key, color) in _typeBtns)
                {
                    bool on = _types.Contains(key);
                    btn.Background = (Brush)conv.ConvertFromString(on ? color : "#2A2A2A")!;
                    btn.Foreground = on ? (Brush)conv.ConvertFromString("#1F1F1F")! : Brushes.White;
                }
            }

            void Add(string text, string key, string color)
            {
                var b = new Button
                {
                    Content = text,
                    Height = 34,
                    FontSize = 13,
                    Margin = new Thickness(0, 0, 8, 8),
                    Padding = new Thickness(16, 0, 16, 0),
                    Style = (Style)FindResource("FormButton")
                };
                _typeBtns.Add((b, key, color));
                b.Click += (_, _) =>
                {
                    if (_types.Contains(key)) { if (_types.Count > 1) _types.Remove(key); }
                    else _types.Add(key);
                    Paint();
                    if (_ready) Render();
                };
                TypeFilterPanel.Children.Add(b);
            }

            Add("Доходы", "in", "#3AFF78");
            Add("Расходы", "out", "#FF6B6B");
            Add("Переводы", "tr", "#3AC4FF");
            Paint();
        }
        private void BuildAccountFilter()
        {
            void Add(string text, int? accId, bool on)
            {
                var rb = new RadioButton
                {
                    Content = text,
                    GroupName = "HAcc",
                    Style = (Style)FindResource("PeriodTab"),
                    IsChecked = on
                };
                rb.Checked += (_, _) =>
                {
                    _acc = accId;
                    if (_ready) Render();
                };
                AccFilterPanel.Children.Add(rb);
            }

            Add("Все счета", null, true);
            foreach (var a in DBAFinance.GetAccounts(true))
                Add(a.Name, a.Id, false);
        }

        private void Period_Checked(object sender, RoutedEventArgs e)
        {
            if (!_ready || sender is not RadioButton { Tag: string tag }) return;
            _period = tag;
            Render();
        }

        private DateTime Start()
        {
            var today = DateTime.Today;
            return _period switch
            {
                "Week" => today.AddDays(-(((int)today.DayOfWeek + 6) % 7)),
                "Month" => new DateTime(today.Year, today.Month, 1),
                "Year" => new DateTime(today.Year, 1, 1),
                _ => DateTime.MinValue
            };
        }

        private void Render()
        {
            var start = Start();
            var all = _id is int id ? DBAFinance.GetHistory(id) : DBAFinance.GetAllHistory();
            var items = all.Where(t => t.Date >= start).ToList();

            if (_acc is int f)
                items = items.Where(t => t.AccountId == f || t.ToAccountId == f).ToList();
            items = items.Where(t => t.Type switch
            {
                TransactionType.Income => _types.Contains("in"),
                TransactionType.Expense => _types.Contains("out"),
                _ => _types.Contains("tr")          // переводы между конвертами и между счетами
            }).ToList();


            OutLabel.Text = "Ушло";
            OutText.Foreground = Brushes.IndianRed;

            long inSum, outSum;
            if (_id is int eid)
            {
                inSum = items.Where(t => t.ToEnvelopeId == eid).Sum(t => t.AmountCents);
                outSum = items.Where(t => t.FromEnvelopeId == eid).Sum(t => t.AmountCents);

                if (_isUnassigned)
                {
                    long distributed = items.Where(t => t.FromEnvelopeId == eid && t.Type == TransactionType.Transfer).Sum(t => t.AmountCents);
                    long spent = items.Where(t => t.FromEnvelopeId == eid && t.Type == TransactionType.Expense).Sum(t => t.AmountCents);

                    OutLabel.Text = "Распределено";
                    OutText.Text = Money.Format(distributed);
                    OutText.Foreground = (Brush)new BrushConverter().ConvertFromString("#3AC4FF")!;
                    InText.Text = "+" + Money.Format(inSum);
                    CountText.Text = $"Операций: {items.Count}" + (spent > 0 ? $"  ·  потрачено: {Money.Format(spent)}" : "");

                    List.ItemsSource = HistoryBuilder.Build(_id, items, true);
                    EmptyText.Visibility = items.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
                    return;
                }
            }
            else if (_acc is int af)
            {
                inSum = items.Where(t => (t.Type == TransactionType.Income && t.AccountId == af)
                                      || (t.Type == TransactionType.AccountTransfer && t.ToAccountId == af))
                             .Sum(t => t.AmountCents);
                outSum = items.Where(t => (t.Type == TransactionType.Expense && t.AccountId == af)
                                       || (t.Type == TransactionType.AccountTransfer && t.AccountId == af))
                              .Sum(t => t.AmountCents);
            }
            else
            {
                inSum = items.Where(t => t.Type == TransactionType.Income).Sum(t => t.AmountCents);
                outSum = items.Where(t => t.Type == TransactionType.Expense).Sum(t => t.AmountCents);
            }

            InText.Text = "+" + Money.Format(inSum);
            OutText.Text = "−" + Money.Format(outSum);
            CountText.Text = $"Операций: {items.Count}";

            List.ItemsSource = HistoryBuilder.Build(_id, items, true);
            EmptyText.Visibility = items.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        }

        // Двойной клик: окно операции с кнопками «Изменить» и «Удалить»
        private void Row_Down(object sender, MouseButtonEventArgs e)
        {
            if (e.ClickCount != 2) return;
            if (sender is FrameworkElement { DataContext: HistoryRow r })
            {
                e.Handled = true;
                TxUi.Open(r, () => { Render(); Changed?.Invoke(); });
            }
        }

        private void Back_Click(object sender, RoutedEventArgs e) => Back?.Invoke();
    }
}