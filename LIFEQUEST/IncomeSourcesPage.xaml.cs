using System.Windows;
using System.Windows.Controls;

namespace LIFEQUEST
{
    public partial class IncomeSourcesPage : UserControl
    {
        public event Action? Back;

        private static readonly string[] Palette =
            { "#3AC4FF", "#3AFF78", "#FCFF3A", "#FF8A3A", "#C73AFF", "#FF3AA8", "#FF3A3A", "#9AA0A6" };

        private int? _editId;

        public IncomeSourcesPage()
        {
            InitializeComponent();
            IconList.ItemsSource = IconCatalog.Choosable;
            ColorList.ItemsSource = Palette;
            ResetForm();
            LoadList();
        }

        private void LoadList() => List.ItemsSource = DBAFinance.GetIncomeSources(true);

        private void ResetForm()
        {
            _editId = null;
            FormTitle.Text = "Новый источник";
            NameBox.Text = "";
            IconList.SelectedIndex = 0;
            ColorList.SelectedIndex = 0;
            ErrorText.Visibility = Visibility.Collapsed;
        }

        private void Edit_Click(object sender, RoutedEventArgs e)
        {
            if (sender is not FrameworkElement { DataContext: IncomeSource s }) return;

            _editId = s.Id;
            FormTitle.Text = "Изменить источник";
            NameBox.Text = s.Name;
            IconList.SelectedItem = s.Icon;
            if (IconList.SelectedItem == null) IconList.SelectedIndex = 0;
            ColorList.SelectedItem = Palette.FirstOrDefault(p => string.Equals(p, s.Color, StringComparison.OrdinalIgnoreCase));
            if (ColorList.SelectedItem == null) ColorList.SelectedIndex = 0;
            ErrorText.Visibility = Visibility.Collapsed;
        }

        private void Toggle_Click(object sender, RoutedEventArgs e)
        {
            if (sender is not FrameworkElement { DataContext: IncomeSource s }) return;
            DBAFinance.SetIncomeSourceHidden(s.Id, !s.IsHidden);
            LoadList();
        }

        private void Save_Click(object sender, RoutedEventArgs e)
        {
            if (string.IsNullOrWhiteSpace(NameBox.Text))
            {
                ErrorText.Text = "Введи название.";
                ErrorText.Visibility = Visibility.Visible;
                return;
            }

            string icon = (string)(IconList.SelectedItem ?? "star-fill");
            string color = (string)(ColorList.SelectedItem ?? Palette[0]);

            if (_editId is int id) DBAFinance.UpdateIncomeSource(id, NameBox.Text.Trim(), icon, color);
            else DBAFinance.AddIncomeSource(NameBox.Text.Trim(), icon, color);

            ResetForm();
            LoadList();
        }

        private void Reset_Click(object sender, RoutedEventArgs e) => ResetForm();
        private void Back_Click(object sender, RoutedEventArgs e) => Back?.Invoke();
    }
}