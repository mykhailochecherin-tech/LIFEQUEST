using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace LIFEQUEST
{
    public partial class FinanceView : UserControl
    {
        private List<Envelope> _envelopes = new();
        private List<Category> _categories = new();

        public bool IsEditing => FormLayer.Visibility == Visibility.Visible;

        public FinanceView()
        {
            InitializeComponent();
            SizeChanged += (_, _) => ApplyLayout();
            Reload();
            ApplyLayout();
        }

        private void ApplyLayout()
        {
            TotalText.FontSize = ActualWidth > 0 && ActualWidth < 620 ? 44 : 64;
        }

        private void Reload()
        {
            _envelopes = DBAFinance.GetEnvelopes();
            _categories = DBAFinance.GetCategories();

            var custom = _envelopes.Where(e => !e.IsSystem).ToList();
            BaseList.ItemsSource = _envelopes.Where(e => e.IsSystem).ToList();
            EnvelopeList.ItemsSource = custom;
            EmptyCustom.Visibility = custom.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

            TotalText.Text = Money.Format(_envelopes.Sum(e => e.BalanceCents));

            ReloadAccounts();
        }

        // Остатки по счетам и сверка с конвертами. Это одни и те же деньги, они не складываются.
        private void ReloadAccounts()
        {
            AccountList.ItemsSource = DBAFinance.GetAccounts(false);

            long accTotal = DBAFinance.GetAccounts(true).Sum(a => a.BalanceCents);
            long envTotal = DBAFinance.GetEnvelopes(true).Sum(e => e.BalanceCents);

            AccountTotal.Text = $"Итого по счетам: {Money.Format(accTotal)}";

            if (accTotal != envTotal)
            {
                ReconcileWarn.Text = $"Сумма по счетам и по конвертам расходится на {Money.Format(accTotal - envTotal)}. " +
                                     "Проверь стартовые остатки (карандаш справа).";
                ReconcileWarn.Visibility = Visibility.Visible;
            }
            else ReconcileWarn.Visibility = Visibility.Collapsed;
        }

        private void OpenForm(UIElement page)
        {
            FormHost.Content = page;
            FormLayer.Visibility = Visibility.Visible;
        }

        public void CloseForm()
        {
            FormHost.Content = null;
            FormLayer.Visibility = Visibility.Collapsed;
        }

        // Вызывается кнопкой обновления и клавишей F5
        public void RefreshAll()
        {
            Reload();
            (DetailHost.Content as EnvelopeDetailView)?.Reload();
        }

        // ---------- Счета ----------
        private void Accounts_Click(object sender, RoutedEventArgs e)
        {
            var page = new AccountsPage();
            page.Back += () => { CloseForm(); Reload(); };
            OpenForm(page);
        }

        private void AccTransfer_Click(object sender, RoutedEventArgs e)
        {
            var page = new AccountTransferPage();
            page.Cancelled += CloseForm;
            page.Saved += () => { CloseForm(); RefreshAll(); };
            OpenForm(page);
        }

        // Главная история всех операций
        private void AllHistory_Click(object sender, RoutedEventArgs e)
        {
            var page = new HistoryPage(null, "все операции");
            page.Changed += RefreshAll;
            page.Back += () =>
            {
                DetailHost.Content = null;
                DetailLayer.Visibility = Visibility.Collapsed;
                Reload();
            };
            DetailHost.Content = page;
            DetailLayer.Visibility = Visibility.Visible;
        }

        // ---------- Доход ----------
        private void NewIncome_Click(object sender, RoutedEventArgs e) => OpenIncome(null);
        private void Sources_Click(object sender, RoutedEventArgs e) => OpenSources(null);

        private void OpenIncome(int? presetEnvelopeId)
        {
            var page = new IncomePage(_envelopes, presetEnvelopeId);
            page.Cancelled += CloseForm;
            page.Saved += () => { CloseForm(); RefreshAll(); };
            page.ManageSources += () => OpenSources(() => OpenIncome(presetEnvelopeId));
            OpenForm(page);
        }

        private void OpenSources(Action? then)
        {
            var page = new IncomeSourcesPage();
            page.Back += () => { if (then != null) then(); else CloseForm(); };
            OpenForm(page);
        }

        // ---------- Расход и перевод между конвертами ----------
        private void Operate(TransactionType type, int? selectedId = null, bool toSelected = false)
        {
            if (type == TransactionType.Income) { OpenIncome(selectedId); return; }

            var page = new OperationPage(type, _envelopes, _categories, selectedId, toSelected);
            page.Cancelled += CloseForm;
            page.Done += t =>
            {
                try
                {
                    DBAFinance.AddTransaction(t);
                }
                catch (Exception ex)
                {
                    page.ShowError(ex.Message);
                    return;
                }
                CloseForm();
                RefreshAll();
            };
        }

        private void NewEnvelope_Click(object sender, RoutedEventArgs e)
        {
            var page = new EnvelopePage();
            page.Cancelled += CloseForm;
            page.Created += (name, icon, color, goal) =>
            {
                DBAFinance.AddEnvelope(name, icon, color, goal);
                CloseForm();
                Reload();
            };
            OpenForm(page);
        }

        private void EditEnvelope(int id)
        {
            var env = DBAFinance.GetEnvelopes(true).FirstOrDefault(x => x.Id == id);
            if (env == null) return;

            var page = new EnvelopePage(env);
            page.Cancelled += CloseForm;
            page.Created += (name, icon, color, goal) =>
            {
                DBAFinance.UpdateEnvelope(id, name, icon, color, goal);
                CloseForm();
                RefreshAll();
            };
            OpenForm(page);
        }

        // ---------- Вход в конверт ----------
        private void Card_Click(object sender, MouseButtonEventArgs e)
        {
            if (sender is FrameworkElement { DataContext: Envelope env })
                OpenEnvelope(env);
        }

        private void OpenEnvelope(Envelope? env)
        {
            if (env == null) return;

            var view = new EnvelopeDetailView(env.Id);
            view.DistributeRequested += OpenDistribute;
            view.Operate += (type, toThis) => Operate(type, env.Id, toThis);
            view.EditRequested += () => EditEnvelope(env.Id);
            view.Back += () =>
            {
                DetailHost.Content = null;
                DetailLayer.Visibility = Visibility.Collapsed;
                Reload();
            };
            DetailHost.Content = view;
            DetailLayer.Visibility = Visibility.Visible;
        }
        private void OpenDistribute()
        {
            var page = new DistributePage();
            page.Cancelled += CloseForm;
            page.Saved += () => { CloseForm(); RefreshAll(); };
            OpenForm(page);
        }
    }
}