using System;
using GomokuGame.Models;

namespace GomokuGame.AI.Training
{
    /// <summary>
    /// Кодировщик-тренер для Q-сети (плагин G): вход — вся доска 9×9 × 3 канала
    /// (свои/чужие/пусто), выход — 81 Q-значение (по клетке).
    /// Поле 9×9 кодируется целиком; большее/меньшее поле — окно 9×9 с центром на клетке
    /// (col, row), прижатое к границам. Orientation не используется.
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
            if (board == null) throw new ArgumentNullException(nameof(board));

            // Окно 9×9 с центром на клетке (col, row): для поля 9×9 — вся доска.
            var (originX, originY) = QBoardEncoder.WindowOrigin(
                col, row, board.Width, board.Height);
            return QBoardEncoder.EncodeWindow(board, player, originX, originY);
        }
    }
}
