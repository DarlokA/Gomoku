using GomokuGame.AI;
using GomokuGame.AI.Plugins;
using GomokuGame.Models;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace GomokuGame.Tests
{
    /// <summary>
    /// Перевод CLI-тренера на плагин: пути «против замороженного» (league)
    /// и «против бота» с подключённым GradeMainNetworkPlugin обязаны
    /// воспроизводить прямой путь бит-в-бит — те же веса, loss, epsilon,
    /// номера эпизодов и содержимое буфера критичных семплов.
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
        private static AiPlayer CreatePluginLearner(out GradeMainNetworkPlugin plugin)
        {
            var ai = AiPlayer.CreateFresh(Seed);

            plugin = new GradeMainNetworkPlugin(
                ai.Network,
                criticalBuffer: ai.CriticalBuffer);
            plugin.TrainingSettings.SyncFrom(ai);
            ai.MovePlugin = plugin;

            return ai;
        }

        private static AiPlayer CreateOpponent()
        {
            var frozen = AiPlayer.CreateFresh(OpponentSeed);
            frozen.Epsilon = 0.1;   // как снимок в TrainManyLeague
            return frozen;
        }

        private static void AssertPlayersMatch(
            AiPlayer direct, AiPlayer viaPlugin, string ctx)
        {
            Assert.AreEqual(
                ReferenceHash.WeightsChecksum(direct.Network),
                ReferenceHash.WeightsChecksum(viaPlugin.Network),
                $"{ctx}: контрольная сумма весов и смещений");
            Assert.AreEqual(direct.Epsilon, viaPlugin.Epsilon, 0.0,
                $"{ctx}: epsilon");
            Assert.AreEqual(direct.EpisodesTrained, viaPlugin.EpisodesTrained,
                $"{ctx}: номер эпизода");
            Assert.AreEqual(direct.LastAverageLoss, viaPlugin.LastAverageLoss, 0.0,
                $"{ctx}: средний loss");
            Assert.AreEqual(direct.CriticalBuffer.BufferSize,
                viaPlugin.CriticalBuffer.BufferSize,
                $"{ctx}: размер буфера критичных семплов");
            Assert.AreEqual(direct.CriticalBuffer.LearnedSamplesCount,
                viaPlugin.CriticalBuffer.LearnedSamplesCount,
                $"{ctx}: выученных семплов буфера");
        }

        private static void AssertStatsMatch(
            TrainingStats a, TrainingStats b, string ctx)
        {
            Assert.AreEqual(a.GamesPlayed, b.GamesPlayed, $"{ctx}: партий");
            Assert.AreEqual(a.XWins, b.XWins, $"{ctx}: побед X");
            Assert.AreEqual(a.OWins, b.OWins, $"{ctx}: побед O");
            Assert.AreEqual(a.Draws, b.Draws, $"{ctx}: ничьих");
            Assert.AreEqual(a.totalMoves, b.totalMoves, $"{ctx}: ходов");
            Assert.AreEqual(a.LastAverageLoss, b.LastAverageLoss, 0.0,
                $"{ctx}: loss последней партии");
        }

        [TestMethod]
        public void PlayOneGameAgainstFixed_PluginPath_Matches_DirectPath_Bitwise()
        {
            var direct = AiPlayer.CreateFresh(Seed);
            var viaPlugin = CreatePluginLearner(out _);

            var frozenA = CreateOpponent();
            var frozenB = CreateOpponent();

            // Несколько партий подряд, learner поочерёдно за X и за O —
            // как прогоны A/B в TrainManyLeague.
            for (int g = 0; g < 4; g++)
            {
                CellState learnerPlays = g % 2 == 0 ? CellState.X : CellState.O;

                var ra = GameSession.PlayOneGameAgainstFixed(
                    direct, frozenA, learnerPlays, BoardSize, WinLength);
                var rb = GameSession.PlayOneGameAgainstFixed(
                    viaPlugin, frozenB, learnerPlays, BoardSize, WinLength);

                string ctx = $"Партия {g} (learner за {learnerPlays})";
                Assert.AreEqual(ra.Winner, rb.Winner, $"{ctx}: победитель");
                Assert.AreEqual(ra.Moves, rb.Moves, $"{ctx}: число ходов");
                Assert.AreEqual(ra.AverageLoss, rb.AverageLoss, 0.0,
                    $"{ctx}: loss партии");
                AssertPlayersMatch(direct, viaPlugin, ctx);
            }
        }

        [TestMethod]
        public void TrainManyLeague_PluginPath_Matches_DirectPath_Bitwise()
        {
            var direct = AiPlayer.CreateFresh(Seed);
            var viaPlugin = CreatePluginLearner(out _);

            // Короткий прогон: warmup self-play + циклы «за X / за O» против снимка.
            var sa = GameSession.TrainManyLeague(
                direct, games: 10, BoardSize, WinLength,
                warmupGames: 4, snapshotEvery: 2);
            var sb = GameSession.TrainManyLeague(
                viaPlugin, games: 10, BoardSize, WinLength,
                warmupGames: 4, snapshotEvery: 2);

            AssertStatsMatch(sa, sb, "League");
            AssertPlayersMatch(direct, viaPlugin, "League");
        }

        [TestMethod]
        public void TrainManyAgainstBot_PluginPath_Matches_DirectPath_Bitwise()
        {
            var direct = AiPlayer.CreateFresh(Seed);
            var viaPlugin = CreatePluginLearner(out _);

            var sa = GameSession.TrainManyAgainstBot(
                direct, games: 4, BoardSize, WinLength, chunkSize: 2);
            var sb = GameSession.TrainManyAgainstBot(
                viaPlugin, games: 4, BoardSize, WinLength, chunkSize: 2);

            AssertStatsMatch(sa, sb, "Bot");
            AssertPlayersMatch(direct, viaPlugin, "Bot");
        }

        [TestMethod]
        public void PlayOneGameAgainstFixed_PluginPath_Does_Not_Encode_States()
        {
            // Как и PlayOneGame: с плагином движок не заполняет старую
            // историю MoveRecord — обучение идёт по нейтральной записии партии.
            var viaPlugin = CreatePluginLearner(out _);
            var frozen = CreateOpponent();

            var result = GameSession.PlayOneGameAgainstFixed(
                viaPlugin, frozen, CellState.X, BoardSize, WinLength);

            Assert.AreEqual(0, viaPlugin.HistoryCount,
                "В plugin-пути движок не должен заполнять старую историю MoveRecord");

            Assert.IsNotNull(result.Transcript, "Запись партии заполнена");

            int learnerMoves = 0, samples = 0;
            foreach (var move in result.Transcript.Moves)
            {
                if (move.Player == CellState.X) learnerMoves++;
                if (move.Sample != null) samples++;
            }

            Assert.IsTrue(learnerMoves > 0, "Ходы learner в записи есть");
            Assert.AreEqual(learnerMoves, samples,
                "Каждый ход learner — семпл с весом 1.0, ходы соперника — без семплов");
            Assert.IsTrue(result.AverageLoss > 0, "И сеть реально обучилась (ненулевой loss)");
        }

        [TestMethod]
        public void PlayOneGameAgainstFixed_DirectPath_Still_Uses_Legacy_History()
        {
            // Без плагина прежний путь сохраняется: обучение по истории MoveRecord.
            var direct = AiPlayer.CreateFresh(Seed);
            var frozen = CreateOpponent();

            GameSession.PlayOneGameAgainstFixed(
                direct, frozen, CellState.X, BoardSize, WinLength);

            // После LearnFromGame история очищается, но EpisodesTrained вырос —
            // значит цикл прошёл по старому пути с историей.
            Assert.AreEqual(1, direct.EpisodesTrained);
        }
    }
}
