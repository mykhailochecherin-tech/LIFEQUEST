using System.ComponentModel;
using System.Windows;
using System.Windows.Media;

namespace LIFEQUEST
{
    // Пока открыта форма редактирования, меню и «Выйти» не работают
    public static class EditLock
    {
        public static bool Active;
    }

    public class HistoryRow : INotifyPropertyChanged
    {
        public string HeaderText { get; set; } = "";
        public Visibility HeaderVis { get; set; } = Visibility.Collapsed;
        public Visibility RowVis { get; set; } = Visibility.Visible;
        public string IconName { get; set; } = "";
        public Brush IconBrush { get; set; } = Brushes.White;
        public string DateText { get; set; } = "";
        public string Description { get; set; } = "";
        public string AmountText { get; set; } = "";
        public int TxId { get; set; }
        public bool IsIncome { get; set; }
        public long AmountCents { get; set; }
        public TransactionType Type { get; set; }

        public string AccountKind { get; set; } = "none";
        public Brush AccountBrush { get; set; } = Brushes.White;
        public string AccountTip { get; set; } = "";
        public Visibility AccountVis { get; set; } = Visibility.Collapsed;

        public string AccountKind2 { get; set; } = "none";
        public Brush AccountBrush2 { get; set; } = Brushes.White;
        public Visibility Account2Vis { get; set; } = Visibility.Collapsed;

        // Какие кнопки показывать в раскрытой строке
        public Visibility EditVis =>
            Type is TransactionType.Expense or TransactionType.Transfer ? Visibility.Visible : Visibility.Collapsed;
        public Visibility DetailsVis => IsIncome ? Visibility.Visible : Visibility.Collapsed;

        private bool _isOpen;
        public bool IsOpen
        {
            get => _isOpen;
            set { _isOpen = value; PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsOpen))); }
        }

        public event PropertyChangedEventHandler? PropertyChanged;
    }
}