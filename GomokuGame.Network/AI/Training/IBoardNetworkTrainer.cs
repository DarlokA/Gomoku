using GomokuGame.Models;

namespace GomokuGame.AI.Training
{
    /// <summary>
    /// Кодирует позицию доски для входа сети.
    ///
    /// Метод обучения отсюда удалён вместе с легаси-путём: обучение
    /// идёт через <see cref="GameLearningRunner"/> поверх
    /// <see cref="TrainingRunSettings"/> (плагин или обёртка), а не
    /// через тренера, знающего про <see cref="AiPlayer"/>.
    /// </summary>
    public interface IBoardNetworkTrainer
    {
        int InputSize { get; }

        /// <summary>
        /// Число выходов сети, которое ждёт этот кодировщик: 1 — общая оценка позиции
        /// (GradeMain-плагины), N — по значению на клетку (Q-сеть).
        /// </summary>
        int OutputSize { get; }

        double[] Encode(
            GameBoard board,
            int row,
            int col,
            CellState player,
            int orientation = 0);
    }
}
