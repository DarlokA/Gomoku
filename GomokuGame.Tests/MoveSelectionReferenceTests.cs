using System.Collections.Generic;
using GomokuGame.AI;
using GomokuGame.Models;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace GomokuGame.Tests
{
    /// <summary>
    /// Эталон пути выбора хода (характеризационный тест).
    /// Значения зафиксированы ДО рефакторинга в плагинную архитектуру
    /// (2026-12-02): сеть AiPlayer.CreateFresh(42) — топология {324,128,64,1},
    /// Epsilon = 0 (полный детерминизм).
    ///
    /// Это снимок СУЩЕСТВУЮЩЕГО поведения (оценка необученной сети),
    /// а не «правильная игра». Рефакторинг считается прошедшим, пока
    /// эталон воспроизводится и старым путём, и через плагин.
    /// </summary>
    [TestClass]
    public class MoveSelectionReferenceTests
    {
        private const double Tolerance = 1e-12;

        private static AiPlayer CreateRefPlayer()
        {
            var ai = AiPlayer.CreateFresh(42);
            ai.SetDeterministic(); // Epsilon = 0 — полный детерминизм
            return ai;
        }

        private static GameBoard CreateBoard(
            (int r, int c)[] xs,
            (int r, int c)[] os)
        {
            var board = new GameBoard(9, 5);
            foreach (var (r, c) in xs) board[r, c] = CellState.Own;
            foreach (var (r, c) in os) board[r, c] = CellState.Enemy;
            return board;
        }

        [TestMethod]
        public void Ref_P1_Empty_Board_X_To_Move()
        {
            var ai = CreateRefPlayer();
            var board = CreateBoard(new (int, int)[0], new (int, int)[0]);

            var move = ai.ChooseMove(board, CellState.Own);

            Assert.IsNotNull(move);
            Assert.AreEqual(3, move.Value.Row);
            Assert.AreEqual(2, move.Value.Col);

            Assert.IsNotNull(ai.LastBestCandidate);
            Assert.AreEqual(3, ai.LastBestCandidate.Row);
            Assert.AreEqual(2, ai.LastBestCandidate.Col);
            Assert.AreEqual(0.5122096592687275, ai.LastBestCandidate.Value, Tolerance);
            Assert.AreEqual(0.0, ai.LastBestCandidate.Criticality, Tolerance);
            Assert.AreEqual(324, ai.LastBestCandidate.State.Length);

            Assert.IsNull(ai.LastMostCritical);
        }

        [TestMethod]
        public void Ref_P2_OpenThree_X_To_Move()
        {
            var ai = CreateRefPlayer();
            var board = CreateBoard(
                new[] { (4, 4), (4, 5), (4, 6) },   // открытая тройка X
                new[] { (3, 4), (3, 5) });          // двойка O

            var move = ai.ChooseMove(board, CellState.Own);

            Assert.IsNotNull(move);
            Assert.AreEqual(2, move.Value.Row);
            Assert.AreEqual(3, move.Value.Col);

            Assert.IsNotNull(ai.LastBestCandidate);
            Assert.AreEqual(0.5250972482295182, ai.LastBestCandidate.Value, Tolerance);
            Assert.AreEqual(0.0, ai.LastBestCandidate.Criticality, Tolerance);

            // Обучающий семпл: критична клетка конца тройки (своя линия >= 50%).
            Assert.IsNotNull(ai.LastMostCritical);
            Assert.AreEqual(4, ai.LastMostCritical.Row);
            Assert.AreEqual(7, ai.LastMostCritical.Col);
            Assert.AreEqual(0.3, ai.LastMostCritical.Criticality, Tolerance);
        }

        [TestMethod]
        public void Ref_P3_FourWithWin_X_To_Move()
        {
            var ai = CreateRefPlayer();
            var board = CreateBoard(
                new[] { (4, 2), (4, 3), (4, 4), (4, 5) },   // четвёрка X, есть победные клетки
                new[] { (2, 2), (6, 6), (5, 3) });

            var move = ai.ChooseMove(board, CellState.Own);

            Assert.IsNotNull(move);
            Assert.AreEqual(3, move.Value.Row);
            Assert.AreEqual(5, move.Value.Col);

            Assert.IsNotNull(ai.LastBestCandidate);
            Assert.AreEqual(0.5110390443741676, ai.LastBestCandidate.Value, Tolerance);

            // Победная клетка — самый критичный семпл (даже если сеть туда не пошла).
            Assert.IsNotNull(ai.LastMostCritical);
            Assert.AreEqual(4, ai.LastMostCritical.Row);
            Assert.AreEqual(6, ai.LastMostCritical.Col);
            Assert.AreEqual(1.0, ai.LastMostCritical.Criticality, Tolerance);
        }

        [TestMethod]
        public void Ref_P4_SameBoard_O_To_Move()
        {
            var ai = CreateRefPlayer();
            var board = CreateBoard(
                new[] { (4, 4), (4, 5), (4, 6) },
                new[] { (3, 4), (3, 5) });

            var move = ai.ChooseMove(board, CellState.Enemy);

            Assert.IsNotNull(move);
            Assert.AreEqual(3, move.Value.Row);
            Assert.AreEqual(2, move.Value.Col);

            Assert.IsNotNull(ai.LastBestCandidate);
            Assert.AreEqual(0.5201439737477387, ai.LastBestCandidate.Value, Tolerance);

            // Со стороны O тройка X — живая угроза >= win-2: критичность 0.9.
            Assert.IsNotNull(ai.LastMostCritical);
            Assert.AreEqual(4, ai.LastMostCritical.Row);
            Assert.AreEqual(7, ai.LastMostCritical.Col);
            Assert.AreEqual(0.9, ai.LastMostCritical.Criticality, Tolerance);
        }

        [TestMethod]
        public void Ref_P5_RotatingEvaluation_X_To_Move()
        {
            var ai = CreateRefPlayer();
            ai.UseRotatingEvaluation = true; // TTA по 4 ориентациям
            var board = CreateBoard(
                new[] { (4, 4), (4, 5), (4, 6) },
                new[] { (3, 4), (3, 5) });

            var move = ai.ChooseMove(board, CellState.Own);

            Assert.IsNotNull(move);
            Assert.AreEqual(6, move.Value.Row);
            Assert.AreEqual(5, move.Value.Col);

            Assert.IsNotNull(ai.LastBestCandidate);
            Assert.AreEqual(0.5048648752836614, ai.LastBestCandidate.Value, Tolerance);

            Assert.IsNotNull(ai.LastMostCritical);
            Assert.AreEqual(4, ai.LastMostCritical.Row);
            Assert.AreEqual(7, ai.LastMostCritical.Col);
            Assert.AreEqual(0.3, ai.LastMostCritical.Criticality, Tolerance);
        }

        /// <summary>
        /// Самый сильный эталон: полная самопартия 9×9 (win 5) на одинаковых
        /// весах с Epsilon = 0. Последовательность всех ходов зафиксирована.
        /// </summary>
        [TestMethod]
        public void Ref_M1_Full_Selfplay_Match_Sequence()
        {
            var expected = new[]
            {
                "X:3,2", "O:4,2", "X:3,5", "O:3,3", "X:4,3", "O:3,0",
                "X:4,5", "O:2,2", "X:3,4", "O:2,3", "X:4,6", "O:4,1",
                "X:6,5", "O:4,4", "X:3,1", "O:5,4", "X:1,2", "O:5,7",
                "X:5,3", "O:5,1", "X:2,4", "O:5,5", "X:2,0", "O:3,6",
                "X:4,8", "O:1,5", "X:5,8", "O:3,7", "X:2,5", "O:4,0",
                "X:2,8", "O:2,1", "X:3,8", "O:5,2", "X:2,7", "O:1,6",
                "X:4,7", "O:2,6", "X:6,1", "O:8,5", "X:7,5", "O:8,8",
                "X:8,3", "O:7,3", "X:8,2", "O:7,0", "X:7,1", "O:5,6",
                "X:1,7", "O:6,3", "X:7,2", "O:8,4", "X:7,6", "O:6,6"
            };

            var actual = PlaySelfplayMatchSequence(out string result);

            Assert.AreEqual("winner O", result);
            CollectionAssert.AreEqual(expected, actual);
        }

        /// <summary>
        /// Играет самопартию X vs O на одинаковых весах (Epsilon = 0)
        /// и возвращает последовательность ходов в формате "X:row,col".
        /// </summary>
        internal static List<string> PlaySelfplayMatchSequence(out string result)
        {
            var x = CreateRefPlayer();
            var o = CreateRefPlayer();
            var board = new GameBoard(9, 5);
            var current = CellState.Own;

            var sequence = new List<string>();
            result = "draw (full)";

            while (true)
            {
                var ai = current == CellState.Own ? x : o;
                var move = ai.ChooseMove(board, current);
                if (move == null) break;

                var (row, col) = move.Value;
                board[row, col] = current;
                sequence.Add($"{(current == CellState.Own ? "X" : "O")}:{row},{col}");

                var winLine = board.GetWinningLine(row, col, current);
                if (winLine != null)
                {
                    result = $"winner {(current == CellState.Own ? "X" : "O")}";
                    break;
                }

                if (board.IsFull()) break;

                current = current == CellState.Own ? CellState.Enemy : CellState.Own;
            }

            return sequence;
        }
    }
}
