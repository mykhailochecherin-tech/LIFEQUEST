using System.Windows;
using System.Windows.Controls;

namespace LIFEQUEST
{
    public partial class ConfirmDialog : UserControl
    {
        public event Action<bool>? Closed;

        public ConfirmDialog(string title, string message, string okText)
        {
            InitializeComponent();
            TitleText.Text = title;
            MessageText.Text = message;
            OkBtn.Content = okText;
        }

        private void Cancel_Click(object sender, RoutedEventArgs e) => Closed?.Invoke(false);
        private void Ok_Click(object sender, RoutedEventArgs e) => Closed?.Invoke(true);
    }
}