using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace LIFEQUEST
{
    public partial class IncomePage : UserControl
    {
        public event Action? Cancelled;
        public event Action? Saved;
        public event Action? ManageSources;

        private readonly List<(Envelope Env, TextBox Box)> _rows = new();
        private bool _now;
        private bool _setting;          // поле меняется кодом, а не пользователем
        private bool _touched;          // пользователь сам правил поле предустановленного конверта
        private readonly TextBox? _preset;

        private static Brush B(string hex) => (Brush)new BrushConverter().ConvertFromString(hex)!;
        private static string Fmt(long cents) => (cents / 100m).ToString("0.##", CultureInfo.InvariantCulture);

        public IncomePage(List<Envelope> envelopes, int? presetEnvelopeId = null)
        {
            InitializeComponent();

            SourceList.ItemsSource = DBAFinance.GetIncomeSources(false);
            SourceList.SelectedIndex = 0;

            var accounts = DBAFinance.GetAccounts(false);
            AccountList.ItemsSource = accounts;
            AccountList.SelectedItem = accounts.FirstOrDefault(a => a.IsDefault) ?? accounts.FirstOrDefault();

            DateBox.Text = DateTime.Today.ToString("dd.MM.yyyy");

            foreach (var env in envelopes.Where(e => !(e.IsSystem && e.Name == "Нераспределённое")))
            {
                var row = new Grid { Margin = new Thickness(0, 0, 0, 8) };
                row.ColumnDefinitions.Add(new ColumnDefinition());
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(120) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                row.Children.Add(new TextBlock
                {
                    Text = env.Name,
                    Foreground = Brushes.White,
                    VerticalAlignment = VerticalAlignment.Center,
                    TextTrimming = TextTrimming.CharacterEllipsis
                });

                var box = new TextBox { Tag = "money" };
                box.TextChanged += (_, _) =>
                {
                    if (!_setting && box == _preset) _touched = true;
                    Recalc();
                };
                Grid.SetColumn(box, 1);
                row.Children.Add(box);

                // «Всё»: вся сумма на этот конверт, остальные обнуляются
                var all = new Button
                {
                    Content = "Всё",
                    Width = 56,
                    Padding = new Thickness(0),
                    Margin = new Thickness(8, 0, 0, 0),
                    Background = B("#2A2A2A"),
                    Foreground = Brushes.White,
                    Style = (Style)FindResource("FormButton")
                };
                all.Click += (_, _) => FillAll(box);
                Grid.SetColumn(all, 2);
                row.Children.Add(all);

                AllocRows.Children.Add(row);
                _rows.Add((env, box));

                if (env.Id == presetEnvelopeId) _preset = box;
            }

            // Если пришли из конверта: сразу режим «Распределить сейчас», вся сумма на него
            SetMode(_preset != null);
        }

        private void FillAll(TextBox target)
        {
            if (!TryAmount(out long cents))
            {
                Error("Сначала введи сумму дохода.");
                return;
            }
            ErrorText.Visibility = Visibility.Collapsed;

            _setting = true;
            foreach (var (_, b) in _rows) b.Text = "";
            target.Text = Fmt(cents);
            _setting = false;

            _touched = true;
            Recalc();
        }

        private void ModeLater_Click(object sender, MouseButtonEventArgs e) => SetMode(false);
        private void ModeNow_Click(object sender, MouseButtonEventArgs e) => SetMode(true);

        private void SetMode(bool now)
        {
            _now = now;
            AllocPanel.Visibility = now ? Visibility.Visible : Visibility.Collapsed;

            void Style(Border b, bool on)
            {
                b.BorderBrush = on ? Brushes.White : B("#3A3A3A");
                b.Background = B(on ? "#2F3A4A" : "#2A2A2A");
            }
            Style(ModeLater, !now);
            Style(ModeNow, now);
            Recalc();
        }

        private void Amount_Changed(object sender, TextChangedEventArgs e)
        {
            if (_preset != null && !_touched)
            {
                _setting = true;
                _preset.Text = TryAmount(out long c) ? Fmt(c) : "";
                _setting = false;
            }
            Recalc();
        }

        private bool TryAmount(out long cents) =>
            Money.TryParseCents(AmountBox.Text, out cents) && cents > 0;

        private bool TryAllocations(out List<(int, long)> list, out long sum)
        {
            list = new();
            sum = 0;
            foreach (var (env, box) in _rows)
            {
                if (string.IsNullOrWhiteSpace(box.Text)) continue;
                if (!Money.TryParseCents(box.Text, out long c) || c < 0) return false;
                if (c == 0) continue;
                list.Add((env.Id, c));
                sum += c;
            }
            return true;
        }

        private void Recalc()
        {
            if (RemainText == null) return;

            TryAmount(out long total);
            if (!TryAllocations(out _, out long sum))
            {
                RemainText.Foreground = Brushes.IndianRed;
                RemainText.Text = "Проверь суммы: нужны числа, например 250 или 12,50.";
                return;
            }

            long left = total - sum;
            RemainText.Foreground = left < 0 ? Brushes.IndianRed : B("#B8BCC4");
            RemainText.Text = left < 0
                ? $"Распределено больше, чем сумма дохода, на {Money.Format(-left)}."
                : $"Распределено {Money.Format(sum)} из {Money.Format(total)}. " +
                  $"Останется в «Нераспределённом»: {Money.Format(left)}.";
        }

        private void Error(string text)
        {
            ErrorText.Text = text;
            ErrorText.Visibility = Visibility.Visible;
        }

        private void Save_Click(object sender, RoutedEventArgs e)
        {
            ErrorText.Visibility = Visibility.Collapsed;

            if (!TryAmount(out long cents)) { Error("Введи сумму дохода больше нуля, например 1800."); return; }

            if (SourceList.SelectedItem is not IncomeSource source)
            { Error("Выбери источник дохода."); return; }

            if (AccountList.SelectedItem is not Account account)
            { Error("Выбери счёт зачисления."); return; }

            if (!DateTime.TryParseExact(DateBox.Text.Trim(), "dd.MM.yyyy", CultureInfo.InvariantCulture,
                    DateTimeStyles.None, out var day))
            { Error("Дата должна быть в формате дд.мм.гггг, например 28.11.2026."); return; }

            var allocations = new List<(int EnvelopeId, long Cents)>();
            if (_now)
            {
                if (!TryAllocations(out var list, out long sum))
                { Error("Суммы распределения должны быть числами, например 250 или 12,50."); return; }

                if (sum > cents)
                { Error($"Распределено больше, чем сумма дохода, на {Money.Format(sum - cents)}."); return; }

                allocations = list;
            }

            try
            {
                DBAFinance.AddIncome(day.Date + DateTime.Now.TimeOfDay, cents, source,
                                     NoteBox.Text.Trim(), allocations, account.Id);
                Saved?.Invoke();
            }
            catch (Exception ex)
            {
                Error("Не удалось записать доход, балансы не изменены. " + ex.Message);
            }
        }

        private void Cancel_Click(object sender, RoutedEventArgs e) => Cancelled?.Invoke();
        private void Manage_Click(object sender, RoutedEventArgs e) => ManageSources?.Invoke();
    }
}