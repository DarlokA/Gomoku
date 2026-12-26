using System.Text.Json;
using GomokuGame.AI.Training;
using GomokuGame.Trainer;
using static GomokuGame.AI.AiPlayer;

namespace GomokuGame.Tests
{
    /// <summary>
    /// Ключ <c>settings:&lt;путь&gt;</c> CLI-тренера: JSON-настройки обучения
    /// плагина (TrainingPluginSettings) подмешиваются как базовые значения,
    /// а явные аргументы командной строки имеют приоритет.
    /// </summary>
    [TestClass]
    public class TrainerSettingsFileTests
    {
        private static string WriteTempJson(string json)
        {
            string path = Path.Combine(Path.GetTempPath(),
                "gomoku_training_" + Guid.NewGuid().ToString("N") + ".json");
            File.WriteAllText(path, json);
            return path;
        }

        [TestMethod]
        public void SettingsJson_IsBase_CliArgsOverride()
        {
            var settings = new TrainingPluginSettings
            {
                Common =
                {
                    Seed = 7,
                    Chunk = 17,
                    SaveName = "from_json"
                },
                Gradient =
                {
                    LearningRate = 0.01,
                    Discount = 0.95,
                    AttackWeight = 0.3,
                    DefenseWeight = 0.7,
                    Epsilon = 0.25,
                    DecayExplicit = false,
                    DecayTargetFraction = 0.5,
                    Games = 123,
                    ShowDemo = false
                },
                League =
                {
                    Warmup = 11,
                    SnapshotEvery = 13
                }
            };
            string path = WriteTempJson(JsonSerializer.Serialize(settings));
            try
            {
                var args = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                {
                    ["settings"] = path,
                    ["algorithm"] = "standard",   // алгоритм и коррекция — настройки тренера (CLI)
                    ["correction"] = "ONCE",
                    ["plugin"] = "AttackDefenseShaping", // режим обучения задаёт плагин
                    ["games"] = "999"   // явный CLI-аргумент перекрывает JSON
                };

                var parsed = TrainingArgumentsParser.ParseTrainingArguments(args);

                Assert.AreEqual("standard", parsed.Algorithm);
                Assert.AreEqual("AttackDefenseShaping", parsed.Plugin);
                Assert.AreEqual(17, parsed.Chunk);
                Assert.AreEqual(7, parsed.Seed);
                Assert.AreEqual("from_json", parsed.SaveName);
                Assert.AreEqual(9, parsed.Game.BoardWidth);   // поле — у движка, не из JSON
                Assert.AreEqual(9, parsed.Game.BoardHeight);
                Assert.AreEqual(5, parsed.Game.WinLength);

                var g = parsed.Gradient;
                Assert.AreEqual(999, g.Games, "CLI-аргумент имеет приоритет над JSON");
                Assert.AreEqual(0.01, g.LearningRate);
                Assert.AreEqual(0.95, g.Discount);
                Assert.AreEqual(0.3, g.AttackWeight);
                Assert.AreEqual(0.7, g.DefenseWeight);
                Assert.AreEqual(0.25, g.Epsilon);
                Assert.IsFalse(g.DecayExplicit, "DecayExplicit=false → авто-decay по decayTarget");
                Assert.AreEqual(0.5, g.DecayTargetFraction);
                Assert.AreEqual(CorrectionMode.Once, g.Correction);
                Assert.IsFalse(g.ShowDemo);
                Assert.AreEqual(11, g.League.WarmupGames);
                Assert.AreEqual(13, g.League.SnapshotEvery);
            }
            finally
            {
                File.Delete(path);
            }
        }

        [TestMethod]
        public void GeneticSettingsJson_IsApplied()
        {
            var settings = new TrainingPluginSettings
            {
                Genetic =
                {
                    Population = 6,
                    EliteCount = 2,
                    MutationSigma = 0.1,
                    GamesPerPair = 25,
                    Cycles = 4
                }
            };
            string path = WriteTempJson(JsonSerializer.Serialize(settings));
            try
            {
                var parsed = TrainingArgumentsParser.ParseTrainingArguments(
                    new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                    {
                        ["settings"] = path,
                        ["algorithm"] = "genetic"   // алгоритм — настройка тренера (CLI)
                    });

                Assert.AreEqual("genetic", parsed.Algorithm);
                Assert.AreEqual(6, parsed.Genetic.Population);
                Assert.AreEqual(2, parsed.Genetic.EliteCount);
                Assert.AreEqual(0.1, parsed.Genetic.MutationSigma);
                Assert.AreEqual(25, parsed.Genetic.GamesPerPair);
                Assert.AreEqual(4, parsed.Genetic.MaxCycles);
            }
            finally
            {
                File.Delete(path);
            }
        }

        [TestMethod]
        public void MissingSettingsFile_ThrowsFormatException()
        {
            string path = Path.Combine(Path.GetTempPath(),
                "gomoku_missing_" + Guid.NewGuid().ToString("N") + ".json");

            var args = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["settings"] = path
            };

            Assert.ThrowsException<FormatException>(
                () => TrainingArgumentsParser.ParseTrainingArguments(args));
        }

        [TestMethod]
        public void BrokenSettingsJson_ThrowsFormatException()
        {
            string path = WriteTempJson("{ not valid json");
            try
            {
                var args = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                {
                    ["settings"] = path
                };

                Assert.ThrowsException<FormatException>(
                    () => TrainingArgumentsParser.ParseTrainingArguments(args));
            }
            finally
            {
                File.Delete(path);
            }
        }

        [TestMethod]
        public void WinnerMoves_DefaultLearningRate_IsRaised()
        {
            // Плагин H по умолчанию получает LR 0.01 (общий CLI-дефолт 0.001 ему мал).
            var args = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["plugin"] = "WinnerMoves",
                ["algorithm"] = "opponent",
                ["opponent"] = "ThreatBlockBot"
            };

            var parsed = TrainingArgumentsParser.ParseTrainingArguments(args);

            Assert.AreEqual(
                TrainingArgumentsParser.WinnerMovesDefaultLearningRate,
                parsed.Gradient.LearningRate, 1e-12);
            Assert.AreEqual(0.01, parsed.Gradient.LearningRate, 1e-12);
        }

        [TestMethod]
        public void WinnerMoves_ExplicitLearningRate_OverridesDefault()
        {
            var args = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["plugin"] = "WinnerMoves",
                ["algorithm"] = "opponent",
                ["opponent"] = "ThreatBlockBot",
                ["lr"] = "0.05"
            };

            var parsed = TrainingArgumentsParser.ParseTrainingArguments(args);

            Assert.AreEqual(0.05, parsed.Gradient.LearningRate, 1e-12);
        }

        [TestMethod]
        public void OtherPlugin_KeepsCommonDefaultLearningRate()
        {
            var args = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["plugin"] = "TdOutcome",
                ["algorithm"] = "opponent",
                ["opponent"] = "ThreatBlockBot"
            };

            var parsed = TrainingArgumentsParser.ParseTrainingArguments(args);

            Assert.AreEqual(0.001, parsed.Gradient.LearningRate, 1e-12);
        }
    }
}