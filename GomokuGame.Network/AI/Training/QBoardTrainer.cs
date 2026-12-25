using GomokuGame.Models;

namespace GomokuGame.AI.Training
{
    /// <summary>
    /// Кодировщик-тренер для Q-сети (плагин G): вход — вся доска 9×9 × 3 канала
    /// (свои/чужие/пусто), выход — 81 Q-значение (по клетке).
    /// Параметры row/col/orientation игнорируются: состояние — это вся доска.
    /// </summary>
    public sealed class QBoardTrainer : IBoardNetworkTrainer
    {
        public int InputSize => QBoardEncoder.InputSize;

        public int OutputSize => QBoardEncoder.OutputSize;

        public double[] Encode(
            GameBoard board,
            int row,
            int col,
            CellState player,
            int orientation = 0)
        {
            return QBoardEncoder.Encode(board, player);
        }
    }
}
