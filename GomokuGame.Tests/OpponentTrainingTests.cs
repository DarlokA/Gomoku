using GomokuGame.Models;
using GomokuGame.Services;
using GomokuGame.Trainer;

namespace GomokuGame.Tests
{
    /// <summary>
    /// Проверки алгоритма <c>opponent</c> CLI-тренера: разбор настроек
    /// соперника (ключи opponent:, opponentnetwork:, side:) и создание
    /// участника-оппонента из плагина.
    /// </summary>
    [TestClass]
    [DoNotParallelize]
    public class OpponentTrainingTests
    {
        private static Dictionary<string, string> Args(
            params (string Key, string Value)[] pairs)
            => new(pairs.ToDictionary(p => p.Key, p => p.Value, StringComparer.OrdinalIgnoreCase));

        [TestMethod]
        public void Parser_OpponentAlgorithm_ReadsOpponentArguments()
        {
            var parsed = TrainingArgumentsParser.ParseTrainingArguments(
                Args(
                    ("algorithm", "opponent"),
                    ("opponent", "ThreatBlockBot"),
                    ("side", "O")));

            Assert.AreEqual("opponent", parsed.Algorithm);
            Assert.IsNotNull(parsed.Opponent);
            Assert.AreEqual("ThreatBlockBot", parsed.Opponent!.Value.PluginName);
            Assert.AreEqual("", parsed.Opponent.Value.NetworkName,
                "Сеть соперника не задана — плагин-бот работает без сети");
            Assert.AreEqual(CellState.Enemy, parsed.Opponent.Value.LearnerPlays,
                "side:O — обучаемая сеть играет за O");
        }

        [TestMethod]
        public void Parser_OpponentDefaults_SideX_NoNetwork()
        {
            var parsed = TrainingArgumentsParser.ParseTrainingArguments(
                Args(("algorithm", "opponent"), ("opponent", "ThreatBlockBot")));

            Assert.AreEqual(CellState.Own, parsed.Opponent!.Value.LearnerPlays,
                "По умолчанию обучаемая сеть играет за X");
            Assert.AreEqual("", parsed.Opponent.Value.NetworkName);
        }

        [TestMethod]
        public void Parser_OpponentAlgorithm_CorrectionDefaultsToOff()
        {
            var parsed = TrainingArgumentsParser.ParseTrainingArguments(
                Args(("algorithm", "opponent"), ("opponent", "ThreatBlockBot")));

            Assert.AreEqual(GomokuGame.AI.AiPlayer.CorrectionMode.Off, parsed.Gradient.Correction,
                "Против оппонента коррекция по умолчанию OFF (без форс-коррекции)");
        }

        [TestMethod]
        public void Parser_OpponentAlgorithm_ExplicitCorrection_OverridesDefault()
        {
            var parsed = TrainingArgumentsParser.ParseTrainingArguments(
                Args(
                    ("algorithm", "opponent"),
                    ("opponent", "ThreatBlockBot"),
                    ("correction", "Full")));

            Assert.AreEqual(GomokuGame.AI.AiPlayer.CorrectionMode.Full, parsed.Gradient.Correction,
                "Явный correction: переопределяет дефолт для opponent");
        }

        [TestMethod]
        public void Parser_StandardAlgorithm_CorrectionStillDefaultsToFull()
        {
            var standard = TrainingArgumentsParser.ParseTrainingArguments(
                Args(("algorithm", "standard")));
            var league = TrainingArgumentsParser.ParseTrainingArguments(
                Args(("algorithm", "league")));

            Assert.AreEqual(GomokuGame.AI.AiPlayer.CorrectionMode.Full, standard.Gradient.Correction,
                "standard: дефолт коррекции не изменился");
            Assert.AreEqual(GomokuGame.AI.AiPlayer.CorrectionMode.Full, league.Gradient.Correction,
                "league: дефолт коррекции не изменился");
        }

        [TestMethod]
        public void Parser_OpponentNetwork_IsRead()
        {
            var parsed = TrainingArgumentsParser.ParseTrainingArguments(
                Args(
                    ("algorithm", "opponent"),
                    ("opponent", "DiscountedOutcome"),
                    ("opponentnetwork", "net_b")));

            Assert.AreEqual("net_b", parsed.Opponent!.Value.NetworkName);
        }

        [TestMethod]
        public void Parser_OpponentSide_Unknown_ThrowsFormatException()
        {
            Assert.ThrowsException<FormatException>(
                () => TrainingArgumentsParser.ParseTrainingArguments(
                    Args(("algorithm", "opponent"), ("opponent", "Bot"), ("side", "Q"))));
        }

        [TestMethod]
        public void Parser_NonOpponentAlgorithm_HasNoOpponent()
        {
            var parsed = TrainingArgumentsParser.ParseTrainingArguments(
                Args(("algorithm", "standard"), ("opponent", "ThreatBlockBot")));

            Assert.IsNull(parsed.Opponent,
                "Настройки соперника заполняются только для алгоритма opponent");
        }

        [TestMethod]
        public void Parser_OpponentName_RejectsTraversalAndInvalidChars()
        {
            Assert.ThrowsException<FormatException>(
                () => TrainingArgumentsParser.ParseTrainingArguments(
                    Args(("algorithm", "opponent"), ("opponent", "../ThreatBlockBot"))));

            Assert.ThrowsException<FormatException>(
                () => TrainingArgumentsParser.ParseTrainingArguments(
                    Args(
                        ("algorithm", "opponent"),
                        ("opponent", "ThreatBlockBot"),
                        ("opponentnetwork", "net*work"))));
        }

        [TestMethod]
        public void Factory_MissingPluginName_ThrowsFormatException()
        {
            Assert.ThrowsException<FormatException>(
                () => OpponentFactory.Create(new OpponentArguments
                {
                    PluginName = "",
                    NetworkName = "",
                    LearnerPlays = CellState.Own
                }));
        }

        [TestMethod]
        public void Factory_UnknownPlugin_ThrowsFormatException()
        {
            Assert.ThrowsException<FormatException>(
                () => OpponentFactory.Create(new OpponentArguments
                {
                    PluginName = "NoSuchPlugin_" + System.Guid.NewGuid().ToString("N"),
                    NetworkName = "",
                    LearnerPlays = CellState.Own
                }));
        }

        [TestMethod]
        public void Factory_NetworkPlugin_WithUnknownNetwork_ThrowsFormatException()
        {
            var descriptor = PluginLoader.FindPlugin("DiscountedWithShaping");
            if (descriptor == null)
                Assert.Inconclusive("Плагины не выложены в Deploy\\Plugins.");

            // Незаголовок сети либо нет (ветка «нет сетей»), либо имя не из
            // списка — обе ветки дают понятную FormatException.
            Assert.ThrowsException<FormatException>(
                () => OpponentFactory.Create(new OpponentArguments
                {
                    PluginName = "DiscountedWithShaping",
                    NetworkName = "no_such_network_" + System.Guid.NewGuid().ToString("N"),
                    LearnerPlays = CellState.Own
                }));
        }

        [TestMethod]
        public void Factory_BotPlugin_CreatesParticipant()
        {
            var descriptor = PluginLoader.FindPlugin("ThreatBlockBot");
            if (descriptor == null)
                Assert.Inconclusive("Плагины не выложены в Deploy\\Plugins.");

            var participant = OpponentFactory.Create(new OpponentArguments
            {
                PluginName = "ThreatBlockBot",
                NetworkName = "",
                LearnerPlays = CellState.Own
            });

            Assert.IsNotNull(participant);
            Assert.IsInstanceOfType(participant, typeof(GomokuGame.AI.Plugins.GamePluginParticipant));
            Assert.IsFalse(((GomokuGame.AI.Plugins.GamePluginParticipant)participant)
                .Plugin is GomokuGame.AI.Plugins.ITrainingPlugin,
                "Соперник-бот не обучается");
        }
    }
}