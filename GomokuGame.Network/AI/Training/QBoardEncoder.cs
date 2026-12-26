using System;
using GomokuGame.AI.Plugins;
using GomokuGame.Models;

namespace GomokuGame.AI.Training
{
    /// <summary>
    /// Кодировщик входа/выхода Q-сети (архитектура B): окно 9×9 → оценка
    /// каждой клетки окна.
    ///
    /// Вход: 3 канала × 81 клетка = 243 значения:
    ///   канал 0 — «свои» (фишки игрока, для которого кодируем),
    ///   канал 1 — «чужие»,
    ///   канал 2 — «пусто».
    /// Выход: 81 значение — Q-оценка клетки (sigmoid, 0..1).
    ///
    /// Порядок клеток row-major: индекс = y * 9 + x (y — строка, x — столбец).
    ///
    /// Поле 9×9 кодируется целиком (одно окно, как раньше). Поле другого размера
    /// обходится окнами 9×9 (<see cref="WindowOrigin"/>): клетка оценивается окном,
    /// центрированным на ней с прижатием к границам поля; клетки за границей поля
    /// кодируются как «чужие» (стена — ходов там нет).
    /// </summary>
    public static class QBoardEncoder
    {
        /// <summary>Сторона квадратного окна, на которое рассчитана Q-сеть.</summary>
        public const int BoardSize = 9;

        /// <summary>Полуразмер окна: 4 (то есть -4..+4, всего 9).</summary>
        public const int Half = BoardSize / 2;

        /// <summary>Число клеток окна: 9×9 = 81.</summary>
        public const int CellCount = BoardSize * BoardSize;

        /// <summary>Число входных каналов: свои / чужие / пусто.</summary>
        public const int Channels = 3;

        /// <summary>Размер входа сети: 81×3 = 243.</summary>
        public const int InputSize = CellCount * Channels;

        /// <summary>Размер выхода сети: 81 (Q-значение на каждую клетку).</summary>
        public const int OutputSize = CellCount;

        /// <summary>Индекс клетки в векторах входа/выхода окна: row-major (y — строка, x — столбец).</summary>
        public static int CellIndex(int x, int y) => y * BoardSize + x;

        /// <summary>
        /// Верхний левый угол окна 9×9, центрированного на клетке (x, y) поля
        /// width×height, с прижатием к границам поля. Для поля 9×9 всегда (0, 0);
        /// для поля меньше окна — тоже (0, 0) (окно выходит за поле).
        /// </summary>
        public static (int OriginX, int OriginY) WindowOrigin(
            int x, int y, int width, int height)
        {
            int ox = Math.Clamp(x - Half, 0, Math.Max(0, width - BoardSize));
            int oy = Math.Clamp(y - Half, 0, Math.Max(0, height - BoardSize));
            return (ox, oy);
        }

        /// <summary>
        /// Индекс клетки поля (x, y) в выходе окна с началом (originX, originY).
        /// </summary>
        public static int WindowCellIndex(int x, int y, int originX, int originY) =>
            (y - originY) * BoardSize + (x - originX);

        /// <summary>
        /// Кодирует окно 9×9 поля Playfield с верхним левым углом (originX, originY).
        /// Клетки вне поля кодируются как «чужие» (стена).
        /// </summary>
        public static double[] EncodeWindow(Playfield field, int originX, int originY)
        {
            if (field == null) throw new ArgumentNullException(nameof(field));

            var result = new double[InputSize];

            for (int iy = 0; iy < BoardSize; iy++)
            {
                for (int ix = 0; ix < BoardSize; ix++)
                {
                    int i = CellIndex(ix, iy);
                    int x = originX + ix;
                    int y = originY + iy;

                    if (x < 0 || x >= field.Width || y < 0 || y >= field.Height)
                    {
                        result[1 * CellCount + i] = 1.0;   // вне поля — стена
                        continue;
                    }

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
        /// Кодирует окно 9×9 абсолютной доски GameBoard с верхним левым углом
        /// (originX, originY) с точки зрения игрока <paramref name="me"/>
        /// (свои — me, чужие — соперник). Клетки вне доски — «чужие» (стена).
        /// </summary>
        public static double[] EncodeWindow(
            GameBoard board, CellState me, int originX, int originY)
        {
            if (board == null) throw new ArgumentNullException(nameof(board));

            var result = new double[InputSize];

            for (int iy = 0; iy < BoardSize; iy++)
            {
                for (int ix = 0; ix < BoardSize; ix++)
                {
                    int i = CellIndex(ix, iy);
                    int x = originX + ix;
                    int y = originY + iy;

                    if (x < 0 || x >= board.Width || y < 0 || y >= board.Height)
                    {
                        result[1 * CellCount + i] = 1.0;   // вне доски — стена
                        continue;
                    }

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

        /// <summary>
        /// Кодирует поле плагина (фишки уже относительные: свои/чужие) во вход Q-сети.
        /// Требуется поле 9×9 (одно окно на всё поле).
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

            return EncodeWindow(field, 0, 0);
        }

        /// <summary>
        /// Кодирует абсолютную доску с точки зрения игрока <paramref name="me"/>
        /// (для кодировщика тренера: свои — me, чужие — соперник).
        /// Требуется доска 9×9 (одно окно на всё поле).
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

            return EncodeWindow(board, me, 0, 0);
        }
    }
}
