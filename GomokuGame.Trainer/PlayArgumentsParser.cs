using GomokuGame.Models;
using System;
using System.Collections.Generic;
using System.Globalization;

namespace GomokuGame.Trainer
{
    /// <summary>
    /// Аргументы команды "play": интерактивная серия партий человек/модель против сети.
    /// Ровно одна сторона (<c>x:</c>/<c>o:</c>) — <c>console</c> (ходы приходят по stdin),
    /// вторая — имя сети, <c>random</c> или <c>network</c> (как у match).
    /// </summary>
    internal struct PlayArguments
    {
        public GameSettings Game { get; set; }

        /// <summary>Число партий в сессии (ключ games:, по умолчанию 1).</summary>
        public int Games { get; set; }

        /// <summary>Игрок X: "console" или имя сети/random.</summary>
        public string FileX { get; set; }

        /// <summary>Игрок O: "console" или имя сети/random.</summary>
        public string FileO { get; set; }

        /// <summary>Epsilon сети (ключ epsilon:, по умолчанию 0.0 — детерминированная игра).</summary>
        public double Epsilon { get; set; }
    }

    /// <summary>
    /// Парсер аргументов командной строки для команды "play".
    /// </summary>
    public static class PlayArgumentsParser
    {
        /// <summary>
        /// Разбирает аргументы командной строки для play. Бросает FormatException
        /// при некорректных значениях (RunGuarded → exit 1).
        /// </summary>
        internal static PlayArguments ParsePlayArguments(Dictionary<string, string> args)
        {
            bool hasX = args.TryGetValue("x", out string? x);
            bool hasO = args.TryGetValue("o", out string? o);

            // Сторона console по умолчанию — X; если задана только одна сторона,
            // вторая берётся противоположной по смыслу (console ↔ network).
            string fileX;
            string fileO;
            if (!hasX && !hasO)
            {
                fileX = "console";
                fileO = "network";
            }
            else if (hasX && !hasO)
            {
                fileX = x!;
                fileO = IsConsole(x!) ? "network" : "console";
            }
            else if (!hasX && hasO)
            {
                fileO = o!;
                fileX = IsConsole(o!) ? "network" : "console";
            }
            else
            {
                fileX = x!;
                fileO = o!;
            }

            if (IsConsole(fileX) == IsConsole(fileO))
            {
                throw new FormatException(
                    "play: ровно одна сторона должна быть console " +
                    $"(x:console или o:console), получено: x:{fileX} o:{fileO}.");
            }

            int games = GetArg(args, "games", 1);
            if (games <= 0)
                throw new FormatException($"play: games должен быть > 0 (получено {games}).");

            double epsilon = GetArgDouble(args, "epsilon", 0.0);

            return new PlayArguments
            {
                Game = new GameSettings(
                    GetArg(args, "width", GetArg(args, "board", 9)),
                    GetArg(args, "height", GetArg(args, "board", 9)),
                    GetArg(args, "win", 5)),
                Games = games,
                FileX = fileX,
                FileO = fileO,
                Epsilon = epsilon,
            };
        }

        /// <summary>Игрок — консоль (человек/локальная модель)?</summary>
        internal static bool IsConsole(string file) =>
            file.Equals("console", StringComparison.OrdinalIgnoreCase);

        private static int GetArg(Dictionary<string, string> a, string key, int def) =>
            a.TryGetValue(key, out var s) &&
            int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out var v)
                ? v : def;

        private static double GetArgDouble(Dictionary<string, string> a, string key, double def)
        {
            if (!a.TryGetValue(key, out var s)) return def;
            s = s.Replace(',', '.');
            if (double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var v))
                return v;
            throw new FormatException($"play: некорректное значение {key}:{s}.");
        }
    }
}
