namespace GomokuGame.AI.Plugins
{
    /// <summary>
    /// Универсальный выход плагина-сети: координаты целевого хода
    /// на ИСХОДНОМ поле. X — столбец, Y — строка, отсчёт от нуля.
    /// </summary>
    public readonly struct PluginMove
    {
        /// <summary>Столбец (0..Width-1).</summary>
        public int X { get; }

        /// <summary>Строка (0..Height-1).</summary>
        public int Y { get; }

        public PluginMove(int x, int y)
        {
            X = x;
            Y = y;
        }

        public override string ToString() => $"(X={X}, Y={Y})";
    }
}
