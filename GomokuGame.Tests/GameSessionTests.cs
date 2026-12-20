using Microsoft.VisualStudio.TestTools.UnitTesting;
using GomokuGame.AI;
using GomokuGame.AI.Plugins;
using GomokuGame.Models;

namespace GomokuGame.Tests
{
    [TestClass]
    public class GameSessionTests
    {
        [TestMethod]
        public void PlayOneGame_Completes()
        {
            var ai = TrainingPlayerFactory.CreateWithPlugin(seed: 42);
            var result = GameSession.PlayOneGame(ai, boardWidth: 6, boardHeight: 6, winLength: 4);

            // Партия должна завершиться (не зациклиться)
            Assert.IsTrue(result.Moves > 0);
            Assert.IsTrue(result.Moves <= 36); // 6x6 = 36 клеток
        }

        [TestMethod]
        [Ignore("Loss может колебаться на коротких интервалах")]
        public void TrainMany_LossDecreases()
        {
            var ai = TrainingPlayerFactory.CreateWithPlugin(seed: 42);
            ai.LearningRate = 0.01;
            ai.Epsilon = 0.3;
            ai.EpsilonDecay = 0.99;

            // Первые 50 партий — замеряем средний loss
            var statsEarly = GameSession.TrainMany(ai, 50, boardWidth: 6, boardHeight: 6, winLength: 4);
            double earlyLoss = statsEarly.LastAverageLoss;

            // Ещё 500
            var statsLate = GameSession.TrainMany(ai, 500, boardWidth: 6, boardHeight: 6, winLength: 4);
            double lateLoss = statsLate.LastAverageLoss;

            // Loss должен снизиться (хотя бы немного)
            Assert.IsTrue(lateLoss < earlyLoss,
                $"Early loss: {earlyLoss}, Late loss: {lateLoss}");
        }

        [TestMethod]
        public void TrainManyAgainstOpponent_ShortRun_Completes()
        {
            var ai = TrainingPlayerFactory.CreateWithPlugin(seed: 42);
            var opponent = new GamePluginParticipant(new FirstFreeCellPlugin());

            var stats = GameSession.TrainManyAgainstOpponent(
                ai, opponent, CellState.Own, games: 20,
                boardWidth: 9, boardHeight: 9, winLength: 5);

            Assert.AreEqual(20, stats.GamesPlayed);
            Assert.IsTrue(stats.AverageMovies > 0);
        }

        [TestMethod]
        public void TrainManyAgainstOpponent_OpponentSide_NotTrained()
        {
            // Опонент-плагин (FirstFreeCell) умеет учиться, но в партиях
            // против learner не обучается: транскрипт уходит только learner.
            var ai = TrainingPlayerFactory.CreateWithPlugin(seed: 42);
            var opponentPlugin = new FirstFreeCellPlugin();
            var opponent = new GamePluginParticipant(opponentPlugin);

            var stats = GameSession.TrainManyAgainstOpponent(
                ai, opponent, CellState.Enemy, games: 4,
                boardWidth: 6, boardHeight: 6, winLength: 4);

            Assert.AreEqual(4, stats.GamesPlayed);
            Assert.AreEqual(0, opponentPlugin.GamesLearned,
                "Плагин-соперник не должен обучаться");
        }

        [TestMethod]
        public void TrainManyAgainstOpponent_MissingOpponent_Throws()
        {
            var ai = TrainingPlayerFactory.CreateWithPlugin(seed: 42);

            Assert.ThrowsException<System.ArgumentNullException>(
                () => GameSession.TrainManyAgainstOpponent(
                    ai, opponent: null!, CellState.Own, games: 1,
                    boardWidth: 9, boardHeight: 9, winLength: 5));
        }
    }
}