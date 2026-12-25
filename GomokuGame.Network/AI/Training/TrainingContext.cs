using GomokuGame.Models;

namespace GomokuGame.AI.Training
{
    public readonly struct TrainingContext
    {
        public CellState Winner { get; }
        public int LastWinnerIndex { get; }
        public int WinLength { get; }

        public double Discount { get; }
        public double AttackWeight { get; }
        public double DefenseWeight { get; }

        /// <summary>
        /// Индекс первого из последних двух ходов проигравшей стороны в истории
        /// (-1, если проигравшего нет или его ходов в истории не было).
        /// Нужен целям, которые считают хвост партии ошибочным (режим F).
        /// </summary>
        public int LoserTailStart { get; }

        public TrainingContext(
            CellState winner,
            int lastWinnerIndex,
            int winLength,
            double discount,
            double attackWeight,
            double defenseWeight,
            int loserTailStart = -1)
        {
            Winner = winner;
            LastWinnerIndex = lastWinnerIndex;
            WinLength = winLength;
            Discount = discount;
            AttackWeight = attackWeight;
            DefenseWeight = defenseWeight;
            LoserTailStart = loserTailStart;
        }
    }
}