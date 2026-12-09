using System.Text;
using System.Windows;

namespace LIFEQUEST
{
    public class IncomeSource
    {
        public int Id { get; set; }
        public string Name { get; set; } = "";
        public string Icon { get; set; } = "star-fill";
        public string Color { get; set; } = "#3AC4FF";
        public bool IsHidden { get; set; }

        public string HiddenText => IsHidden ? "скрыт" : "";
        public string ToggleText => IsHidden ? "Показать" : "Скрыть";
        public double RowOpacity => IsHidden ? 0.5 : 1.0;
    }

    // Окно с деталями дохода: сумма, дата, куда распределено, сколько осталось
    public static class IncomeDetails
    {
        public static void Show(HistoryRow r)
        {
            if (!r.IsIncome) return;

            var allocs = DBAFinance.GetAllocations(r.TxId);
            long sum = allocs.Sum(a => a.Cents);

            var sb = new StringBuilder();
            sb.AppendLine(r.Description);
            sb.AppendLine(r.AmountText + "   " + r.DateText);
            sb.AppendLine();

            if (allocs.Count == 0)
            {
                sb.Append("Распределения нет: вся сумма лежит в «Нераспределённом».");
            }
            else
            {
                sb.AppendLine("Распределено:");
                foreach (var a in allocs)
                    sb.AppendLine($"• {a.Name}: {Money.Format(a.Cents)}");
                sb.Append($"Осталось в «Нераспределённом»: {Money.Format(r.AmountCents - sum)}");
            }

            (Application.Current.MainWindow as MainWindow)?.Confirm("Доход", sb.ToString(), "Закрыть", () => { });
        }
    }
}