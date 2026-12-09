using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace LIFEQUEST
{
    public partial class EnvelopePage : UserControl
    {
        public event Action? Cancelled;
        public event Action<string, string, string, long?>? Created;

        private static readonly string[] Palette =
            { "#3AC4FF", "#3AFF78", "#FCFF3A", "#FF8A3A", "#C73AFF", "#FF3AA8", "#FF3A3A", "#9AA0A6" };

        public EnvelopePage() : this(null) { }

        public EnvelopePage(Envelope? env)
        {
            InitializeComponent();
            IconList.ItemsSource = IconCatalog.Choosable;

            var colors = Palette.ToList();
            if (env != null && !colors.Any(c => string.Equals(c, env.Color, StringComparison.OrdinalIgnoreCase)))
                colors.Add(env.Color);
            ColorList.ItemsSource = colors;

            if (env == null)
            {
                IconList.SelectedIndex = 0;
                ColorList.SelectedIndex = 0;
                return;
            }

            // Режим изменения: поля заполняются текущими значениями
            TitleText.Text = "Изменить конверт";
            SubmitBtn.Content = "Сохранить";
            NameBox.Text = env.Name;

            IconList.SelectedItem = env.Icon;
            if (IconList.SelectedItem == null) IconList.SelectedIndex = 0;

            ColorList.SelectedItem = colors.First(c => string.Equals(c, env.Color, StringComparison.OrdinalIgnoreCase));

            if (env.HasGoal)
                GoalBox.Text = (env.GoalCents!.Value / 100m).ToString("0.##", CultureInfo.InvariantCulture);
        }

        private void Avatar_Click(object sender, RoutedEventArgs e) => IconPopup.IsOpen = true;

        private void Icon_Changed(object sender, SelectionChangedEventArgs e)
        {
            if (IconList.SelectedItem is string name)
            {
                PreviewIcon.IconName = name;
                IconPopup.IsOpen = false;
            }
        }

        private void Color_Changed(object sender, SelectionChangedEventArgs e)
        {
            if (ColorList.SelectedItem is string hex)
                PreviewIcon.Tint = (Brush)new BrushConverter().ConvertFromString(hex)!;
        }

        private void Back_Click(object sender, RoutedEventArgs e) => Cancelled?.Invoke();

        private void Error(string text)
        {
            ErrorText.Text = text;
            ErrorText.Visibility = Visibility.Visible;
        }

        private void Create_Click(object sender, RoutedEventArgs e)
        {
            if (string.IsNullOrWhiteSpace(NameBox.Text)) { Error("Введи название."); return; }

            long? goal = null;
            if (!string.IsNullOrWhiteSpace(GoalBox.Text))
            {
                if (!Money.TryParseCents(GoalBox.Text, out long g) || g <= 0)
                { Error("Цель должна быть суммой больше нуля."); return; }
                goal = g;
            }

            Created?.Invoke(NameBox.Text.Trim(),
                            (string)IconList.SelectedItem,
                            (string)ColorList.SelectedItem,
                            goal);
        }
    }
}