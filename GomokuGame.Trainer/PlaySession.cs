using GomokuGame.AI;
using GomokuGame.Models;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;

namespace GomokuGame.Trainer
{
    /// <summary>
    /// Интерактивная серия партий «человек/модель против сети» (команда <c>play</c>).
    /// Сторона <c>console</c> ходит по stdin: строка «строка столбец» (0-based, как на ASCII-доске).
    /// Вывод содержит стабильные маркеры для автономного чтения моделью-агентом:
    /// <c>-- AWAIT_MOVE --</c> (ждёт ход консоли), <c>-- MOVE ... --</c>,
    /// <c>-- GAME_OVER ... --</c>, <c>-- SESSION_END ... --</c> (конец серии, процесс завершается).
    /// </summary>
    internal static class PlaySession
    {
        /// <summary>Точка входа команды play (Console.In/Console.Out).</summary>
        public static void Run(PlayArguments args) => Run(args, Console.In, Console.Out);

        /// <summary>
        /// Основной цикл сессии. input/output внедряются для тестов.
        /// </summary>
        public static void Run(PlayArguments args, TextReader input, TextWriter output)
        {
            bool consoleIsX = PlayArgumentsParser.IsConsole(args.FileX);

            // Сторона console — без сети; вторая сторона грузится как у match.
            AiPlayer? networkX = consoleIsX ? null : LoadNetwork(args.FileX, seed: 1, args.Epsilon);
            AiPlayer? networkO = consoleIsX ? LoadNetwork(args.FileO, seed: 2, args.Epsilon) : null;

            int w = args.Game.BoardWidth;
            int h = args.Game.BoardHeight;
            int winLength = args.Game.WinLength;

            output.WriteLine("=== GomokuGame Trainer / PLAY ===");
            output.WriteLine($"Board: {w}x{h}, win {winLength}");
            output.WriteLine($"Games: {args.Games}");
            output.WriteLine($"X: {(consoleIsX ? "console" : args.FileX)}");
            output.WriteLine($"O: {(consoleIsX ? args.FileO : "console")}");
            output.WriteLine("Format: <row> <col> (0-based), quit — exit.");
            output.Flush();

            int xWins = 0, oWins = 0, draws = 0;

            for (int game = 1; game <= args.Games; game++)
            {
                output.WriteLine($"-- GAME {game}/{args.Games} --");

                var board = new GameBoard(w, h, winLength);
                int moves = 0;
                var current = CellState.Own; // X ходит первым
                PrintBoard(output, board);

                bool aborted = false;

                while (true)
                {
                    int row, col;

                    if ((current == CellState.Own) == consoleIsX)
                    {
                        // Ход консоли: доска уже напечатана, запрашиваем координаты.
                        if (!TryReadConsoleMove(input, output, board, out row, out col))
                        {
                            aborted = true;
                            break;
                        }
                    }
                    else
                    {
                        var ai = current == CellState.Own ? networkX! : networkO!;
                        var move = ai.ChooseMove(board, current);
                        if (move == null) break; // доска полна (сюда не доходим: ничья ловится ниже)

                        (row, col) = move.Value;
                    }

                    board[row, col] = current;
                    moves++;
                    string side = current == CellState.Own ? "X" : "O";
                    output.WriteLine($"-- MOVE {side} {row} {col} --");

                    var winLine = board.GetWinningLine(row, col, current);
                    if (winLine != null)
                    {
                        // Доска с выигрышной линией — последний вывод партии,
                        // затем маркер конца партии (агент читает до него).
                        PrintBoard(output, board, winLine);
                        output.WriteLine($"-- GAME_OVER {side} moves={moves} --");
                        output.Flush();
                        if (side == "X") xWins++; else oWins++;
                        break;
                    }

                    PrintBoard(output, board);

                    if (board.IsFull())
                    {
                        output.WriteLine($"-- GAME_OVER Draw moves={moves} --");
                        output.Flush();
                        draws++;
                        break;
                    }

                    current = current == CellState.Own ? CellState.Enemy : CellState.Own;
                }

                if (aborted) break; // stdin закрыт или quit — завершаем серию
            }

            output.WriteLine($"-- SESSION_END X={xWins} O={oWins} D={draws} --");
            output.Flush();
        }

        /// <summary>
        /// Читает ход консоли до валидного значения. Печатает <c>-- AWAIT_MOVE --</c>
        /// перед каждым запросом; неверный ввод → <c>!!</c>-сообщение и повторный запрос.
        /// Возвращает false при EOF stdin или команде quit/exit (досрочный выход).
        /// </summary>
        private static bool TryReadConsoleMove(
            TextReader input, TextWriter output, GameBoard board, out int row, out int col)
        {
            row = -1;
            col = -1;

            while (true)
            {
                output.WriteLine("-- AWAIT_MOVE --");
                output.Flush();

                string? line = input.ReadLine();
                if (line == null) return false; // stdin закрыт

                line = line.Trim();
                if (line.Length == 0) continue; // пустая строка — повторяем запрос

                if (line.Equals("quit", StringComparison.OrdinalIgnoreCase) ||
                    line.Equals("exit", StringComparison.OrdinalIgnoreCase))
                    return false;

                var parts = line.Split(
                    new[] { ' ', '\t', ',' }, StringSplitOptions.RemoveEmptyEntries);

                if (parts.Length == 2 &&
                    int.TryParse(parts[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out row) &&
                    int.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out col))
                {
                    if (row >= 0 && row < board.Height &&
                        col >= 0 && col < board.Width &&
                        board[row, col] == CellState.Empty)
                        return true;

                    output.WriteLine($"!! Illegal move ({row},{col}): out of range or cell occupied.");
                }
                else
                {
                    output.WriteLine("!! Expected two numbers: <row> <col> (example: 4 4).");
                }
            }
        }

        /// <summary>
        /// Загружает сторону-сеть через <see cref="Program.LoadOrRandom"/>; epsilon
        /// применяется только к настоящим сетям (у random epsilon=1.0 сохраняется).
        /// </summary>
        private static AiPlayer LoadNetwork(string name, int seed, double epsilon)
        {
            var ai = Program.LoadOrRandom(name, seed);
            if (!name.Equals("random", StringComparison.OrdinalIgnoreCase))
                ai.Epsilon = epsilon;
            return ai;
        }

        private static void PrintBoard(
            TextWriter output, GameBoard board, IReadOnlyList<(int Row, int Col)>? winLine = null)
        {
            output.Write(board.ToAsciiString(winLine));
            output.Flush();
        }
    }
}
