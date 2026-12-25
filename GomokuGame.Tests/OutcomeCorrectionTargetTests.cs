using System.Collections.Generic;
using GomokuGame.AI;
using GomokuGame.AI.Training;
using GomokuGame.AI.Training.Targets;
using GomokuGame.Models;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace GomokuGame.Tests
{
    [TestClass]
    public class OutcomeCorrectionTargetTests
    {
        private static TrainingContext Context(
            CellState winner, int lastWinnerIndex, double discount = 0.9,
            int loserTailStart = -1)
        {
            return new TrainingContext(
                winner, lastWinnerIndex, 5, discount, 0.4, 0.6, loserTailStart);
        }

        private static MoveRecord Move(CellState player, double networkValue)
        {
            return new MoveRecord(new[] { 0.0 }, 0, 0, player)
            {
                NetworkValue = networkValue
            };
        }

        [TestMethod]
        public void WinnerMove_DistZero_StepsTowardFullReward()
        {
            // y = 1 (победа, dist 0) → target = y1 + α·(1 − y1).
            var target = new OutcomeCorrectionTarget();
            var move = Move(CellState.Own, 0.3);

            double y = target.Compute(move, 10, Context(CellState.Own, 10));

            Assert.AreEqual(0.3 + OutcomeCorrectionTarget.Alpha * 0.7, y, 1e-12);
        }

        [TestMethod]
        public void WinnerMove_DiscountedByDistance()
        {
            // y = γ^dist = 0.81 → target = y1 + α·(0.81 − y1).
            var target = new OutcomeCorrectionTarget();
            var move = Move(CellState.Own, 0.8);

            double y = target.Compute(move, 8, Context(CellState.Own, 10, 0.9));

            Assert.AreEqual(0.8 + OutcomeCorrectionTarget.Alpha * 0.01, y, 1e-12);
        }

        [TestMethod]
        public void LoserTailMove_StepsTowardZero()
        {
            // Поражение, ход в хвосте (последние два хода проигравшего):
            // y = 0 → target = (1 − α)·y1.
            var target = new OutcomeCorrectionTarget();
            var move = Move(CellState.Enemy, 0.7);

            double y = target.Compute(move, 5, Context(CellState.Own, 10, loserTailStart: 4));

            Assert.AreEqual((1.0 - OutcomeCorrectionTarget.Alpha) * 0.7, y, 1e-12);
        }

        [TestMethod]
        public void LoserNonTailMove_StepsTowardNeutral()
        {
            // Поражение, ход вне хвоста: y = 0.5 (нейтрально).
            var target = new OutcomeCorrectionTarget();
            var move = Move(CellState.Enemy, 0.7);

            double y = target.Compute(move, 3, Context(CellState.Own, 10, loserTailStart: 4));

            Assert.AreEqual(0.7 + OutcomeCorrectionTarget.Alpha * (0.5 - 0.7), y, 1e-12);
        }

        [TestMethod]
        public void Draw_StepsTowardFullReward()
        {
            // Ничья — все ходы правильные: y = 1.
            var target = new OutcomeCorrectionTarget();
            var move = Move(CellState.Own, 0.6);

            double y = target.Compute(move, 5, Context(CellState.Empty, -1));

            Assert.AreEqual(0.6 + OutcomeCorrectionTarget.Alpha * 0.4, y, 1e-12);
        }

        [TestMethod]
        public void NoWinnerIndex_WinnerMove_StepsTowardFullReward()
        {
            // Победитель есть, но индекс победного хода неизвестен (страховка):
            // ход победителя считается правильным с максимальной наградой.
            var target = new OutcomeCorrectionTarget();
            var move = Move(CellState.Own, 0.6);

            double y = target.Compute(move, 5, Context(CellState.Own, -1));

            Assert.AreEqual(0.6 + OutcomeCorrectionTarget.Alpha * 0.4, y, 1e-12);
        }

        [DataTestMethod]
        [DataRow(0.0)]
        [DataRow(0.25)]
        [DataRow(0.5)]
        [DataRow(0.99)]
        public void Correction_StepDependsOnNetworkValue(double y1)
        {
            // target = y1 + α·(y − y1): при α < 1 результат зависит от y1_t
            // (оценка сети подтягивается к исходу на часть коррекции).
            var target = new OutcomeCorrectionTarget();
            var move = Move(CellState.Own, y1);

            // Победа: y = 1 → target = y1 + α·(1 − y1).
            double win = target.Compute(move, 10, Context(CellState.Own, 10));
            Assert.AreEqual(y1 + OutcomeCorrectionTarget.Alpha * (1.0 - y1), win, 1e-12);

            // Поражение, ход в хвосте: y = 0 → target = (1 − α)·y1.
            double lose = target.Compute(move, 10,
                Context(CellState.Enemy, 10, loserTailStart: 9));
            Assert.AreEqual((1.0 - OutcomeCorrectionTarget.Alpha) * y1, lose, 1e-12);
        }

        [TestMethod]
        public void Correction_IsClampedToUnitRange()
        {
            // Даже при выходящей за [0,1] оценке сети результат остаётся в [0,1].
            var target = new OutcomeCorrectionTarget();
            var move = Move(CellState.Own, 1.5);

            double win = target.Compute(move, 10, Context(CellState.Own, 10));
            double lose = target.Compute(move, 10,
                Context(CellState.Enemy, 10, loserTailStart: 9));

            Assert.IsTrue(win <= 1.0 && win >= 0.0);
            Assert.IsTrue(lose <= 1.0 && lose >= 0.0);
        }

        // ───────── Поиск хвоста проигравшего (TrainingTargetCalculator) ─────────

        private static MoveRecord MoveOf(CellState player)
        {
            return new MoveRecord(new[] { 0.0 }, 0, 0, player);
        }

        [TestMethod]
        public void FindLoserTailStart_TwoLastLoserMoves()
        {
            // Победитель Own; ходы проигравшего Enemy на индексах 1, 3, 5.
            // Последние два хода проигравшего — 3 и 5 → хвост начинается с 3.
            var history = new List<MoveRecord>
            {
                MoveOf(CellState.Own),   // 0
                MoveOf(CellState.Enemy), // 1
                MoveOf(CellState.Own),   // 2
                MoveOf(CellState.Enemy), // 3
                MoveOf(CellState.Own),   // 4
                MoveOf(CellState.Enemy), // 5
                MoveOf(CellState.Own),   // 6 — победный ход
            };

            Assert.AreEqual(3,
                TrainingTargetCalculator.FindLoserTailStart(history, CellState.Own));
        }

        [TestMethod]
        public void FindLoserTailStart_SingleLoserMove()
        {
            // У проигравшего один ход — он и есть хвост.
            var history = new List<MoveRecord>
            {
                MoveOf(CellState.Own),
                MoveOf(CellState.Enemy),
                MoveOf(CellState.Own),
            };

            Assert.AreEqual(1,
                TrainingTargetCalculator.FindLoserTailStart(history, CellState.Own));
        }

        [TestMethod]
        public void FindLoserTailStart_Draw_ReturnsMinusOne()
        {
            var history = new List<MoveRecord>
            {
                MoveOf(CellState.Own),
                MoveOf(CellState.Enemy),
            };

            Assert.AreEqual(-1,
                TrainingTargetCalculator.FindLoserTailStart(history, CellState.Empty));
        }

        [TestMethod]
        public void FindLoserTailStart_NoLoserMoves_ReturnsMinusOne()
        {
            var history = new List<MoveRecord>
            {
                MoveOf(CellState.Own),
                MoveOf(CellState.Own),
            };

            Assert.AreEqual(-1,
                TrainingTargetCalculator.FindLoserTailStart(history, CellState.Own));
        }
    }
}
