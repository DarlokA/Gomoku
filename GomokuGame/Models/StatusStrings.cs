namespace GomokuGame.Models
{
    public static class StatusStrings
    {
        // Строка при старте/ходе
        public static string Turn(CellState player)
            => $"Ход игрока {(player == CellState.Own ? "X" : "O")}";

        // Победа
        public static string Win(CellState player)
            => $"Победил игрок {(player == CellState.Own ? "X" : "O")}!";

        // Ничья
        public const string Draw = "Ничья!";

        // Все возможные строки — для измерения
        public static IEnumerable<string> All()
        {
            yield return Turn(CellState.Own);
            yield return Turn(CellState.Enemy);
            yield return Win(CellState.Own);
            yield return Win(CellState.Enemy);
            yield return Draw;
        }

        // Строка "Сейчас ходят: X" — вторая строка с Run
        public static string CurrentPlayerLine(CellState player)
            => $"Сейчас ходят: {(player == CellState.Own ? "X" : "O")}";

        public static IEnumerable<string> AllCurrentPlayerLines()
        {
            yield return CurrentPlayerLine(CellState.Own);
            yield return CurrentPlayerLine(CellState.Enemy);
        }
    }
}