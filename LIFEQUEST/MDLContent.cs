using System;
using System.Collections.Generic;
using System.Text;
using System.Globalization;
using System.Windows.Media;

namespace LIFEQUEST
{
    public static class Money
    {
        public static string Format(long cents) =>
            (cents / 100m).ToString("N2", CultureInfo.CurrentCulture) + " €";

        public static bool TryParseCents(string text, out long cents)
        {
            cents = 0;
            text = text.Trim().Replace(',', '.').Replace(" ", "");
            if (!decimal.TryParse(text, NumberStyles.AllowDecimalPoint,
                    CultureInfo.InvariantCulture, out var v)) return false;
            cents = (long)Math.Round(v * 100, MidpointRounding.AwayFromZero);
            return true;
        }
    }

    public enum TransactionType { Income, Expense, Transfer, AccountTransfer }

    public class Envelope
    {
        public int Id { get; set; }
        public string Name { get; set; } = "";
        public string Icon { get; set; } = "piggy-bank-fill";
        public string Color { get; set; } = "#3AC4FF";
        public long? GoalCents { get; set; }      // цель, null = без цели
        public bool IsSystem { get; set; }        // Нераспределённое, Расходы
        public bool IsArchived { get; set; }
        public long BalanceCents { get; set; }    // считается из истории, в базе не хранится
        public string BalanceText => Money.Format(BalanceCents);
        public string ProgressText => GoalCents is > 0
            ? $"{Math.Clamp(BalanceCents * 100 / GoalCents.Value, 0, 100)}%"
            : BalanceText;
        public string Label => $"{Name} ({BalanceText})";
        public bool HasGoal => GoalCents is > 0;
        public double Progress => GoalCents is > 0
            ? Math.Clamp(BalanceCents * 100.0 / GoalCents.Value, 0, 100)
            : 0;
        public Brush GlowBrush
        {
            get
            {
                var c = (System.Windows.Media.Color)ColorConverter.ConvertFromString(Color);
                var b = new RadialGradientBrush
                {
                    Center = new System.Windows.Point(1, 0),
                    GradientOrigin = new System.Windows.Point(1, 0),
                    RadiusX = 1.0,
                    RadiusY = 1.5
                };
                b.GradientStops.Add(new GradientStop(System.Windows.Media.Color.FromArgb(0x66, c.R, c.G, c.B), 0));
                b.GradientStops.Add(new GradientStop(System.Windows.Media.Color.FromArgb(0x00, c.R, c.G, c.B), 1));
                b.Freeze();
                return b;
            }
        }
    }

    public class Category
    {
        public int Id { get; set; }
        public string Name { get; set; } = "";
    }

    public class FinanceTransaction
    {
        public int? SourceId { get; set; }   // источник дохода
        public int? IncomeId { get; set; }
        public int? AccountId { get; set; }     // счёт: куда пришёл доход / откуда ушёл расход / откуда перевод
        public int? ToAccountId { get; set; }   // счёт назначения для перевода между счетами
        public int Id { get; set; }
        public DateTime Date { get; set; }
        public long AmountCents { get; set; }
        public TransactionType Type { get; set; }
        public int? FromEnvelopeId { get; set; }  // откуда (null для дохода)
        public int? ToEnvelopeId { get; set; }    // куда (null для расхода)
        public int? CategoryId { get; set; }
        public string Comment { get; set; } = "";
    }
}