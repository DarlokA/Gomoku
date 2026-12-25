using System;
using GomokuGame.AI.Plugins;
using GomokuGame.Models;

namespace GomokuGame.AI.Training
{
    /// <summary>
    /// Кодировщик входа/выхода Q-сети (архитектура B): вся доска 9×9 → оценка
    /// каждой клетки.
    ///
    /// Вход: 3 канала × 81 клетка = 243 значения:
    ///   канал 0 — «свои» (фишки игрока, для которого кодируем),
    ///   канал 1 — «чужие»,
    ///   канал 2 — «пусто».
    /// Выход: 81 значение — Q-оценка клетки (sigmoid, 0..1).
    ///
    /// Порядок клеток row-major: индекс = y * 9 + x (y — строка, x — столбец).
    /// </summary>
    public static class QBoardEncoder
    {
        /// <summary>Сторона квадратного поля, на которое рассчитана Q-сеть.</summary>
        public const int BoardSize = 9;

        /// <summary>Число клеток поля: 9×9 = 81.</summary>
        public const int CellCount = BoardSize * BoardSize;

        /// <summary>Число входных каналов: свои / чужие / пусто.</summary>
        public const int Channels = 3;

        /// <summary>Размер входа сети: 81×3 = 243.</summary>
        public const int InputSize = CellCount * Channels;

        /// <summary>Размер выхода сети: 81 (Q-значение на каждую клетку).</summary>
        public const int OutputSize = CellCount;

        /// <summary>Индекс клетки в векторах входа/выхода: row-major (y — строка, x — столбец).</summary>
        public static int CellIndex(int x, int y) => y * BoardSize + x;

        /// <summary>
        /// Кодирует поле плагина (фишки уже относительные: свои/чужие) во вход Q-сети.
        /// Требуется поле 9×9.
        /// </summary>
        public static double[] Encode(Playfield field)
        {
            if (field == null) throw new ArgumentNullException(nameof(field));

            if (field.Width != BoardSize || field.Height != BoardSize)
            {
                throw new FormatException(
                    $"Q-сеть рассчитана на поле {BoardSize}×{BoardSize}, " +
                    $"а получено {field.Width}×{field.Height}.");
            }

            var result = new double[InputSize];

            for (int y = 0; y < BoardSize; y++)
            {
                for (int x = 0; x < BoardSize; x++)
                {
                    int i = CellIndex(x, y);
                    switch (field.CellAt(x, y))
                    {
                        case PlayfieldCell.Own:
                            result[0 * CellCount + i] = 1.0;
                            break;
                        case PlayfieldCell.Enemy:
                            result[1 * CellCount + i] = 1.0;
                            break;
                        default:
                            result[2 * CellCount + i] = 1.0;
                            break;
                    }
                }
            }

            return result;
        }

        /// <summary>
        /// Кодирует абсолютную доску с точки зрения игрока <paramref name="me"/>
        /// (для кодировщика тренера: свои — me, чужие — соперник). Требуется 9×9.
        /// </summary>
        public static double[] Encode(GameBoard board, CellState me)
        {
            if (board == null) throw new ArgumentNullException(nameof(board));

            if (board.Width != BoardSize || board.Height != BoardSize)
            {
                throw new FormatException(
                    $"Q-сеть рассчитана на поле {BoardSize}×{BoardSize}, " +
                    $"а получено {board.Width}×{board.Height}.");
            }

            var result = new double[InputSize];

            for (int y = 0; y < BoardSize; y++)
            {
                for (int x = 0; x < BoardSize; x++)
                {
                    int i = CellIndex(x, y);
                    var state = board[y, x];

                    if (state == CellState.Empty)
                        result[2 * CellCount + i] = 1.0;
                    else if (state == me)
                        result[0 * CellCount + i] = 1.0;
                    else
                        result[1 * CellCount + i] = 1.0;
                }
            }

            return result;
        }
    }
}
