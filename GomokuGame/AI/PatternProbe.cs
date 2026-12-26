using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using GomokuGame.Models;
using System.Linq;

namespace GomokuGame.AI
{
    /// <summary>
    /// Прогоняет фиксированные эталонные паттерны через сеть и логирует выход.
    /// Не обучает. Только forward. Используется в Trainer после каждого чанка.
    /// </summary>
    public static class PatternProbe
    {
        // ===== Описание паттерна =====

        public class Pattern
        {
            public string Name { get; }
            /// <summary>Смещения (dRow, dCol) и цвет фишки относительно центра (7,7).</summary>
            public (int dRow, int dCol, CellState Player)[] Cells { get; }

            public Pattern(string name, params (int, int, CellState)[] cells)
            {
                Name = name;
                Cells = cells;
            }
        }

        // ===== Список 23 паттернов =====

        private static readonly Pattern[] AllPatterns = BuildPatterns();

        private static Pattern[] BuildPatterns()
        {
            var X = CellState.Own;
            var O = CellState.Enemy;

            return new[]
            {
                // --- ЗАЩИТА: чужие линии слева / вверх / по диагоналям ---
                // "OppHorizontalLeftxN" = N чужих фишек СЛЕВА от центра (центр = целевая клетка, справа от линии).
                new Pattern("OppHorizontalLeftx3",
                    (-1, 0, O), (-1, -1, O), (-1, -2, O)),
                new Pattern("OppHorizontalLeftx4",
                    (-1, 0, O), (-1, -1, O), (-1, -2, O), (-1, -3, O)),

                new Pattern("OppVerticalUpx3",
                    (0, -1, O), (-1, -1, O), (-2, -1, O)),
                new Pattern("OppVerticalUpx4",
                    (0, -1, O), (-1, -1, O), (-2, -1, O), (-3, -1, O)),

                new Pattern("OppDiagonal1x3",
                    (-1, 0, O), (-2, -1, O), (-3, -2, O)),
                new Pattern("OppDiagonal1x4",
                    (-1, 0, O), (-2, -1, O), (-3, -2, O), (-4, -3, O)),

                new Pattern("OppDiagonal2x3",
                    (-1, 0, O), (-2, 1, O), (-3, 2, O)),
                new Pattern("OppDiagonal2x4",
                    (-1, 0, O), (-2, 1, O), (-3, 2, O), (-4, 3, O)),

                // --- ЗАЩИТА: чужие линии с ОДНОЙ дыркой (gap) ---
                // Gap1xN — дырка дальше от target (O.OO / OOO.O),
                // Gap2x3 — дырка ближе к target (OO.O).
                new Pattern("OppHorizontalGap1x3",
                    (-1, 0, O), (-1, -2, O), (-1, -3, O)),
                new Pattern("OppHorizontalGap2x3",
                    (-1, 0, O), (-1, -1, O), (-1, -3, O)),
                new Pattern("OppHorizontalGap1x4",
                    (-1, 0, O), (-1, -1, O), (-1, -2, O), (-1, -4, O)),

                new Pattern("OppVerticalGap1x3",
                    (0, -1, O), (-2, -1, O), (-3, -1, O)),
                new Pattern("OppVerticalGap2x3",
                    (0, -1, O), (-1, -1, O), (-3, -1, O)),
                new Pattern("OppVerticalGap1x4",
                    (0, -1, O), (-1, -1, O), (-2, -1, O), (-4, -1, O)),

                new Pattern("OppDiagonal1Gap1x3",
                    (-1, 0, O), (-3, -2, O), (-4, -3, O)),
                new Pattern("OppDiagonal1Gap2x3",
                    (-1, 0, O), (-2, -1, O), (-4, -3, O)),
                new Pattern("OppDiagonal1Gap1x4",
                    (-1, 0, O), (-2, -1, O), (-3, -2, O), (-5, -4, O)),

                new Pattern("OppDiagonal2Gap1x3",
                    (-1, 0, O), (-3, 2, O), (-4, 3, O)),
                new Pattern("OppDiagonal2Gap2x3",
                    (-1, 0, O), (-2, 1, O), (-4, 3, O)),
                new Pattern("OppDiagonal2Gap1x4",
                    (-1, 0, O), (-2, 1, O), (-3, 2, O), (-5, 4, O)),

                // --- АТАКА: свои линии ---
                new Pattern("OwnHorizontalLeftx3",
                    (-1, 0, X), (-1, -1, X), (-1, -2, X)),
                new Pattern("OwnHorizontalLeftx4",
                    (-1, 0, X), (-1, -1, X), (-1, -2, X), (-1, -3, X)),

                new Pattern("OwnVerticalUpx3",
                    (0, -1, X), (-1, -1, X), (-2, -1, X)),
                new Pattern("OwnVerticalUpx4",
                    (0, -1, X), (-1, -1, X), (-2, -1, X), (-3, -1, X)),

                new Pattern("OwnDiagonal1x3",
                    (-1, 0, X), (-2, -1, X), (-3, -2, X)),
                new Pattern("OwnDiagonal1x4",
                    (-1, 0, X), (-2, -1, X), (-3, -2, X), (-4, -3, X)),

                new Pattern("OwnDiagonal2x3",
                    (-1, 0, X), (-2, 1, X), (-3, 2, X)),
                new Pattern("OwnDiagonal2x4",
                    (-1, 0, X), (-2, 1, X), (-3, 2, X), (-4, 3, X)),

                // --- КОНФЛИКТ ---
                // своя 4 по горизонтали + чужая 4 по вертикали
                new Pattern("Conflict_Own4H_Opp4V",
                    (-1, -1, X), (-1, 0, X), (-1, 1, X), (-1, 2, X),   // своя 4 в строке -1
                    (0, 1, O), (-1, 1, O), (-2, 1, O), (-3, 1, O)),    // чужая 4 в столбце 1

                // своя 3 по горизонтали + чужая 4 по вертикали
                new Pattern("Conflict_Own3H_Opp4V",
                    (-1, 0, X), (-1, 1, X), (-1, 2, X),
                    (0, 1, O), (-1, 1, O), (-2, 1, O), (-3, 1, O)),

                // своя 4 по горизонтали + чужая 3 по вертикали
                new Pattern("Conflict_Own4H_Opp3V",
                    (-1, -1, X), (-1, 0, X), (-1, 1, X), (-1, 2, X),
                    (0, 1, O), (-1, 1, O), (-2, 1, O)),

                // "Гонка": своя 3 и чужая 3 на одной строке, между ними одна пустая клетка (центр).
                // X X X . O O O  -> целевая клетка — пробел. Ход X выиграет атаку и проиграет защиту.
                new Pattern("Conflict_RaceSameLine",
                    (0, -3, X), (0, -2, X), (0, -1, X),
                    (0, 1, O), (0, 2, O), (0, 3, O)),

                // --- КОНТРОЛЬ ---
                new Pattern("Empty"),

                new Pattern("SingleOwn",
                    (-1, 0, X)),

                new Pattern("SingleOpp",
                    (-1, 0, O)),
            };
        }

        public static IReadOnlyList<Pattern> Patterns => AllPatterns;

        // ===== Раскладка паттерна на доске =====

        /// <summary>
        /// Строит доску с паттерном вокруг центра (center, center).
        /// Целевая клетка — сам центр. Остальные — пустые.
        /// </summary>
        public static GameBoard BuildBoard(Pattern pattern, int boardWidth, int boardHeight, int winLength)
        {
            var board = new GameBoard(boardWidth, boardHeight, winLength);
            int centerRow = boardHeight / 2;
            int centerCol = boardWidth / 2;

            foreach (var (dr, dc, player) in pattern.Cells)
            {
                int r = centerRow + dr;
                int c = centerCol + dc;
                if (r >= 0 && r < boardHeight && c >= 0 && c < boardWidth)
                    board[r, c] = player;
            }

            return board;
        }

        // ===== Оценка =====

        /// <summary>
        /// Совместима ли сеть с пробой: проба кодирует окно 9×9×4 (GradeMain).
        /// Для сетей с другой кодировкой (например Q-сеть 9×9×3 = 243) проба
        /// не применима — вызывающий код должен её пропускать.
        /// </summary>
        public static bool IsCompatible(AiPlayer ai) =>
            ai.Network.InputSize == StateEncoder.InputSize;

        /// <summary>
        /// Прогон одного паттерна через сеть.
        /// Возвращает выход сети на центральную клетку (me = X).
        /// </summary>
        public static double Evaluate(AiPlayer ai, Pattern pattern, int boardWidth, int boardHeight, int winLength)
        {
            var board = BuildBoard(pattern, boardWidth, boardHeight, winLength);

            // StateEncoder смотрит окно 9×9 вокруг (centerRow, centerCol) — центра доски.
            // me = X, orientation = 0 — фишки фиксированы.
            var input = StateEncoder.Encode(board, boardHeight / 2, boardWidth / 2, CellState.Own, 0);
            var output = ai.Network.Forward(input);
            return output[0];
        }

        // ===== Логирование =====

        /// <summary>
        /// Прогоняет все паттерны и возвращает словарь имя -> выход.
        /// </summary>
        public static Dictionary<string, double> EvaluateAll(AiPlayer ai, int boardWidth, int boardHeight, int winLength)
        {
            var result = new Dictionary<string, double>(AllPatterns.Length);
            foreach (var p in AllPatterns)
                result[p.Name] = Evaluate(ai, p, boardWidth, boardHeight, winLength);
            return result;
        }

        /// <summary>
        /// Печатает все паттерны столбиком в консоль.
        /// </summary>
        public static void LogToConsole(int chunkNumber, long done, Dictionary<string, double> values)
        {
            Console.WriteLine();
            Console.WriteLine($"==== Pattern probe (after chunk {chunkNumber}, done {done:N0}) ====");
            foreach (var p in AllPatterns)
            {
                // Для несовместимых сетей (например, Q-сеть плагина G) проба
                // не считается — словарь пуст, печатаем n/a вместо падения.
                string text = values.TryGetValue(p.Name, out var v)
                    ? v.ToString("F4")
                    : "n/a";
                Console.WriteLine($"{p.Name,-26} - {text}");
            }
            Console.WriteLine("==================================================");
            Console.WriteLine();
        }

        /// <summary>
        /// Открывает/создаёт CSV-файл pattern_log_{network}_{startGames}.csv
        /// и дописывает строку со статистикой чанка + всеми паттернами.
        /// </summary>
        public static void AppendCsv(
            string networkName,
            long startGames,
            long done,
            TrainingStats stats,
            double lastLoss,
            double epsilon,
            double timeSeconds,
            double perPartyMs,
            double avgMoves,
            int criticalBufferSize,
            int criticalSamplesLearned,
            double avgAttemptsToLearn,
            Dictionary<string, double> patternValues)
        {
            string dir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
                "My Games", "GomokuGame", "pattern_logs");
            Directory.CreateDirectory(dir);

            long safeStart = startGames < 0 ? 0 : startGames;

            // Имя сети может содержать подпапку плагина ("LineLengthOnly\default") —
            // в имя файла CSV разделители путей не годятся (получилась бы
            // несуществующая вложенная папка и ошибка записи).
            string safeName = networkName
                .Replace('\\', '_')
                .Replace('/', '_');

            string path = Path.Combine(dir, $"pattern_log_{safeName}_{safeStart}.csv");

            bool isNew = !File.Exists(path);

            var sb = new StringBuilder();

            if (isNew)
            {
                // Заголовок
                sb.Append("Done;X;O;Draw;Loss;Eps;Missed;Time;PerPartyTime;AvgMoves;");
                sb.Append("CriticalBufferSize;CriticalSamplesLearned;AvgAttemptsToLearn");
                foreach (var p in AllPatterns)
                {
                    sb.Append(';');
                    sb.Append(p.Name);
                }
                sb.AppendLine();
            }

            // Строка данных
            var ci = CultureInfo.InvariantCulture;
            sb.Append(done.ToString(ci));
            sb.Append(';').Append(stats.XWins.ToString(ci));
            sb.Append(';').Append(stats.OWins.ToString(ci));
            sb.Append(';').Append(stats.Draws.ToString(ci));
            sb.Append(';').Append(lastLoss.ToString("F4", ci));
            sb.Append(';').Append(epsilon.ToString("F3", ci));
            sb.Append(';').Append(stats.MissedWins.ToString(ci));
            sb.Append(';').Append(timeSeconds.ToString("F1", ci));
            sb.Append(';').Append(perPartyMs.ToString("F1", ci));
            sb.Append(';').Append(avgMoves.ToString("F2", ci));
            sb.Append(';').Append(criticalBufferSize.ToString(ci));
            sb.Append(';').Append(criticalSamplesLearned.ToString(ci));
            sb.Append(';').Append(avgAttemptsToLearn.ToString("F2", ci));

            foreach (var p in AllPatterns)
            {
                sb.Append(';');
                // Несовместимая сеть — проба не считается, ячейка пустая.
                if (patternValues.TryGetValue(p.Name, out var v))
                    sb.Append(v.ToString("F4", ci));
            }
            sb.AppendLine();

            File.AppendAllText(path, sb.ToString());
        }

        // В PatternProbe.cs — путь для генетической CSV
        private static string GetGeneticCsvPath(string saveName)
        {
            string dir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
                "My Games", "GomokuGame", "pattern_logs");
            Directory.CreateDirectory(dir);
            return Path.Combine(dir, $"genetic_log_{saveName}.csv");
        }

        public static void AppendCsv(
                    string saveName,
                    int cycle,
                    double mutationSigma,
                    string trainingMode,
                    long gamesFrom,
                    long gamesTo,
                    double bestScore,
                    double avgScore,
                    double worstScore,
                    double scoreStdDev,
                    int bestWins,
                    int bestDraws,
                    int bestLosses,
                    double lastLoss,
                    double epsilon,
                    int criticalBufferSize,
                    int criticalSamplesLearnedCount,
                    double averageAttemptsToLearn,
                    Dictionary<string, double> patternValues)
        {
            string path = GetGeneticCsvPath(saveName);
            bool writeHeader = !File.Exists(path);

            using var writer = new StreamWriter(path, append: true);
            var ci = CultureInfo.InvariantCulture;

            if (writeHeader)
            {
                var header = new List<string> {
                    "Cycle", "MutationSigma", "TrainingMode", "GamesFrom", "GamesTo",
                    "BestScore", "AvgScore", "WorstScore", "ScoreStdDev",
                    "BestWins", "BestDraws", "BestLosses",
                    "LastLoss", "Epsilon",
                    "CriticalBufferSize", "CriticalSamplesLearnedCount", "AverageAttemptsToLearn" };
                header.AddRange(patternValues.Keys);
                writer.WriteLine(string.Join(";", header));
            }

            var row = new List<string>
            {
                cycle.ToString(ci),
                mutationSigma.ToString("F4", ci),
                trainingMode,
                gamesFrom.ToString(ci),
                gamesTo.ToString(ci),
                bestScore.ToString("F2", ci),
                avgScore.ToString("F2", ci),
                worstScore.ToString("F2", ci),
                scoreStdDev.ToString("F2", ci),
                bestWins.ToString(ci),
                bestDraws.ToString(ci),
                bestLosses.ToString(ci),
                lastLoss.ToString("F6", ci),
                epsilon.ToString("F4", ci),
                criticalBufferSize.ToString(ci),
                criticalSamplesLearnedCount.ToString(ci),
                averageAttemptsToLearn.ToString("F4", ci)
            };
            row.AddRange(patternValues.Values.Select(v => v.ToString("F4", ci)));

            writer.WriteLine(string.Join(";", row));
        }
    }
}