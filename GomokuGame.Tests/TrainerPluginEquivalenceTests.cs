using GomokuGame.AI;
using GomokuGame.AI.Plugins;
using GomokuGame.Models;
using GomokuGame.Plugins.DiscountedWithShaping;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace GomokuGame.Tests
{
    /// <summary>
    /// Проверки «против замороженного» пути с подключённым
    /// DiscountedWithShapingPlugin: обучение идёт только по записи партии.
    ///
    /// Конфигурация подключения повторяет CLI-тренер
    /// (TrainingPluginFactory.AttachTo): плагин берёт сеть и буфер игрока
    /// (сид seed ^ 0x5EED из CreateFresh), гиперпараметры копируются SyncFrom.
    /// </summary>
    [TestClass]
    public class TrainerPluginEquivalenceTests
    {
        private const int Seed = 42;
        private const int OpponentSeed = 7;
        private const int BoardSize = 9;
        private const int WinLength = 5;

        /// <summary>
        /// Игрок того же сида с подключённым обучающим плагином —
        /// копия того, что делает CLI-тренер перед обучением.
        /// </summary>
        private static AiPlayer CreatePluginLearner(out DiscountedWithShapingPlugin plugin)
        {
            var ai = AiPlayer.CreateFresh(Seed);

            plugin = new DiscountedWithShapingPlugin(
                ai.Network,
                criticalBuffer: ai.CriticalBuffer);
            plugin.TrainingSettings.SyncFrom(ai);
            ai.MovePlugin = plugin;

            return ai;
        }

        private static GamePluginParticipant CreateOpponent()
        {
            var frozen = AiPlayer.CreateFresh(OpponentSeed);
            frozen.Epsilon = 0.1;   // как снимок в TrainManyLeague
            return new GamePluginParticipant(new DiscountedWithShapingPlugin(frozen.Network));
        }

        [TestMethod]
        public void PlayOneGameAgainstFixed_PluginPath_Trains_By_Transcript_Only()
        {
            // С плагином движок не кодирует состояния: обучение идёт
            // по нейтральной записи партии, каждый ход learner — семпл
            // с весом 1.0, ходы соперника — без семплов.
            var viaPlugin = CreatePluginLearner(out _);
            var frozen = CreateOpponent();

            var result = GameSession.PlayOneGameAgainstFixed(
                viaPlugin, frozen, CellState.Own, BoardSize, BoardSize, WinLength);

            Assert.IsNotNull(result.Transcript, "Запись партии заполнена");

            int learnerMoves = 0, samples = 0;
            foreach (var move in result.Transcript.Moves)
            {
                if (move.Player == CellState.Own) learnerMoves++;
                if (move.Sample != null) samples++;
            }

            Assert.IsTrue(learnerMoves > 0, "Ходы learner в записи есть");
            Assert.AreEqual(learnerMoves, samples,
                "Каждый ход learner — семпл с весом 1.0, ходы соперника — без семплов");
            Assert.IsTrue(result.AverageLoss > 0, "И сеть реально обучилась (ненулевой loss)");
            Assert.AreEqual(1, viaPlugin.EpisodesTrained,
                "Эпизод обучения засчитан ровно один раз");
        }
    }
}
