using System;
using GomokuGame.Models;

namespace GomokuGame.AI.Plugins
{
    /// <summary>
    /// Клетка универсального поля: фишки закодированы СО СТОРОНЫ ТОГО, КТО ХОДИТ.
    /// Плагин не знает, какие именно фигуры у игроков — только «свои» и «чужие».
    /// </summary>
    public enum PlayfieldCell : byte
    {
        Empty = 0,
        Own = 1,
        Enemy = 2
    }

    /// <summary>
    /// Универсальный вход плагина-сети: игровое поле только для чтения.
    ///
    /// Контракт:
    /// - размеры поля произвольные (Width — столбцы, Height — строки);
    /// - фишки закодированы как свои/чужие относительно ходящего игрока;
    /// - правило — длина победной линии WinLength;
    /// - координаты: X — столбец, Y — строка, отсчёт от нуля.
    ///
    /// Класс неизменяемый: у плагина нет способа испортить исходную доску.
    /// </summary>
    public sealed class Playfield
    {
        // Хранение row-major: индекс = y * Width + x.
        private readonly PlayfieldCell[] _cells;

        /// <summary>Число столбцов (диапазон X: 0..Width-1).</summary>
        public int Width { get; }

        /// <summary>Число строк (диапазон Y: 0..Height-1).</summary>
        public int Height { get; }

        /// <summary>Правило: длина победной линии.</summary>
        public int WinLength { get; }

        private Playfield(int width, int height, int winLength, PlayfieldCell[] cells)
        {
            Width = width;
            Height = height;
            WinLength = winLength;
            _cells = cells;
        }

        /// <summary>
        /// Клетка поля по координатам: X — столбец, Y — строка, отсчёт от нуля.
        /// </summary>
        public PlayfieldCell CellAt(int x, int y)
        {
            if ((uint)x >= (uint)Width || (uint)y >= (uint)Height)
                throw new IndexOutOfRangeException(
                    $"Клетка (X={x}, Y={y}) вне поля {Width}×{Height}.");

            return _cells[y * Width + x];
        }

        /// <summary>
        /// Число свободных клеток (для быстрой проверки «ходить нечем»).
        /// </summary>
        public int EmptyCount
        {
            get
            {
                int count = 0;
                foreach (var cell in _cells)
                    if (cell == PlayfieldCell.Empty) count++;
                return count;
            }
        }

        /// <summary>
        /// Конвертер игровой доски в универсальный вход плагина.
        /// me — кто ходит: его фишки становятся Own, фишки соперника — Enemy.
        /// </summary>
        public static Playfield From(GameBoard board, CellState me)
        {
            if (board == null) throw new ArgumentNullException(nameof(board));
            if (me != CellState.Own && me != CellState.Enemy)
                throw new ArgumentException(
                    "Ходящий игрок должен быть X или O.", nameof(me));

            int width = board.Width;
            int height = board.Height;
            var cells = new PlayfieldCell[width * height];

            for (int y = 0; y < height; y++)
                for (int x = 0; x < width; x++)
                {
                    var state = board[y, x];
                    cells[y * width + x] = state switch
                    {
                        CellState.Empty => PlayfieldCell.Empty,
                        var s when s == me => PlayfieldCell.Own,
                        _ => PlayfieldCell.Enemy
                    };
                }

            return new Playfield(width, height, board.WinLength, cells);
        }

        /// <summary>
        /// Создание поля из произвольного источника: колбэк получает
        /// (x — столбец, y — строку) и возвращает клетку.
        /// </summary>
        public static Playfield Create(
            int width,
            int height,
            int winLength,
            Func<int, int, PlayfieldCell> cellAt)
        {
            if (width < 1) throw new ArgumentOutOfRangeException(nameof(width));
            if (height < 1) throw new ArgumentOutOfRangeException(nameof(height));
            if (winLength < 1) throw new ArgumentOutOfRangeException(nameof(winLength));
            if (cellAt == null) throw new ArgumentNullException(nameof(cellAt));

            var cells = new PlayfieldCell[width * height];
            for (int y = 0; y < height; y++)
                for (int x = 0; x < width; x++)
                    cells[y * width + x] = cellAt(x, y);

            return new Playfield(width, height, winLength, cells);
        }
    }
}
