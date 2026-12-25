using GomokuGame.Models;

namespace GomokuGame.AI.Training
{
    /// <summary>
    /// Кодировщик входа сети GradeMain: окно 9×9 × 4 канала.
    ///
    /// Обучение здесь больше не живёт (легаси-путь по истории MoveRecord
    /// удалён): общий цикл обучения — в <see cref="GameLearningRunner"/>,
    /// а конкретный сеть/плагин задаётся делегатом train.
    /// </summary>
    public sealed partial class GradeMain : IBoardNetworkTrainer
    {
        public int InputSize => StateEncoder.InputSize;

        public int OutputSize => 1;

        public double[] Encode(
            GameBoard board,
            int row,
            int col,
            CellState player,
            int orientation = 0)
        {
            return StateEncoder.Encode(
                board,
                row,
                col,
                player,
                orientation);
        }
    }
}
