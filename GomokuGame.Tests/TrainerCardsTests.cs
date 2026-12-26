using System.Text.Json;
using GomokuGame.AI.Plugins;
using GomokuGame.Trainer;

namespace GomokuGame.Tests
{
    /// <summary>
    /// Карта запуска обучения (команда <c>cards</c>) и ключ <c>progress:</c>:
    /// внешний агент (LocalTrainAgent) получает буквы режимов A–E, имена
    /// плагинов, сети и плагинов-соперников, а тренер печатает прогресс
    /// текущей сессии внутри чанка.
    ///
    /// Содержимое карты проверяется на фейковых дескрипторах: реальные DLL
    /// плагинов подгружаются из Deploy\Plugins, а путь к ним глобален
    /// (PluginLoader.PluginsDirectory) и в прогоне тестов может быть
    /// переопределён другим тестом.
    /// </summary>
    [TestClass]
    public class TrainerCardsTests
    {
        /// <summary>Режимы обучения в порядке букв A–H.</summary>
        private static readonly (string Letter, string Plugin)[] ExpectedModes =
        {
            ("A", "LineLengthOnly"),
            ("B", "DiscountedOutcome"),
            ("C", "DiscountedWithShaping"),
            ("D", "AttackDefenseShaping"),
            ("E", "LocalTactical"),
            ("F", "OutcomeCorrection"),
            ("G", "TdOutcome"),
            ("H", "OpponentMoves"),
        };

        /// <summary>Плагин обучения с сетями (режим A–E).</summary>
        private sealed class FakeTrainingDescriptor : IGamePluginDescriptor
        {
            public string Name { get; init; } = "";
            public bool HasNetworks => true;
            public bool SupportsTraining => true;
            public string[] Networks { get; init; } = Array.Empty<string>();

            public IReadOnlyList<string> GetAvailableNetworks() => Networks;
            public IGamePlugin CreatePlugin(string? networkName)
                => throw new NotSupportedException("Тестовому дескриптору плагин не нужен.");
            public IPluginSettingsControl? CreateTrainingSettingsControl() => null;
        }

        /// <summary>Правиловый бот: сетей нет, обучения нет.</summary>
        private sealed class FakeBotDescriptor : IGamePluginDescriptor
        {
            public string Name => "ThreatBlockBot";
            public bool HasNetworks => false;
            public bool SupportsTraining => false;

            public IReadOnlyList<string> GetAvailableNetworks() => Array.Empty<string>();
            public IGamePlugin CreatePlugin(string? networkName)
                => throw new NotSupportedException("Тестовому дескриптору плагин не нужен.");
            public IPluginSettingsControl? CreateTrainingSettingsControl() => null;
        }

        private static IReadOnlyList<IGamePluginDescriptor> Fakes()
        {
            var list = ExpectedModes
                .Select(m => (IGamePluginDescriptor)new FakeTrainingDescriptor
                {
                    Name = m.Plugin,
                    Networks = new[] { "default" },
                })
                .ToList();
            list.Add(new FakeBotDescriptor());
            return list;
        }

        [TestMethod]
        public void Build_MapsLettersToPluginNames()
        {
            var cards = TrainerCards.Build(Fakes());

            Assert.AreEqual(8, cards.Modes.Count);
            for (int i = 0; i < ExpectedModes.Length; i++)
            {
                Assert.AreEqual(ExpectedModes[i].Letter, cards.Modes[i].Letter);
                Assert.AreEqual(ExpectedModes[i].Plugin, cards.Modes[i].PluginName);
            }
        }

        [TestMethod]
        public void Build_TrainingModes_FlaggedAsTrainableWithDefaultNetwork()
        {
            var cards = TrainerCards.Build(Fakes());

            foreach (var mode in cards.Modes)
            {
                Assert.IsTrue(mode.CanTrain, $"{mode.Letter} ({mode.PluginName}) должен обучаться");
                Assert.IsTrue(mode.HasNetworks, $"{mode.Letter} ({mode.PluginName}) работает с сетями");
                Assert.IsTrue(mode.DefaultNetworkExists,
                    $"{mode.Letter} ({mode.PluginName}) должен иметь сеть default");
            }
        }

        [TestMethod]
        public void Build_MissingPlugin_KeepsCardWithoutNetworks()
        {
            // Только режим A присутствует: остальные карточки есть, но плагинов нет.
            var cards = TrainerCards.Build(new[]
            {
                (IGamePluginDescriptor)new FakeTrainingDescriptor
                {
                    Name = "LineLengthOnly",
                    Networks = new[] { "default" },
                },
            });

            Assert.AreEqual(8, cards.Modes.Count);
            Assert.AreEqual("LineLengthOnly", cards.Modes[0].PluginName);

            var b = cards.Modes[1];
            Assert.AreEqual("B", b.Letter);
            Assert.AreEqual("DiscountedOutcome", b.PluginName);
            Assert.IsFalse(b.CanTrain, "плагин не найден — обучаться нечем");
            Assert.IsFalse(b.HasNetworks);
            Assert.AreEqual(0, b.Networks.Count);
            Assert.IsFalse(b.DefaultNetworkExists);
        }

        [TestMethod]
        public void Build_Opponents_ContainBotWithoutNetworks()
        {
            var cards = TrainerCards.Build(Fakes());

            var bot = cards.Opponents.FirstOrDefault(o => o.PluginName == "ThreatBlockBot");
            Assert.IsNotNull(bot);
            Assert.IsTrue(bot!.IsBot);
            Assert.IsFalse(bot.HasNetworks);
            Assert.AreEqual(0, bot.Networks.Count);
            Assert.IsNull(bot.DefaultNetwork);

            // Обучаемый плагин тоже доступен как соперник (сеть другого плагина).
            var asOpponent = cards.Opponents.FirstOrDefault(o => o.PluginName == "LineLengthOnly");
            Assert.IsNotNull(asOpponent);
            Assert.IsFalse(asOpponent!.IsBot);
            Assert.AreEqual("default", asOpponent.DefaultNetwork);
        }

        [TestMethod]
        public void Build_OpponentWithoutDefault_UsesFirstAvailableNetwork()
        {
            var cards = TrainerCards.Build(new[]
            {
                (IGamePluginDescriptor)new FakeTrainingDescriptor
                {
                    Name = "LineLengthOnly",
                    Networks = new[] { "zeta", "alpha" },
                },
            });

            var opponent = cards.Opponents.Single(o => o.PluginName == "LineLengthOnly");
            Assert.AreEqual("zeta", opponent.DefaultNetwork);

            var mode = cards.Modes.First(m => m.Letter == "A");
            Assert.IsFalse(mode.DefaultNetworkExists, "сети default нет");
        }

        [TestMethod]
        public void Build_Algorithms_AreStandardOpponentLeagueGenetic()
        {
            var cards = TrainerCards.Build(Fakes());

            CollectionAssert.AreEqual(
                new[] { "standard", "opponent", "league", "genetic" },
                cards.Algorithms.ToList());
        }

        [TestMethod]
        public void ToJson_IsValidJson_WithAllSections()
        {
            var json = TrainerCards.ToJson(TrainerCards.Build(Fakes()));
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;

            Assert.AreEqual(8, root.GetProperty("modes").GetArrayLength());
            Assert.AreEqual(9, root.GetProperty("opponents").GetArrayLength());
            Assert.AreEqual(4, root.GetProperty("algorithms").GetArrayLength());
            Assert.IsTrue(root.TryGetProperty("networks", out _));
            Assert.IsTrue(root.TryGetProperty("networksDirectory", out _));
            Assert.IsTrue(root.TryGetProperty("pluginsDirectory", out _));
            Assert.IsTrue(root.TryGetProperty("trainerPath", out _));

            var modeA = root.GetProperty("modes")[0];
            Assert.AreEqual("A", modeA.GetProperty("letter").GetString());
            Assert.AreEqual("LineLengthOnly", modeA.GetProperty("plugin").GetString());
            Assert.AreEqual("default", modeA.GetProperty("defaultNetwork").GetString());
        }

        [TestMethod]
        public void ParseTrainingArguments_ProgressKey_DefaultZero()
        {
            var args = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["algorithm"] = "standard",
                ["plugin"] = "LineLengthOnly",
            };

            var parsed = TrainingArgumentsParser.ParseTrainingArguments(args);

            Assert.AreEqual(0, parsed.ProgressEvery);
        }

        [TestMethod]
        public void ParseTrainingArguments_ProgressKey_ReadsValue()
        {
            var args = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["algorithm"] = "standard",
                ["plugin"] = "LineLengthOnly",
                ["progress"] = "25",
            };

            var parsed = TrainingArgumentsParser.ParseTrainingArguments(args);

            Assert.AreEqual(25, parsed.ProgressEvery);
        }
    }
}