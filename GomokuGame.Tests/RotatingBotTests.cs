using Microsoft.VisualStudio.TestTools.UnitTesting;
using GomokuGame.AI;
using GomokuGame.Models;

namespace GomokuGame.Tests
{
    [TestClass]
    public class RotatingBotTests
    {
        [TestMethod]
        public void Bot_CanChooseMove_OnEmptyBoard()
        {
            var ai = AiPlayer.CreateFresh(seed: 42);
            var bot = new RotatingBot(ai, orientation: 0);

            var board = new GameBoard(15, 5);
            var move = bot.ChooseMove(board, CellState.Own);

            Assert.IsNotNull(move, "Бот должен найти ход на пустой доске");
        }

        [TestMethod]
        public void Bot_DifferentOrientations_SameBoard()
        {
            var ai = AiPlayer.CreateFresh(seed: 42);
            var board = new GameBoard(15, 5);

            // Ставим несколько X, чтобы оценки различались
            board[7, 7] = CellState.Own;
            board[7, 8] = CellState.Own;

            var bot0 = new RotatingBot(ai, 0);
            var bot1 = new RotatingBot(ai, 1);

            // Оценка одного и того же хода должна различаться
            double score0 = bot0.EvaluateMove(board, 6, 7, CellState.Own);
            double score1 = bot1.EvaluateMove(board, 6, 7, CellState.Own);

            Assert.AreNotEqual(score0, score1, "Разные ориентации должны давать разные оценки");
        }

        [TestMethod]
        public void Bot_DoesNotAffectNetworkHistory()
        {
            var ai = AiPlayer.CreateFresh(seed: 42);
            var bot = new RotatingBot(ai, 0);
            var board = new GameBoard(15, 5);

            string checksumBefore = ReferenceHash.WeightsChecksum(ai.Network);
            int bufferBefore = ai.CriticalBuffer.BufferSize;

            // Бот делает несколько ходов
            bot.ChooseMove(board, CellState.Own);
            board[7, 7] = CellState.Own;
            bot.ChooseMove(board, CellState.Enemy);

            Assert.AreEqual(checksumBefore, ReferenceHash.WeightsChecksum(ai.Network),
                "Бот не должен менять веса сети");
            Assert.AreEqual(bufferBefore, ai.CriticalBuffer.BufferSize,
                "Бот не должен писать в буфер критичных семплов");
        }

        [TestMethod]
        public void Bot_InvalidOrientation_Throws()
        {
            var ai = AiPlayer.CreateFresh(seed: 42);
            Assert.ThrowsException<System.ArgumentOutOfRangeException>(
                () => new RotatingBot(ai, orientation: 5));
        }
    }
}