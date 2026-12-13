using System;
using System.Collections.Generic;
using System.Globalization;
using GomokuGame.AI;
using GomokuGame.AI.Plugins;
using GomokuGame.Models;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace GomokuGame.Tests
{
    /// <summary>
    /// Эталон обучающих примеров: короткий прогон, в котором точно есть
    /// случайный ход (ε-greedy) и форсированная коррекция.
    ///
    /// Фиксируются ДВЕ последовательности:
    ///  1) что реально сыграли на доске;
    ///  2) на чём обучили сеть (клетка, вес, критичность, флаг подмены).
    ///
    /// При форс-коррекции эти клетки различаются, а случайный ход вообще не
    /// даёт обучающего примера. Значения сняты ДО рефакторинга на e1a826a.
    /// Это главный ориентир для переноса логики обучения внутрь плагина:
    /// после переезда плагин обязан восстановить обе последовательности.
    /// </summary>
    [TestClass]
    public class TrainingSamplesReferenceTests
    {
        private static string Inv(double v) => v.ToString("R", CultureInfo.InvariantCulture);

        /// <summary>Ход в формате эталона: «игрок:строка,столбец» + пометка о случайности.</summary>
        private static string PlayedToken(TranscriptMove move) =>
            $"{(move.Player == CellState.Own ? "X" : "O")}:{move.Y},{move.X}" + (move.IsRandom ? "(rand)" : "");

        /// <summary>Обучающий пример в формате эталона.</summary>
        private static string SampleToken(TranscriptMove move)
        {
            var s = move.Sample!;
            return $"{(move.Player == CellState.Own ? "X" : "O")} played={move.Y},{move.X} cell={s.Y},{s.X} " +
                   $"weight={Inv(s.Weight)} forced={(s.IsForcedCorrection ? 1 : 0)} " +
                   $"crit={Inv(s.Criticality)} isCritical={(s.IsCritical ? 1 : 0)}";
        }

        private static (List<string> Played, List<string> Samples) Record(
            int size, int winLength, int seed, out GameResult result)
        {
            var ai = TrainingPlayerFactory.CreateWithPlugin(seed);
            result = GameSession.PlayOneGame(ai, size, size, winLength);

            var played = new List<string>();
            var samples = new List<string>();

            foreach (var move in result.Transcript!.Moves)
            {
                played.Add(PlayedToken(move));
                if (move.Sample != null) samples.Add(SampleToken(move));
            }

            return (played, samples);
        }

        // ===== Фикстура A: доска 9×9 (основная доска проекта) =====
        // seed 76, сид буфера 76 ^ 0x5EED = 24225, 14 ходов, победа O.

        private static readonly string[] A_Played =
        {
            "X:1,6(rand)", "O:1,5", "X:1,7", "O:1,4", "X:6,5(rand)", "O:7,3(rand)",
            "X:1,8", "O:1,3", "X:3,5", "O:1,2", "X:0,3", "O:0,7", "X:0,5(rand)", "O:1,1"
        };

        private static readonly string[] A_Samples =
        {
            "O played=1,5 cell=1,5 weight=1 forced=0 crit=0 isCritical=0",
            "X played=1,7 cell=1,7 weight=1 forced=0 crit=0 isCritical=0",
            "O played=1,4 cell=1,4 weight=1 forced=0 crit=0 isCritical=0",
            "X played=1,8 cell=1,8 weight=1 forced=0 crit=0.3 isCritical=0",
            "O played=1,3 cell=1,3 weight=1 forced=0 crit=0.3 isCritical=0",
            "X played=3,5 cell=1,2 weight=5 forced=1 crit=0.9 isCritical=1",
            "O played=1,2 cell=1,2 weight=1 forced=0 crit=0.3 isCritical=0",
            "X played=0,3 cell=1,1 weight=5 forced=1 crit=0.9 isCritical=1",
            "O played=0,7 cell=1,1 weight=5 forced=1 crit=1 isCritical=1",
            "O played=1,1 cell=1,1 weight=3 forced=0 crit=1 isCritical=0"
        };

        // ===== Фикстура B: короткая партия с «гонкой» (weight = 8) =====
        // Доска 5×5, win 3, seed 70, сид буфера 24235, 6 ходов, победа O.

        private static readonly string[] B_Played =
        {
            "X:1,4", "O:3,1(rand)", "X:2,4", "O:4,1", "X:1,3", "O:2,1(rand)"
        };

        private static readonly string[] B_Samples =
        {
            "X played=1,4 cell=1,4 weight=1 forced=0 crit=0 isCritical=0",
            "X played=2,4 cell=3,2 weight=8 forced=1 crit=0.9 isCritical=1",
            "O played=4,1 cell=3,4 weight=8 forced=1 crit=0.9 isCritical=1",
            "X played=1,3 cell=0,4 weight=5 forced=1 crit=1 isCritical=1"
        };

        [TestMethod]
        public void Samples_FixtureA_9x9_Played_And_Trained_Sequences()
        {
            var (played, samples) = Record(9, 5, 76, out var result);

            Assert.AreEqual(CellState.Enemy, result.Winner);
            Assert.AreEqual(14, result.Moves);
            Assert.AreEqual(0.049495082036351966, result.AverageLoss, 0.0);

            CollectionAssert.AreEqual(A_Played, played, "Что сыграли на доске");
            CollectionAssert.AreEqual(A_Samples, samples, "На чём обучили сеть");
        }

        [TestMethod]
        public void Samples_FixtureB_RaceMistake_Played_And_Trained_Sequences()
        {
            var (played, samples) = Record(5, 3, 70, out var result);

            Assert.AreEqual(CellState.Enemy, result.Winner);
            Assert.AreEqual(6, result.Moves);
            Assert.AreEqual(0.054993495354857175, result.AverageLoss, 0.0);

            CollectionAssert.AreEqual(B_Played, played, "Что сыграли на доске");
            CollectionAssert.AreEqual(B_Samples, samples, "На чём обучили сеть");
        }

        [TestMethod]
        public void Samples_Random_Moves_Have_No_Training_Sample()
        {
            // Случайный ход есть в записи, но обучающего примера он не даёт.
            var ai = TrainingPlayerFactory.CreateWithPlugin(76);
            var result = GameSession.PlayOneGame(ai, 9, 9, 5);

            var randomMoves = new List<TranscriptMove>();
            foreach (var move in result.Transcript!.Moves)
                if (move.IsRandom) randomMoves.Add(move);

            Assert.AreEqual(4, randomMoves.Count, "Случайных ходов в фикстуре A");

            foreach (var move in randomMoves)
            {
                Assert.IsNull(move.Sample,
                    $"Случайный ход ({move.X},{move.Y}) не должен давать обучающий семпл");
                Assert.AreEqual(0.0, move.PlayedCriticality, 0.0);
                Assert.IsNull(move.MostCritical);
            }

            // Число обучающих примеров = ходов минус случайные.
            int withSample = 0;
            foreach (var move in result.Transcript.Moves)
                if (move.Sample != null) withSample++;

            Assert.AreEqual(result.Transcript.Moves.Count - randomMoves.Count, withSample);
        }

        [TestMethod]
        public void Samples_Forced_Correction_Cell_Is_Not_Recorded_As_Played_Move()
        {
            // Подставленная для обучения клетка записана отдельно и
            // не выдаётся за сыгранный ход.
            var ai = TrainingPlayerFactory.CreateWithPlugin(76);
            var result = GameSession.PlayOneGame(ai, 9, 9, 5);

            int forced = 0;
            foreach (var move in result.Transcript!.Moves)
            {
                if (move.Sample is not { IsForcedCorrection: true }) continue;

                forced++;
                Assert.IsFalse(move.Sample.X == move.X && move.Sample.Y == move.Y,
                    $"Подмена ({move.Sample.X},{move.Sample.Y}) совпала с сыгранным ходом");

                // Подмена — это самая критичная клетка позиции, не сыгранный ход.
                Assert.IsNotNull(move.MostCritical);
                Assert.AreEqual(move.MostCritical.X, move.Sample.X);
                Assert.AreEqual(move.MostCritical.Y, move.Sample.Y);
            }

            Assert.IsTrue(forced > 0, "В фикстуре должна быть хотя бы одна форс-коррекция");
        }
    }
}
