using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace LIFEQUEST
{
    public class LegendRow
    {
        public string Name { get; set; } = "";
        public string Text { get; set; } = "";
        public Brush Brush { get; set; } = Brushes.White;
    }

    public class SpendRow
    {
        public string Name { get; set; } = "";
        public string Text { get; set; } = "";
        public double Percent { get; set; }
        public Brush Brush { get; set; } = Brushes.White;
    }

    public partial class EnvelopeDetailView : UserControl
    {
        private enum Period { Week, Month, Year, All }

        private static readonly string[] Palette =
            { "#3AC4FF", "#3AFF78", "#FCFF3A", "#FF8A3A", "#C73AFF", "#FF3AA8", "#FF3A3A", "#9AA0A6" };

        private readonly int _id;
        private Envelope _env = new();
        private Period _period = Period.Month;
        private readonly bool _ready;

        private static int MonthKey(DateTime d) => d.Year * 12 + d.Month - 1;
        private readonly HashSet<int> _months = new() { MonthKey(DateTime.Today) };
        private bool _monthAuto = true;
        private int _navYear = DateTime.Today.Year;

        private static string MonthName(int key)
        {
            string s = new DateTime(key / 12, key % 12 + 1, 1).ToString("MMMM yyyy", new CultureInfo("ru-RU"));
            return char.ToUpper(s[0]) + s.Substring(1);
        }

        public event Action? Back;
        public event Action? EditRequested;
        public event Action<TransactionType, bool>? Operate;

        public EnvelopeDetailView(int envelopeId)
        {
            InitializeComponent();
            _id = envelopeId;
            _ready = true;
            SizeChanged += (_, _) => ApplyLayout();
            Reload();
        }

        private bool IsExpensesEnv => _env.IsSystem && _env.Name == "Расходы";
        private bool IsUnassignedEnv => _env.IsSystem && _env.Name == "Нераспределённое";

        private static Brush B(string hex) => (Brush)new BrushConverter().ConvertFromString(hex)!;

        private static Color Darken(Color c, double k) =>
            Color.FromRgb((byte)(c.R * k), (byte)(c.G * k), (byte)(c.B * k));

        private static Color Lighten(Color c, double k) =>
            Color.FromRgb((byte)(c.R + (255 - c.R) * k), (byte)(c.G + (255 - c.G) * k), (byte)(c.B + (255 - c.B) * k));

        private static RadialGradientBrush Glow(Color c, byte alpha, Point center, double rx, double ry)
        {
            var b = new RadialGradientBrush { Center = center, GradientOrigin = center, RadiusX = rx, RadiusY = ry };
            b.GradientStops.Add(new GradientStop(Color.FromArgb(alpha, c.R, c.G, c.B), 0));
            b.GradientStops.Add(new GradientStop(Color.FromArgb(0, c.R, c.G, c.B), 1));
            return b;
        }

        public void Reload()
        {
            var found = DBAFinance.GetEnvelopes(true).FirstOrDefault(e => e.Id == _id);
            if (found == null) return;
            if (_monthAuto) { _months.Clear(); _months.Add(MonthKey(DateTime.Today)); }
            _env = found;

            var color = (Color)ColorConverter.ConvertFromString(_env.Color);
            Ico.IconName = _env.Icon;
            // «Нераспределённое»: иконка полностью белая
            Ico.Tint = IsUnassignedEnv ? Brushes.White : new SolidColorBrush(color);

            // Поправка положения: у этих SVG содержимое смещено внутри своего холста.
            // Подбери числа: dx < 0 сдвигает влево, dy > 0 сдвигает вниз.
            double dx = 0, dy = 0;
            if (_env.Icon == "box-arrow-left") dx = -3;
            else if (_env.Icon == "finance") dy = 3;
            Ico.RenderTransform = new TranslateTransform(dx, dy);

            NameText.Text = _env.Name;
            SystemTag.Visibility = _env.IsSystem ? Visibility.Visible : Visibility.Collapsed;
            BalanceText.Text = _env.BalanceText;

            Hero.Background = new LinearGradientBrush(Darken(color, 0.38), Darken(color, 0.07), 45);
            GlowA.Background = Glow(color, 0xB0, new Point(0.92, 0.0), 0.7, 1.3);
            GlowB.Background = Glow(Lighten(color, 0.45), 0x66, new Point(0.0, 1.0), 0.6, 1.2);

            bool custom = !_env.IsSystem;
            EditBtn.Visibility = custom ? Visibility.Visible : Visibility.Collapsed;
            GoalCard.Visibility = custom ? Visibility.Visible : Visibility.Collapsed;
            DeleteBtn.Visibility = custom ? Visibility.Visible : Visibility.Collapsed;
            PeriodPanel.Visibility = IsExpensesEnv ? Visibility.Visible : Visibility.Collapsed;
            SpendCard.Visibility = IsExpensesEnv ? Visibility.Visible : Visibility.Collapsed;

            BuildButtons();
            ApplyGoalState();
            RenderBody();
            UpdateMonthUi();
            ApplyLayout();
        }

        private void ApplyLayout()
        {
            // Шапка: баланс справа, в узком окне уходит под название
            bool narrow = ActualWidth > 0 && ActualWidth < 700;
            if (narrow)
            {
                Grid.SetColumn(BalancePanel, 0);
                Grid.SetColumnSpan(BalancePanel, 2);
                Grid.SetRow(BalancePanel, 1);
                BalancePanel.Margin = new Thickness(0, 18, 0, 0);
                BalanceLabel.TextAlignment = TextAlignment.Left;
                BalanceText.TextAlignment = TextAlignment.Left;
                BalanceText.FontSize = 44;
            }
            else
            {
                Grid.SetColumn(BalancePanel, 1);
                Grid.SetColumnSpan(BalancePanel, 1);
                Grid.SetRow(BalancePanel, 0);
                BalancePanel.Margin = new Thickness(0);
                BalanceLabel.TextAlignment = TextAlignment.Right;
                BalanceText.TextAlignment = TextAlignment.Right;
                BalanceText.FontSize = 56;
            }

            // Цель и короткая история рядом, а в узком окне друг под другом
            bool hasGoalCard = GoalCard.Visibility == Visibility.Visible;
            bool compact = ActualWidth > 0 && ActualWidth < 760;

            if (!hasGoalCard)
            {
                Grid.SetColumn(HistCard, 0);
                Grid.SetColumnSpan(HistCard, 2);
                Grid.SetRow(HistCard, 0);
                HistCard.Margin = new Thickness(0);
            }
            else if (compact)
            {
                Grid.SetColumn(GoalCard, 0);
                Grid.SetColumnSpan(GoalCard, 2);
                Grid.SetRow(GoalCard, 0);
                GoalCard.Margin = new Thickness(0);

                Grid.SetColumn(HistCard, 0);
                Grid.SetColumnSpan(HistCard, 2);
                Grid.SetRow(HistCard, 1);
                HistCard.Margin = new Thickness(0, 16, 0, 0);
            }
            else
            {
                Grid.SetColumn(GoalCard, 0);
                Grid.SetColumnSpan(GoalCard, 1);
                Grid.SetRow(GoalCard, 0);
                GoalCard.Margin = new Thickness(0, 0, 8, 0);

                Grid.SetColumn(HistCard, 1);
                Grid.SetColumnSpan(HistCard, 1);
                Grid.SetRow(HistCard, 0);
                HistCard.Margin = new Thickness(8, 0, 0, 0);
            }
        }

        // ---------- Кнопки по типу конверта ----------
        private void BuildButtons()
        {
            ButtonsPanel.Children.Clear();
            const string green = "#3AFF78", red = "#FF6B6B", blue = "#3AC4FF";

            if (IsUnassignedEnv)
            {
                AddButton("Доход", "plus", green, TransactionType.Income, false);
                AddButton("Расход", "minus", red, TransactionType.Expense, false);
                AddButton("Перевод", "arrow-left-right", blue, TransactionType.Transfer, false);
            }
            else if (IsExpensesEnv)
            {
                AddButton("Расход", "minus", red, TransactionType.Expense, false);
                AddButton("Доход", "plus", green, TransactionType.Income, true);
                AddButton("Перевод", "arrow-left-right", blue, TransactionType.Transfer, false);
            }
            else
            {
                AddButton("Доход", "plus", green, TransactionType.Income, true);
                AddButton("Снять", "minus", red, TransactionType.Expense, false);
                AddButton("Перевод", "arrow-left-right", blue, TransactionType.Transfer, false);
            }
        }

        // Белая широкая кнопка: иконка и подпись, при наведении красится в цвет действия
        private void AddButton(string text, string icon, string hoverHex, TransactionType type, bool toThis)
        {
            var content = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
            content.Children.Add(new IconView
            {
                IconName = icon,
                Width = 18,
                Height = 18,
                Tint = B("#1F1F1F"),
                VerticalAlignment = VerticalAlignment.Center
            });
            content.Children.Add(new TextBlock
            {
                Text = text,
                Margin = new Thickness(10, 0, 0, 0),
                FontWeight = FontWeights.Bold,
                FontSize = 15,
                Foreground = B("#1F1F1F"),
                VerticalAlignment = VerticalAlignment.Center
            });

            var btn = new Button
            {
                Content = content,
                Tag = B(hoverHex),
                Margin = new Thickness(6, 0, 6, 0),
                Style = (Style)FindResource("WideBtn")
            };
            btn.Click += (_, _) => Operate?.Invoke(type, toThis);
            ButtonsPanel.Children.Add(btn);
        }

        // ---------- Цель ----------
        private void ApplyGoalState()
        {
            if (_env.IsSystem) return;

            GoalView.Visibility = _env.HasGoal ? Visibility.Visible : Visibility.Collapsed;
            GoalPencil.Visibility = _env.HasGoal ? Visibility.Visible : Visibility.Collapsed;
            GoalNone.Visibility = _env.HasGoal ? Visibility.Collapsed : Visibility.Visible;
        }

        private void Edit_Click(object sender, RoutedEventArgs e) => EditRequested?.Invoke();
        private void GoalEdit_Click(object sender, RoutedEventArgs e) => EditRequested?.Invoke();

        // ---------- Период (для «Расходов») ----------
        private void Period_Checked(object sender, RoutedEventArgs e)
        {
            if (!_ready || sender is not RadioButton { Tag: string tag }) return;
            _period = Enum.Parse<Period>(tag);
            UpdateMonthUi();
            RenderBody();
        }

        private DateTime PeriodStart()
        {
            var today = DateTime.Today;
            return _period switch
            {
                Period.Week => today.AddDays(-(((int)today.DayOfWeek + 6) % 7)),
                Period.Month => new DateTime(today.Year, today.Month, 1),
                Period.Year => new DateTime(today.Year, 1, 1),
                _ => DateTime.MinValue
            };
        }

        private DateTime PrevStart()
        {
            var s = PeriodStart();
            return _period switch
            {
                Period.Week => s.AddDays(-7),
                Period.Month => s.AddMonths(-1),
                Period.Year => s.AddYears(-1),
                _ => DateTime.MinValue
            };
        }

        // ---------- Тело экрана ----------
        private bool InPeriod(DateTime d) => _period switch
        {
            Period.Week => d >= PeriodStart(),
            Period.Month => _months.Contains(MonthKey(d)),
            Period.Year => d.Year == DateTime.Today.Year,
            _ => true
        };

        private void RenderBody()
        {
            var all = DBAFinance.GetHistory(_id);

            if (IsExpensesEnv)
            {
                var cats = DBAFinance.GetCategories().ToDictionary(c => c.Id, c => c.Name);
                RenderSpend(all, all.Where(t => InPeriod(t.Date)).ToList(), cats);
            }
            else if (!_env.IsSystem && _env.HasGoal)
            {
                RenderGoal();
            }

            var rows = HistoryBuilder.Build(_id, all.Take(5));
            HistoryList.ItemsSource = rows;
            EmptyText.Visibility = rows.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        }

        private void RenderSpend(List<FinanceTransaction> all, List<FinanceTransaction> current,
                                 Dictionary<int, string> cats)
        {
            bool IsSpend(FinanceTransaction t) =>
                t.Type == TransactionType.Expense && t.FromEnvelopeId == _id;

            var spent = current.Where(IsSpend)
                .GroupBy(t => t.CategoryId)
                .Select(g => new
                {
                    Name = g.Key is int c && cats.TryGetValue(c, out var n) ? n : "Без категории",
                    Sum = g.Sum(x => x.AmountCents)
                })
                .OrderByDescending(x => x.Sum)
                .ToList();

            long total = spent.Sum(x => x.Sum);
            SpendTotal.Text = Money.Format(total);
            SpendEmpty.Visibility = total == 0 ? Visibility.Visible : Visibility.Collapsed;

            SpendCompare.Text = "";
            CompareList.ItemsSource = null;
            CompareTitle.Visibility = Visibility.Collapsed;

            if (_period == Period.Month && _months.Count > 1)
            {
                var per = _months.OrderBy(k => k)
                    .Select(k => (Key: k, Sum: all.Where(t => IsSpend(t) && MonthKey(t.Date) == k).Sum(t => t.AmountCents)))
                    .ToList();
                long max = per.Max(x => x.Sum);

                CompareList.ItemsSource = per.Select(x => new SpendRow
                {
                    Name = MonthName(x.Key),
                    Text = Money.Format(x.Sum),
                    Percent = max > 0 ? x.Sum * 100.0 / max : 0,
                    Brush = B(x.Sum == max && max > 0 ? "#FF6B6B" : "#3AC4FF")
                }).ToList();

                CompareTitle.Text = max > 0
                    ? $"Сравнение месяцев. Больше всего: {MonthName(per.First(x => x.Sum == max).Key)}"
                    : "Сравнение месяцев";
                CompareTitle.Visibility = Visibility.Visible;
            }
            else if (_period != Period.All)
            {
                long prev;
                string label;

                if (_period == Period.Month)
                {
                    int pk = _months.First() - 1;
                    prev = all.Where(t => IsSpend(t) && MonthKey(t.Date) == pk).Sum(t => t.AmountCents);
                    label = $"({MonthName(pk)})";
                }
                else
                {
                    var start = PeriodStart();
                    var prevStart = PrevStart();
                    prev = all.Where(t => IsSpend(t) && t.Date >= prevStart && t.Date < start).Sum(t => t.AmountCents);
                    label = _period == Period.Week ? "(прошлая неделя)" : "(прошлый год)";
                }

                if (prev == 0)
                    SpendCompare.Text = total == 0 ? "" : $"В прошлом периоде трат не было {label}";
                else
                {
                    long pct = (long)Math.Round((total - prev) * 100.0 / prev);
                    SpendCompare.Text = pct > 0 ? $"На {pct}% больше, чем раньше {label}"
                                      : pct < 0 ? $"На {-pct}% меньше, чем раньше {label}"
                                      : $"Столько же, сколько раньше {label}";
                }
            }

            SpendList.ItemsSource = spent.Select((x, i) => new SpendRow
            {
                Name = x.Name,
                Text = $"{Money.Format(x.Sum)}  ·  {Math.Round(x.Sum * 100.0 / total)}%",
                Percent = x.Sum * 100.0 / total,
                Brush = B(Palette[i % Palette.Length])
            }).ToList();
        }

        // ---------- Выбор месяцев ----------
        private void UpdateMonthUi()
        {
            bool show = IsExpensesEnv && _period == Period.Month;
            MonthNav.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
            if (!show) YearPanel.Visibility = Visibility.Collapsed;

            MonthLabel.Text = _months.Count == 1
                ? MonthName(_months.First())
                : $"Выбрано месяцев: {_months.Count}";
        }

        private void SetSingleMonth(int key)
        {
            if (key > MonthKey(DateTime.Today)) return;
            _months.Clear();
            _months.Add(key);
            _monthAuto = key == MonthKey(DateTime.Today);
            UpdateMonthUi();
            RenderBody();
        }

        private void MonthPrev_Click(object sender, RoutedEventArgs e) => SetSingleMonth(_months.Min() - 1);
        private void MonthNext_Click(object sender, RoutedEventArgs e) => SetSingleMonth(_months.Max() + 1);

        private void MonthLabel_Down(object sender, MouseButtonEventArgs e)
        {
            if (e.ClickCount != 2) return;
            _navYear = _months.Min() / 12;
            BuildMonthGrid();
            YearPanel.Visibility = Visibility.Visible;
        }

        private void BuildMonthGrid()
        {
            YearLabel.Text = _navYear.ToString();
            MonthGrid.Children.Clear();
            int now = MonthKey(DateTime.Today);

            for (int m = 0; m < 12; m++)
            {
                int key = _navYear * 12 + m;
                string name = new CultureInfo("ru-RU").DateTimeFormat.GetMonthName(m + 1);
                bool on = _months.Contains(key);

                var btn = new Button
                {
                    Content = char.ToUpper(name[0]) + name.Substring(1),
                    Width = 104,
                    Margin = new Thickness(0, 0, 8, 8),
                    IsEnabled = key <= now,
                    Opacity = key <= now ? 1 : 0.35,
                    Background = B(on ? "#FFFFFF" : "#2A2A2A"),
                    Foreground = on ? B("#1F1F1F") : Brushes.White,
                    Style = (Style)FindResource("FormButton")
                };
                btn.Click += (_, _) =>
                {
                    if (_months.Contains(key)) { if (_months.Count > 1) _months.Remove(key); }
                    else _months.Add(key);

                    _monthAuto = false;
                    BuildMonthGrid();
                    UpdateMonthUi();
                    RenderBody();
                };
                MonthGrid.Children.Add(btn);
            }
        }

        private void YearPrev_Click(object sender, RoutedEventArgs e) { _navYear--; BuildMonthGrid(); }
        private void YearNext_Click(object sender, RoutedEventArgs e)
        {
            if (_navYear < DateTime.Today.Year) { _navYear++; BuildMonthGrid(); }
        }
        private void YearDone_Click(object sender, RoutedEventArgs e) => YearPanel.Visibility = Visibility.Collapsed;

        private void RenderGoal()
        {
            RingCanvas.Children.Clear();

            var track = B("#33FFFFFF");
            long goal = _env.GoalCents!.Value;
            long left = Math.Max(0, goal - _env.BalanceCents);

            RingCanvas.Children.Add(Arc(0, 360, track, PenLineCap.Flat));
            if (_env.Progress > 0)
                RingCanvas.Children.Add(Arc(0, _env.Progress * 3.6, B(_env.Color), PenLineCap.Round));

            RingBig.Text = $"{Math.Round(_env.Progress)}%";
            RingSmall.Text = $"из {Money.Format(goal)}";

            Legend.ItemsSource = new List<LegendRow>
            {
                new() { Name = "Накоплено", Brush = B(_env.Color), Text = _env.BalanceText },
                new() { Name = "Осталось", Brush = track, Text = Money.Format(left) }
            };

            NeedText.Text = left == 0 ? "Цель достигнута" : "";
            NeedText.Visibility = left == 0 ? Visibility.Visible : Visibility.Collapsed;
        }

        private static System.Windows.Shapes.Path Arc(double startDeg, double sweepDeg, Brush brush, PenLineCap cap)
        {
            const double c = 95, r = 84;
            sweepDeg = Math.Clamp(sweepDeg, 0.1, 359.99);
            double a0 = (startDeg - 90) * Math.PI / 180;
            double a1 = (startDeg + sweepDeg - 90) * Math.PI / 180;

            var fig = new PathFigure { StartPoint = new Point(c + r * Math.Cos(a0), c + r * Math.Sin(a0)) };
            fig.Segments.Add(new ArcSegment(
                new Point(c + r * Math.Cos(a1), c + r * Math.Sin(a1)),
                new Size(r, r), 0, sweepDeg > 180, SweepDirection.Clockwise, true));

            return new System.Windows.Shapes.Path
            {
                Data = new PathGeometry(new[] { fig }),
                Stroke = brush,
                StrokeThickness = 20,
                StrokeStartLineCap = cap,
                StrokeEndLineCap = cap
            };
        }

        // ---------- История ----------
        private void Row_Down(object sender, MouseButtonEventArgs e)
        {
            if (e.ClickCount != 2) return;
            if (sender is FrameworkElement { DataContext: HistoryRow r })
            {
                e.Handled = true;
                TxUi.Open(r, Reload);
            }
        }

        private void AllHistory_Click(object sender, RoutedEventArgs e)
        {
            var page = new HistoryPage(_id, _env.Name);
            page.Changed += Reload;
            page.Back += () =>
            {
                HistoryHost.Content = null;
                HistoryLayer.Visibility = Visibility.Collapsed;
            };
            HistoryHost.Content = page;
            HistoryLayer.Visibility = Visibility.Visible;
        }

        // ---------- Удаление ----------
        private void Delete_Click(object sender, RoutedEventArgs e)
        {
            string msg = _env.BalanceCents > 0
                ? $"На конверте «{_env.Name}» сейчас {_env.BalanceText}. Эти деньги вернутся в «Нераспределённое». История операций сохранится."
                : $"Конверт «{_env.Name}» будет удалён. История операций сохранится.";

            (Application.Current.MainWindow as MainWindow)?.Confirm("Удалить конверт?", msg, "Удалить", DoDelete);
        }

        private void DoDelete()
        {
            try
            {
                if (_env.BalanceCents > 0)
                {
                    var unassigned = DBAFinance.GetEnvelopes()
                        .FirstOrDefault(x => x.IsSystem && x.Name == "Нераспределённое");
                    if (unassigned == null) return;

                    DBAFinance.AddTransaction(new FinanceTransaction
                    {
                        Date = DateTime.Now,
                        AmountCents = _env.BalanceCents,
                        Type = TransactionType.Transfer,
                        FromEnvelopeId = _env.Id,
                        ToEnvelopeId = unassigned.Id,
                        Comment = "Закрытие конверта"
                    });
                }

                DBAFinance.ArchiveEnvelope(_env.Id);
                Back?.Invoke();
            }
            catch (Exception ex)
            {
                (Application.Current.MainWindow as MainWindow)?.Confirm(
                    "Не удалось закрыть конверт", ex.Message, "Понятно", () => { });
            }
        }

        private void Back_Click(object sender, RoutedEventArgs e) => Back?.Invoke();
    }
}