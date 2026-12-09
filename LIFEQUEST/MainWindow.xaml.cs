using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Runtime.InteropServices;
using System.Windows.Interop;
using System.Windows.Input;
using System.Windows.Threading;

namespace LIFEQUEST
{
    public partial class MainWindow : Window
    {
        private UserControl? _overlay;

        // Показывает окно поверх всего приложения (с затемнением)
        public void ShowOverlay(UserControl d)
        {
            CloseOverlay(_overlay);
            Grid.SetRowSpan(d, 2);
            _overlay = d;
            Root.Children.Add(d);
        }

        public void CloseOverlay(UserControl? d)
        {
            if (d == null) return;
            Root.Children.Remove(d);
            if (_overlay == d) _overlay = null;
        }
        private DateTime _day = DateTime.Today;
        private void BtnRefresh_Click(object sender, RoutedEventArgs e) => Refresh();

        private void Refresh()
        {
            if (ContentHost.Content is FinanceView fv) fv.RefreshAll();
        }

        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

        protected override void OnSourceInitialized(EventArgs e)
        {
            base.OnSourceInitialized(e);
            ApplyFrame();
        }

        // В обычном окне: скруглённые углы и светлая рамка. В развёрнутом: без них.
        private void ApplyFrame()
        {
            var h = new WindowInteropHelper(this).Handle;
            if (h == IntPtr.Zero) return;

            bool max = WindowState == WindowState.Maximized;

            int round = max ? 1 : 2;                                 // 1 = не скруглять, 2 = скруглять
            DwmSetWindowAttribute(h, 33, ref round, sizeof(int));

            int border = max ? unchecked((int)0xFFFFFFFE) : 0x00E6E6E6;   // 0xFFFFFFFE = без рамки
            DwmSetWindowAttribute(h, 34, ref border, sizeof(int));
        }
        private bool _suppress;

        public MainWindow()
        {
            InitializeComponent();
            var dayTimer = new DispatcherTimer { Interval = TimeSpan.FromMinutes(1) };
            dayTimer.Tick += (_, _) =>
            {
                if (DateTime.Today != _day) { _day = DateTime.Today; Refresh(); }
            };
            dayTimer.Start();
            PreviewKeyDown += (_, e) => { if (e.Key == Key.F5) { Refresh(); e.Handled = true; } };
            DBAFinance.Init();

            // Без рамки развёрнутое окно вылезает за экран, компенсируем отступом
            StateChanged += (_, _) =>
            {
                Root.Margin = WindowState == WindowState.Maximized ? new Thickness(8) : new Thickness(0);
                ApplyFrame();
            };

            BtnDaily.IsChecked = true;
        }

        private void BtnMin_Click(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;
        private void BtnMax_Click(object sender, RoutedEventArgs e) =>
            WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
        private void BtnClose_Click(object sender, RoutedEventArgs e) => TryClose();
        private void BtnExit_Click(object sender, RoutedEventArgs e) => TryClose();

        private void TryClose()
        {
            if (ConfirmLeave()) Close();
        }

        private bool _menuOpen = true;

        private void BtnToggle_Click(object sender, RoutedEventArgs e)
        {
            _menuOpen = !_menuOpen;

            var anim = new DoubleAnimation(_menuOpen ? 210 : 0, TimeSpan.FromMilliseconds(260))
            {
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
            };

            if (_menuOpen)
                MenuPanel.Visibility = Visibility.Visible;
            else
                anim.Completed += (_, _) => { if (!_menuOpen) MenuPanel.Visibility = Visibility.Collapsed; };

            MenuPanel.BeginAnimation(WidthProperty, anim);
        }

        // Если открыта форма, спрашиваем подтверждение
        private bool ConfirmLeave()
        {
            if (EditLock.Active)
            {
                MessageBox.Show("Сначала заверши или отмени редактирование.", "LIFEQUEST");
                return false;
            }

            if (ContentHost.Content is FinanceView { IsEditing: true } fv)
            {
                var r = MessageBox.Show("Ты сейчас редактируешь. Выйти без сохранения?",
                    "LIFEQUEST", MessageBoxButton.YesNo, MessageBoxImage.Question);
                if (r != MessageBoxResult.Yes) return false;
                fv.CloseForm();
            }
            return true;
        }

        private void SwitchTab(string title, Func<UIElement> make)
        {
            if (_suppress) return;
            if (!ConfirmLeave())
            {
                // Отказался: возвращаем выбор на «Финансы»
                _suppress = true;
                BtnFinance.IsChecked = true;
                _suppress = false;
                return;
            }
            SectionTitle.Text = title;
            ContentHost.Content = make();
        }

        private void BtnDaily_Checked(object sender, RoutedEventArgs e)
            => SwitchTab("Ежедневные дела", () => Placeholder("Ежедневные дела"));

        private void BtnSleep_Checked(object sender, RoutedEventArgs e)
            => SwitchTab("Сон", () => Placeholder("Сон"));

        private void BtnFinance_Checked(object sender, RoutedEventArgs e)
            => SwitchTab("Финансы", () => new FinanceView());

        private static TextBlock Placeholder(string name) => new TextBlock
        {
            Text = name + ": скоро",
            Foreground = Brushes.Gray,
            FontSize = 18,
            Margin = new Thickness(20)
        };
        private ConfirmDialog? _dialog;

        // Затемняет всё окно и спрашивает подтверждение
        public void Confirm(string title, string message, string okText, Action onYes)
        {
            if (_dialog != null) return;

            var d = new ConfirmDialog(title, message, okText);
            Grid.SetRowSpan(d, 2);
            d.Closed += yes =>
            {
                Root.Children.Remove(d);
                _dialog = null;
                if (yes) onYes();
            };
            _dialog = d;
            Root.Children.Add(d);
        }
    }
}