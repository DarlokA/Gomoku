using GomokuGame.AI.Configuration;
using GomokuGame.AI.Training;
using GomokuGame.Models;
using GomokuGame.Services;
using System.Globalization;
using System.IO;
using System.Text.Json;

using static GomokuGame.AI.AiPlayer;
namespace GomokuGame.Trainer
{
    /// <summary>
    /// Парсер аргументов обучения для команды "train".
    ///
    /// Настройки плагина обучения передаются JSON-файлом по ключу
    /// <c>settings:&lt;путь&gt;</c> (формат <see cref="TrainingPluginSettings"/>):
    /// JSON — база, явные ключи командной строки имеют приоритет.
    /// </summary>
    public static class TrainingArgumentsParser
    {
        /// <summary>
        /// Подмешать JSON-настройки обучения плагина (ключ settings:) как
        /// базовые значения аргументов. Явные аргументы командной строки
        /// перекрывают значения из файла. Битый/отсутствующий файл —
        /// FormatException (ловят RunGuarded в Program).
        /// </summary>
        private static Dictionary<string, string> ApplySettingsFile(Dictionary<string, string> args)
        {
            if (!args.TryGetValue("settings", out var path) || string.IsNullOrWhiteSpace(path))
                return args;

            if (!File.Exists(path))
                throw new FormatException($"Файл настроек обучения не найден: {path}");

            TrainingPluginSettings settings;
            try
            {
                settings = JsonSerializer.Deserialize<TrainingPluginSettings>(
                               File.ReadAllText(path))
                           ?? throw new FormatException("Пустой файл настроек обучения: " + path);
            }
            catch (JsonException ex)
            {
                throw new FormatException(
                    $"Не удалось прочитать настройки обучения ({path}): {ex.Message}");
            }

            var ci = CultureInfo.InvariantCulture;
            var merged = new Dictionary<string, string>(System.StringComparer.OrdinalIgnoreCase);

            void Put(string key, string value) => merged[key] = value;

            // algorithm и correction — настройки тренера (ключи CLI), не плагина.
            // Режим обучения задаёт плагин (ключ plugin:), а не JSON.
            var common = settings.Common;
            var gradient = settings.Gradient;
            var league = settings.League;
            var genetic = settings.Genetic;

            // Общие настройки (все алгоритмы).
            Put("seed", common.Seed.ToString(ci));
            Put("chunk", common.Chunk.ToString(ci));
            if (!string.IsNullOrWhiteSpace(common.Topology))
                Put("topology", common.Topology);
            if (!string.IsNullOrWhiteSpace(common.SaveName))
                Put("save", common.SaveName);

            // Градиентные алгоритмы (standard, bot, league).
            Put("lr", gradient.LearningRate.ToString(ci));
            Put("discount", gradient.Discount.ToString(ci));
            Put("attackweight", gradient.AttackWeight.ToString(ci));
            Put("defenseweight", gradient.DefenseWeight.ToString(ci));
            Put("winnermovevalue", gradient.WinnerMoveValue.ToString(ci));
            Put("epsilon", gradient.Epsilon.ToString(ci));

            // Затухание epsilon: явное decay ИЛИ авто по decayTarget (как в UI).
            if (gradient.DecayExplicit)
                Put("decay", gradient.Decay.ToString(ci));
            else
                Put("decaytarget", gradient.DecayTargetFraction.ToString(ci));

            Put("games", gradient.Games.ToString(ci));
            Put("demo", gradient.ShowDemo ? "1" : "0");

            // Лига (league).
            Put("warmup", league.Warmup.ToString(ci));
            Put("snapshotevery", league.SnapshotEvery.ToString(ci));

            // Генетика (genetic).
            Put("population", genetic.Population.ToString(ci));
            Put("elitecount", genetic.EliteCount.ToString(ci));
            Put("mutationsigma", genetic.MutationSigma.ToString(ci));
            Put("gamesperpair", genetic.GamesPerPair.ToString(ci));
            Put("cycles", genetic.Cycles.ToString(ci));

            // Явные ключи командной строки — поверх JSON.
            foreach (var kv in args)
                merged[kv.Key] = kv.Value;

            return merged;
        }
        /// <summary>
        /// Помогает получить строковое значение из аргументов или возвращает дефолтное.
        /// </summary>
        private static string GetArgString(Dictionary<string, string> a, string key, string def)
            => a.TryGetValue(key, out var s) ? s : def;

        /// <summary>
        /// Помогает получить целочисленное значение из аргументов или возвращает дефолтное.
        /// </summary>
        private static int GetArg(Dictionary<string, string> a, string key, int def)
            => a.TryGetValue(key, out var s) && int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out var v)
                ? v : def;

        /// <summary>
        /// Помогает получить действительное число из аргументов или возвращает дефолтное.
        /// </summary>
        private static double GetArgDouble(Dictionary<string, string> a, string key, double def)
            => a.TryGetValue(key, out var s) && double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var v)
                ? v : def;

        /// <summary>
        /// Парсит режим коррекции весов по строковому значению.
        /// </summary>
        internal static CorrectionMode ParseCorrectionMode(string value)
        {
            return value.ToUpperInvariant() switch
            {
                "FULL" => CorrectionMode.Full,      // полная коррекция после каждого шага
                "ONCE" => CorrectionMode.Once,      // коррекция один раз
                "OFF" => CorrectionMode.Off,        // отключение коррекции
                "ALL" => CorrectionMode.All,        // коррекция всех весов сразу
                _ => CorrectionMode.Full            // по умолчанию FULL
            };
        }

        /// <summary>
        /// Основной метод парсинга аргументов обучения.
        /// Создает объект TrainingArguments с настройками игры, алгоритма и параметров обучения.
        /// </summary>
        /// <param name="args">Словарь с парами ключ-значение из командной строки.</param>
        /// <returns>Объект TrainingArguments с заполненными полями.</returns>
        internal static TrainingArguments ParseTrainingArguments(Dictionary<string, string> args)
        {
            // JSON-настройки плагина (settings:<путь>) — база, явные
            // аргументы командной строки перекрывают значения из файла.
            args = ApplySettingsFile(args);

            // Парсим алгоритм обучения (по умолчанию "standard")
            string algorithm = GetArgString(args, "algorithm", "standard");

            // Парсим топологию сети из аргумента topology
            args.TryGetValue("topology", out var topologyValue);
            NetworkTopology topology = TopologyParser.Parse(topologyValue);

            // Создаем объект TrainingArguments с настройками игры
            var result = new TrainingArguments
            {
                Game = new GameSettings(
                    GetArg(args, "width", GetArg(args, "board", 9)),   // ширина доски (по умолчанию 9; board:N — алиас квадрата)
                    GetArg(args, "height", GetArg(args, "board", 9)),  // высота доски (по умолчанию 9)
                    GetArg(args, "win", 5)),       // длина выигрышной линии (по умолчанию 5)

                Algorithm = algorithm,              // алгоритм обучения
                SaveName = GetArgString(args, "save", "network"),  // имя файла сохранения
                Chunk = GetArg(args, "chunk", 500), // размер чанка для обучения
                ProgressEvery = GetArg(args, "progress", 0), // прогресс внутри чанка (0 — выкл)

                Seed = GetArg(args, "seed", 0),     // seed для случайной инициализации

                Topology = topology,                 // топология нейросети
                TopologyExplicit = args.ContainsKey("topology"), // топология задана явно

                Plugin = GetArgString(args, "plugin", "DiscountedWithShaping") // плагин обучения (имя = режим)
            };

            // В зависимости от алгоритма заполняем соответствующие поля
            if (algorithm.Equals("genetic", StringComparison.OrdinalIgnoreCase))
            {
                result.Genetic = ParseGeneticTrainingArguments(args);
            }
            else
            {
                // Дефолт correction: зависит от алгоритма. Для opponent (против
                // соперника) — Off: форс-коррекция (пропущенная победа / видимая
                // угроза) подменяет таргет режима критичностью движка, что для
                // «чистого» режима по исходу (F) ломает сигнал. Для standard/league
                // — Full (как и было). Явный correction: в командной строке
                // переопределяет дефолт.
                bool isOpponent = algorithm.Equals("opponent", StringComparison.OrdinalIgnoreCase);
                string defaultCorrection = isOpponent ? "Off" : "Full";

                // Плагин H (WinnerMoves) учится по одному примеру на ход победителя — ему нужен
                // шаг побольше общего CLI-дефолта 0.001. Явный ключ lr: всегда перекрывает.
                bool isWinnerMoves = result.Plugin.Equals(
                    "WinnerMoves", StringComparison.OrdinalIgnoreCase);
                double defaultLr = isWinnerMoves
                    ? WinnerMovesDefaultLearningRate
                    : DefaultLearningRate;

                result.Gradient = ParseGradientTrainingArguments(args, defaultCorrection, defaultLr);

                if (isOpponent)
                    result.Opponent = ParseOpponentArguments(args);
            }

            return result;
        }

        /// <summary>
        /// Парсит настройки соперника для алгоритма opponent:
        /// <c>opponent:&lt;Имя плагина&gt;</c>, необязательный
        /// <c>opponentnetwork:&lt;Имя сети&gt;</c> и сторона обучаемой сети
        /// <c>side:X|O</c> (по умолчанию X). Неизвестная сторона —
        /// FormatException (ловит RunGuarded, exit 1).
        /// </summary>
        internal static OpponentArguments ParseOpponentArguments(Dictionary<string, string> args)
        {
            string side = GetArgString(args, "side", "X");
            CellState learnerPlays = side.ToUpperInvariant() switch
            {
                "X" => CellState.Own,
                "O" => CellState.Enemy,
                _ => throw new FormatException(
                    $"Сторона обучаемой сети side: «{side}» — допустимо X или O.")
            };

            string pluginName = GetArgString(args, "opponent", "");
            string networkName = GetArgString(args, "opponentnetwork", "");

            if (!string.IsNullOrWhiteSpace(pluginName)
                && !PluginNetworkStore.TryValidateName(
                    pluginName, out var pluginError, reservedNamesAllowed: true))
            {
                throw new FormatException(
                    $"Имя плагина-соперника «{pluginName}» недопустимо: {pluginError}");
            }

            if (!string.IsNullOrWhiteSpace(networkName)
                && !PluginNetworkStore.TryValidateName(networkName, out var networkError))
            {
                throw new FormatException(
                    $"Имя сети соперника «{networkName}» недопустимо: {networkError}");
            }

            return new OpponentArguments
            {
                PluginName = pluginName,
                NetworkName = networkName,
                LearnerPlays = learnerPlays
            };
        }

        /// <summary>
        /// Парсит аргументы для градиентного обучения (gradient descent).
        /// </summary>
        /// <param name="args">Словарь с параметрами градиентного обучения.</param>
        /// <returns>Объект GradientTrainingArguments.</returns>
        /// <summary>Общий дефолт скорости обучения для градиентных режимов.</summary>
        public const double DefaultLearningRate = 0.001;

        /// <summary>
        /// Дефолт скорости обучения для плагина H (WinnerMoves): цель линейный градиент
        /// 0.5 → WinnerMoveValue на один пример, поэтому шаг больше общего.
        /// </summary>
        public const double WinnerMovesDefaultLearningRate = 0.01;

        internal static GradientTrainingArguments ParseGradientTrainingArguments(
            Dictionary<string, string> args,
            string defaultCorrection = "Full",
            double defaultLearningRate = DefaultLearningRate)
        {
            return new GradientTrainingArguments
            {
                Games = GetArg(args, "games", 10_000),        // общее количество партий
                LearningRate = GetArgDouble(args, "lr", defaultLearningRate), // скорость обучения
                Epsilon = GetArgDouble(args, "epsilon", 0.3), // epsilon для exploration

                DecayExplicit = args.ContainsKey("decay"),     // явное затухание или автоматическое
                Decay = GetArgDouble(args, "decay", 0.9995),  // коэффициент затухания (если explicit)
                DecayTargetFraction = GetArgDouble(
                    args, "decayTarget", 0.85),               // целевая дробь партий для затухания

                ShowDemo = GetArg(args, "demo", 1) == 1,      // показывать демо-партию после каждого чанка

                Correction = ParseCorrectionMode(
                    GetArgString(args, "correction", defaultCorrection)),// режим коррекции весов (FULL/ONCE/OFF/ALL)

                Discount = GetArgDouble(args, "discount", 0.9),       // дисконт награды
                DiscountExplicit = args.ContainsKey("discount"),     // дисконт задан явно
                AttackWeight = GetArgDouble(args, "attackweight", 0.4),   // α
                DefenseWeight = GetArgDouble(args, "defenseweight", 0.6), // β
                WinnerMoveValue = GetArgDouble(args, "winnermovevalue", 1.0), // цель на ходе победителя (плагин H)

                League = new LeagueTrainingSettings(
                    GetArg(args, "warmup", 500),              // количество партий warmup в лиге
                    GetArg(args, "snapshotEvery", 100))       // сохранять чекпоинт каждые N партий
            };
        }

        /// <summary>
        /// Парсит аргументы для генетического обучения (genetic algorithm).
        /// </summary>
        /// <param name="args">Словарь с параметрами генетического обучения.</param>
        /// <returns>Объект GeneticTrainingArguments.</returns>
        internal static GeneticTrainingArguments ParseGeneticTrainingArguments(Dictionary<string, string> args)
        {
            // Размер популяции (по умолчанию — количество ядер процессора)
            int population = GetArg(args, "population", Environment.ProcessorCount);

            return new GeneticTrainingArguments
            {
                Population = population,                    // размер популяции нейросетей
                EliteCount = GetArg(
                    args, "eliteCount", Math.Max(1, population / 2)),  // элита (лучшие особи)

                MutationSigma = GetArgDouble(
                    args, "mutationSigma", 0.05),           // стандартное отклонение для мутаций

                GamesPerPair = GetArg(args, "gamesPerPair", 100),  // партий на сравнение пар особей
                MaxCycles = GetArg(args, "cycles", 0)            // максимальные циклы эволюции (0 = бесконечно)
            };
        }
    }
}
