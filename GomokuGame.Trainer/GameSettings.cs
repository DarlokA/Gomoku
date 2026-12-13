namespace GomokuGame.Trainer
{
    /// <summary>
    /// Размер поля (Width — столбцы, Height — строки) и условие победы.
    /// </summary>
    internal readonly struct GameSettings
    {
        public int BoardWidth { get; }
        public int BoardHeight { get; }
        public int WinLength { get; }

        public GameSettings(int boardWidth, int boardHeight, int winLength)
        {
            BoardWidth = boardWidth;
            BoardHeight = boardHeight;
            WinLength = winLength;
        }
    }
}
