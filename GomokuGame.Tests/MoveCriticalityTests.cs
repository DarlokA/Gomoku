using Microsoft.VisualStudio.TestTools.UnitTesting;
using GomokuGame.AI;
using GomokuGame.Models;

namespace GomokuGame.Tests
{
    [TestClass]
    public class MoveCriticalityTests
    {
        // ================================================================
        // IsWinningMove
        // ================================================================

        [TestMethod]
        public void IsWinningMove_FourInRow_OpenEnd_ReturnsTrue()
        {
            var board = new GameBoard(15, 5);
            board[7, 5] = CellState.Own;
            board[7, 6] = CellState.Own;
            board[7, 7] = CellState.Own;
            board[7, 8] = CellState.Own;
            // . X X X X .  — ставим X в (7, 4) или (7, 9)

            Assert.IsTrue(MoveCriticality.IsWinningMove(board, 7, 4, CellState.Own, 5));
            Assert.IsTrue(MoveCriticality.IsWinningMove(board, 7, 9, CellState.Own, 5));
        }

        [TestMethod]
        public void IsWinningMove_FourInRow_BlockedOneSide_ReturnsTrue()
        {
            var board = new GameBoard(15, 5);
            board[7, 4] = CellState.Enemy;
            board[7, 5] = CellState.Own;
            board[7, 6] = CellState.Own;
            board[7, 7] = CellState.Own;
            board[7, 8] = CellState.Own;
            // O X X X X .  — ставим X в (7, 9) — победа

            Assert.IsTrue(MoveCriticality.IsWinningMove(board, 7, 9, CellState.Own, 5));
        }

        [TestMethod]
        public void IsWinningMove_ThreeInRow_ReturnsFalse()
        {
            var board = new GameBoard(15, 5);
            board[7, 5] = CellState.Own;
            board[7, 6] = CellState.Own;
            board[7, 7] = CellState.Own;

            Assert.IsFalse(MoveCriticality.IsWinningMove(board, 7, 8, CellState.Own, 5));
        }

        [TestMethod]
        public void IsWinningMove_OccupiedCell_ReturnsFalse()
        {
            var board = new GameBoard(15, 5);
            board[7, 5] = CellState.Own;

            Assert.IsFalse(MoveCriticality.IsWinningMove(board, 7, 5, CellState.Own, 5));
        }

        // ================================================================
        // CouldWinNow
        // ================================================================

        [TestMethod]
        public void CouldWinNow_FourInRow_ReturnsTrue()
        {
            var board = new GameBoard(15, 5);
            board[7, 5] = CellState.Own;
            board[7, 6] = CellState.Own;
            board[7, 7] = CellState.Own;
            board[7, 8] = CellState.Own;

            Assert.IsTrue(MoveCriticality.CouldWinNow(board, CellState.Own, 5));
        }

        [TestMethod]
        public void CouldWinNow_ThreeInRow_ReturnsFalse()
        {
            var board = new GameBoard(15, 5);
            board[7, 5] = CellState.Own;
            board[7, 6] = CellState.Own;
            board[7, 7] = CellState.Own;

            Assert.IsFalse(MoveCriticality.CouldWinNow(board, CellState.Own, 5));
        }

        // ================================================================
        // MissedWin
        // ================================================================

        [TestMethod]
        public void MissedWin_WinAvailable_ChoseOther_ReturnsTrue()
        {
            var board = new GameBoard(15, 5);
            board[7, 5] = CellState.Own;
            board[7, 6] = CellState.Own;
            board[7, 7] = CellState.Own;
            board[7, 8] = CellState.Own;
            // Победа доступна в (7, 4) или (7, 9). Сеть выбрала (0, 0).

            Assert.IsTrue(MoveCriticality.MissedWin(board, 0, 0, CellState.Own, 5));
        }

        [TestMethod]
        public void MissedWin_WinAvailable_ChoseWinning_ReturnsFalse()
        {
            var board = new GameBoard(15, 5);
            board[7, 5] = CellState.Own;
            board[7, 6] = CellState.Own;
            board[7, 7] = CellState.Own;
            board[7, 8] = CellState.Own;

            Assert.IsFalse(MoveCriticality.MissedWin(board, 7, 9, CellState.Own, 5));
        }

        [TestMethod]
        public void MissedWin_NoWinAvailable_ReturnsFalse()
        {
            var board = new GameBoard(15, 5);
            board[7, 5] = CellState.Own;
            board[7, 6] = CellState.Own;
            board[7, 7] = CellState.Own;

            Assert.IsFalse(MoveCriticality.MissedWin(board, 0, 0, CellState.Own, 5));
        }

        // ================================================================
        // ComputeCriticalityForMove
        // ================================================================

        [TestMethod]
        public void Criticality_WinningMove_ReturnsOne()
        {
            var board = new GameBoard(15, 5);
            board[7, 5] = CellState.Own;
            board[7, 6] = CellState.Own;
            board[7, 7] = CellState.Own;
            board[7, 8] = CellState.Own;

            double c = MoveCriticality.ComputeCriticalityForMove(board, 7, 9, CellState.Own, 5);
            Assert.AreEqual(1.0, c, 1e-6);
        }

        [TestMethod]
        public void Criticality_WinAvailable_ButNotHere_ReturnsZero()
        {
            var board = new GameBoard(15, 5);
            board[7, 5] = CellState.Own;
            board[7, 6] = CellState.Own;
            board[7, 7] = CellState.Own;
            board[7, 8] = CellState.Own;
            // Победа в (7, 4) или (7, 9). Оцениваем (0, 0).

            double c = MoveCriticality.ComputeCriticalityForMove(board, 0, 0, CellState.Own, 5);
            Assert.AreEqual(0.0, c, 1e-6);
        }

        [TestMethod]
        public void Criticality_BlockingMove_L1_Returns09()
        {
            var board = new GameBoard(15, 5);
            // O имеет 4 в ряд: (7, 5)-(7, 8). Блокировка в (7, 4) или (7, 9).
            board[7, 5] = CellState.Enemy;
            board[7, 6] = CellState.Enemy;
            board[7, 7] = CellState.Enemy;
            board[7, 8] = CellState.Enemy;

            double c = MoveCriticality.ComputeCriticalityForMove(board, 7, 9, CellState.Own, 5);
            Assert.AreEqual(0.9, c, 1e-6);
        }

        [TestMethod]
        public void Criticality_IrrelevantCell_ReturnsZero()
        {
            var board = new GameBoard(15, 5);
            board[7, 5] = CellState.Enemy;
            board[7, 6] = CellState.Enemy;
            board[7, 7] = CellState.Enemy;
            board[7, 8] = CellState.Enemy;
            // Блокировка в (7, 4) или (7, 9). Оцениваем (0, 0) — не касается.

            double c = MoveCriticality.ComputeCriticalityForMove(board, 0, 0, CellState.Own, 5);
            Assert.AreEqual(0.0, c, 1e-6);
        }

        [TestMethod]
        public void Criticality_OwnLine50Percent_Returns03()
        {
            var board = new GameBoard(15, 5);
            // X имеет 2 в ряд (ниже порога 3), ставим 3-ю.
            board[7, 5] = CellState.Own;
            board[7, 6] = CellState.Own;

            double c = MoveCriticality.ComputeCriticalityForMove(board, 7, 7, CellState.Own, 5);
            Assert.AreEqual(0.3, c, 1e-6);
        }

        [TestMethod]
        public void Criticality_DeadOpponentLine_Ignored()
        {
            var board = new GameBoard(15, 5);
            // Мёртвая линия O: 4 в ряд, оба конца заблокированы.
            board[7, 4] = CellState.Own;
            board[7, 5] = CellState.Enemy;
            board[7, 6] = CellState.Enemy;
            board[7, 7] = CellState.Enemy;
            board[7, 8] = CellState.Enemy;
            board[7, 9] = CellState.Own;

            // Оцениваем ход X в (0, 0) — не касается мёртвой линии.
            // Мёртвая линия не должна дать criticality 0.9.
            double c = MoveCriticality.ComputeCriticalityForMove(board, 0, 0, CellState.Own, 5);
            Assert.AreEqual(0.0, c, 1e-6);
        }

        [TestMethod]
        public void Criticality_AliveShortLine_NotOverriddenByDeadLongLine()
        {
            var board = new GameBoard(15, 5);
            // Мёртвая линия O: 4 в ряд, оба конца заблокированы.
            board[7, 4] = CellState.Own;
            board[7, 5] = CellState.Enemy;
            board[7, 6] = CellState.Enemy;
            board[7, 7] = CellState.Enemy;
            board[7, 8] = CellState.Enemy;
            board[7, 9] = CellState.Own;

            // Живая линия O: 3 в ряд, оба конца открыты.
            board[10, 5] = CellState.Enemy;
            board[10, 6] = CellState.Enemy;
            board[10, 7] = CellState.Enemy;

            // Оцениваем блокировку живой линии: (10, 4) — закрывает левый конец.
            // Живая линия длиной 3 (L-2 при winLength=5) — критично.
            double c = MoveCriticality.ComputeCriticalityForMove(board, 10, 4, CellState.Own, 5);
            Assert.AreEqual(0.9, c, 1e-6);
        }

        [TestMethod]
        public void ComputeCriticalityForMove_OpponentGapFour_DetectedAsCritical()
        {
            // Соперник O имеет O . O O O (дырка на (7,5)). Раньше FindStrongestOpponentLineInWindow
            // видел это как контигуальную тройку — ниже порога winLength-2=3... на самом деле
            // длина 3 уже проходит порог "L-2" при winLength=5, поэтому для надёжной проверки
            // бага берём паттерн покороче по контигуальному счёту: O . O O (длина по дырке = 3,
            // контигуально справа только 2) — именно такой случай раньше не долетал до критики.
            var board = new GameBoard(15, 5);
            board[7, 4] = CellState.Enemy;
            board[7, 6] = CellState.Enemy;
            board[7, 7] = CellState.Enemy;

            // Ход X в (7,5) — прямо в разрыв, корректный защитный ход.
            double weight = MoveCriticality.ComputeCriticalityForMove(board, 7, 5, CellState.Own, 5);

            Assert.AreEqual(0.9, weight, 0.0001);
        }

        [TestMethod]
        public void ComputeCriticalityForMove_OpponentGapFour_UnrelatedCellStaysZero()
        {
            // та же угроза, но ход в клетку, не относящуюся к этой линии вообще —
            // критичность должна остаться 0, а не ложно сработать от самого наличия gap-угрозы
            var board = new GameBoard(15, 5);
            board[7, 4] = CellState.Enemy;
            board[7, 6] = CellState.Enemy;
            board[7, 7] = CellState.Enemy;

            double weight = MoveCriticality.ComputeCriticalityForMove(board, 0, 0, CellState.Own, 5);

            Assert.AreEqual(0.0, weight, 0.0001);
        }

        [TestMethod]
        public void ComputeCriticalityForMove_OpponentGapFour_BlockingOpenEndAlsoCritical()
        {
            // тот же паттерн, но защита не через дырку, а через блокировку открытого конца справа (7,8) —
            // after.OpenEnds должен уменьшиться точно так же, через gap-версию линии
            var board = new GameBoard(15, 5);
            board[7, 4] = CellState.Enemy;
            board[7, 6] = CellState.Enemy;
            board[7, 7] = CellState.Enemy;

            double weight = MoveCriticality.ComputeCriticalityForMove(board, 7, 8, CellState.Own, 5);

            Assert.AreEqual(0.9, weight, 0.0001);
        }
    }
}
