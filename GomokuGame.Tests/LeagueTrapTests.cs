using System.Diagnostics;
using GomokuGame.AI;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace GomokuGame.Tests
{
    /// <summary>
    /// Страховки ловушек league-режима (GameSession.TrainManyLeague):
    /// 1) snapshotEvery &lt; 2 раньше давал halfChunk = 0 — прогоны A/B не
    ///    играли ни одной партии и while крутился бесконечно;
    /// 2) warmup &gt;= games означает «прогрев съел все партии этого вызова» —
    ///    метод обязан штатно вернуться чистым self-play (CLI-тренер с
    ///    исправленным чанкованием выдаёт warmup на всю сессию, а не в
    ///    каждый чанк, поэтому лига перестала вырождаться в standard).
    /// </summary>
    [TestClass]
    public class LeagueTrapTests
    {
        private const int BoardSize = 5;
        private const int WinLength = 3;

        [TestMethod]
        [Timeout(60_000)] // регрессия на бесконечный цикл: зависание = провал
        public void TrainManyLeague_SnapshotEvery_Below_Two_Still_Completes()
        {
            var ai = TrainingPlayerFactory.CreateWithPlugin(42);

            var stats = GameSession.TrainManyLeague(
                ai, games: 6, BoardSize, BoardSize, WinLength,
                warmupGames: 0, snapshotEvery: 1);

            Assert.AreEqual(6, stats.GamesPlayed,
                "snapshotEvery=1 обязан играть по партии за X и за O, а не зациклиться");
            Assert.AreEqual(6, stats.XWins + stats.OWins + stats.Draws);
        }

        [TestMethod]
        [Timeout(60_000)]
        public void TrainManyLeague_SnapshotEvery_Zero_Still_Completes()
        {
            var ai = TrainingPlayerFactory.CreateWithPlugin(42);

            var stats = GameSession.TrainManyLeague(
                ai, games: 4, BoardSize, BoardSize, WinLength,
                warmupGames: 0, snapshotEvery: 0);

            Assert.AreEqual(4, stats.GamesPlayed,
                "snapshotEvery=0 не должен останавливать прогресс партий");
        }

        [TestMethod]
        [Timeout(60_000)]
        public void TrainManyLeague_Warmup_Covers_All_Games_Returns_Selfplay()
        {
            var ai = TrainingPlayerFactory.CreateWithPlugin(42);

            // warmup >= games: весь вызов — прогрев self-play, лиги нет,
            // но метод штатно завершается и партии засчитаны.
            var stats = GameSession.TrainManyLeague(
                ai, games: 4, BoardSize, BoardSize, WinLength,
                warmupGames: 10, snapshotEvery: 2);

            Assert.AreEqual(4, stats.GamesPlayed,
                "все партии вызова — warmup, ни одна не потеряна");
            Assert.IsTrue(ai.EpisodesTrained > 0,
                "self-play прогрева действительно обучался");
        }

        [TestMethod]
        [Timeout(60_000)]
        public void TrainManyLeague_Warmup_Plus_League_Equals_Games()
        {
            var ai = TrainingPlayerFactory.CreateWithPlugin(42);

            // Классика: 2 партии прогрева + 6 против снимка = ровно games.
            var stats = GameSession.TrainManyLeague(
                ai, games: 8, BoardSize, BoardSize, WinLength,
                warmupGames: 2, snapshotEvery: 2);

            Assert.AreEqual(8, stats.GamesPlayed,
                "warmup + лига должны закрыть ровно games партий");
            Assert.AreEqual(8, stats.XWins + stats.OWins + stats.Draws);
            Assert.IsTrue(stats.totalMoves > 0, "все партии сыграны реально");
        }
    }
}
