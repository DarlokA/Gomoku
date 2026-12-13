using GomokuGame.AI;
using GomokuGame.AI.Plugins;
using GomokuGame.Models;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace GomokuGame.Tests
{
    /// <summary>
    /// Проверки произвольного (неквадратного) размера поля:
    /// GameBoard с Width×Height, кодировщик стены по обеим осям,
    /// партия и запись на не-квадратном поле.
    /// </summary>
    [TestClass]
    public class RectangularBoardTests
    {
        // ===== GameBoard =====

        [TestMethod]
        public void GameBoard_Rectangular_Constructor_Exposes_Dimensions()
        {
            var board = new GameBoard(width: 9, height: 7, winLength: 5);

            Assert.AreEqual(9, board.Width);
            Assert.AreEqual(7, board.Height);
            Assert.AreEqual(5, board.WinLength);

            // Индексация: (row, col) — строка ограничена Height, столбец Width.
            board[6, 8] = CellState.Own;
            Assert.AreEqual(CellState.Own, board[6, 8]);
        }

        [TestMethod]
        public void GameBoard_Rectangular_WinLength_Cannot_Exceed_Min_Dimension()
        {
            // winLength 6 > min(9, 5) = 5 — отклоняется.
            Assert.ThrowsException<System.ArgumentOutOfRangeException>(
                () => new GameBoard(width: 9, height: 5, winLength: 6));
        }

        [TestMethod]
        public void GameBoard_Rectangular_Clone_Preserves_Dimensions()
        {
            var board = new GameBoard(width: 9, height: 7, winLength: 5);
            board[6, 8] = CellState.Enemy;

            var copy = board.Clone();

            Assert.AreEqual(9, copy.Width);
            Assert.AreEqual(7, copy.Height);
            Assert.AreEqual(CellState.Enemy, copy[6, 8]);

            copy[6, 8] = CellState.Empty;
            Assert.AreEqual(CellState.Enemy, board[6, 8], "Clone должен быть независимой копией");
        }

        [TestMethod]
        public void GameBoard_Rectangular_IsFull_And_MoveCount_By_Axes()
        {
            var board = new GameBoard(width: 9, height: 7, winLength: 5);

            for (int r = 0; r < board.Height; r++)
                for (int c = 0; c < board.Width; c++)
                    board[r, c] = (r + c) % 2 == 0 ? CellState.Own : CellState.Enemy;

            Assert.AreEqual(63, board.GetMoveCount());
            Assert.IsTrue(board.IsFull());
        }

        // ===== Кодировщик: стена считается по каждой оси отдельно =====

        [TestMethod]
        public void StateEncoder_Wall_Channel_Follows_Height_And_Width()
        {
            const int half = StateEncoder.Half;      // 4
            const int window = StateEncoder.WindowSize;
            const int channelStride = window * window;

            // Центр (5, 5): смещение dr=+2 даёт строку 7 — за Height=7 доски 9×7,
            // но внутри квадрата 9×9. dc=+1 даёт столбец 6 — внутри обеих досок.
            var rect = new GameBoard(width: 9, height: 7, winLength: 5);
            var square = new GameBoard(width: 9, height: 9, winLength: 5);

            int index(int dr, int dc) => (dr + half) * window + (dc + half);

            double[] rectEncoded = StateEncoder.Encode(rect, 5, 5, CellState.Own);
            double[] squareEncoded = StateEncoder.Encode(square, 5, 5, CellState.Own);

            // dr=+2, dc=0: строка 7 — стена только для невысокой доски.
            Assert.AreEqual(1.0, rectEncoded[3 * channelStride + index(2, 0)],
                "Строка 7 должна быть стеной на доске высотой 7");
            Assert.AreEqual(1.0, squareEncoded[2 * channelStride + index(2, 0)],
                "Строка 7 должна быть пустой клеткой на доске 9×9");

            // dc=+1, dc=0-ось: столбец 6 внутри Width=9 — не стена.
            Assert.AreEqual(1.0, rectEncoded[2 * channelStride + index(0, 1)],
                "Столбец 6 должен быть пустой клеткой на доске шириной 9");
        }

        // ===== Партия и запись =====

        [TestMethod]
        public void PlayOneGame_On_Rectangular_Board_Completes_With_Rect_Transcript()
        {
            var ai = TrainingPlayerFactory.CreateWithPlugin(seed: 11);

            var result = GameSession.PlayOneGame(ai, boardWidth: 9, boardHeight: 7, winLength: 5);

            Assert.IsNotNull(result.Transcript, "Партия должна записываться");
            Assert.AreEqual(9, result.Transcript.Width);
            Assert.AreEqual(7, result.Transcript.Height);
            Assert.IsTrue(result.Transcript.Moves.Count > 0, "Должен быть хотя бы один ход");

            foreach (var move in result.Transcript.Moves)
            {
                Assert.IsTrue(move.X >= 0 && move.X < 9, "Ход вне ширины поля");
                Assert.IsTrue(move.Y >= 0 && move.Y < 7, "Ход вне высоты поля");
            }
        }

        [TestMethod]
        public void Playfield_From_Rectangular_Board_Keeps_Axes()
        {
            var board = new GameBoard(width: 9, height: 7, winLength: 5);
            board[6, 8] = CellState.Own;

            var field = Playfield.From(board, CellState.Own);

            Assert.AreEqual(9, field.Width);
            Assert.AreEqual(7, field.Height);
            Assert.AreEqual(PlayfieldCell.Own, field.CellAt(8, 6));
        }
    }
}
