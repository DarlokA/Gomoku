using System;
using GomokuGame.AI;
using GomokuGame.AI.Plugins;
using GomokuGame.Models;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace GomokuGame.Tests
{
    /// <summary>
    /// Движок проверяет ход участника сам: ответ участника (в том числе
    /// плагина — чужого кода) применяется к доске только после проверки
    /// «координаты внутри поля и клетка свободна». Нелегальный ход —
    /// InvalidOperationException с диагностикой, без тихой перезаписи
    /// фишки и без IndexOutOfRangeException.
    /// </summary>
    [TestClass]
    public class MoveLegalityValidationTests
    {
        [TestMethod]
        public void Occupied_Cell_Is_Rejected_Without_Overwriting_Stone()
        {
            // X играет (0,0) дважды: второй ход — в занятую клетку.
            var x = new ScriptedParticipant((0, 0), (0, 0));
            var o = new ScriptedParticipant((4, 4), (4, 4));

            var ex = Assert.ThrowsException<InvalidOperationException>(
                () => GameSession.PlayOneGame(x, o, boardWidth: 5, boardHeight: 5, winLength: 3));

            StringAssert.Contains(ex.Message, "нелегальный ход");

            // Камень X остался нетронутым: занятая клетка не перезаписана.
            var board = x.LastBoard!;
            Assert.AreEqual(CellState.Own, board[0, 0]);
            Assert.AreEqual(CellState.Enemy, board[4, 4]);
            Assert.AreEqual(CellState.Empty, board[1, 0]);
        }

        [TestMethod]
        public void Out_Of_Bounds_Move_Throws_InvalidOperationException_Not_IndexOutOfRangeException()
        {
            // (5, 0) на поле 5×5 — за границей массива.
            var x = new ScriptedParticipant((0, 0), (5, 0));
            var o = new ScriptedParticipant((1, 0), (5, 0));

            var ex = Assert.ThrowsException<InvalidOperationException>(
                () => GameSession.PlayOneGame(x, o, boardWidth: 5, boardHeight: 5, winLength: 3));

            StringAssert.Contains(ex.Message, "вне поля");
        }

        [TestMethod]
        public void Illegal_Plugin_Move_Through_AiPlayer_PlayMatch_Throws()
        {
            // Плагин под AiPlayer: движок обязан поймать нелегальный ход
            // и в пути матча (PlayMatch), а не применять его к доске.
            var x = AiPlayer.CreateFresh(42);
            var o = AiPlayer.CreateFresh(43);
            x.Epsilon = 0;
            o.Epsilon = 0;
            x.MovePlugin = new IllegalPlugin(PluginMoveKind.Occupied);
            o.MovePlugin = new IllegalPlugin(PluginMoveKind.Occupied);

            var ex = Assert.ThrowsException<InvalidOperationException>(
                () => GameSession.PlayMatch(x, o, boardWidth: 5, boardHeight: 5, winLength: 3));

            StringAssert.Contains(ex.Message, "нелегальный ход");
        }

        [TestMethod]
        public void EnsureLegalMove_Is_Public_Single_Checkpoint()
        {
            // Публичная точка проверки доступна и вне цикла партии
            // (ею пользуется UI-путь MainViewModel.MakeComputerMove).
            var board = new GameBoard(5, 3);
            board[2, 3] = CellState.Own;

            GameSession.EnsureLegalMove(board, CellState.Enemy, 0, 0);   // пусто — ок
            GameSession.EnsureLegalMove(board, CellState.Enemy, 4, 4);   // пусто — ок

            Assert.ThrowsException<InvalidOperationException>(
                () => GameSession.EnsureLegalMove(board, CellState.Enemy, 2, 3)); // занята
            Assert.ThrowsException<InvalidOperationException>(
                () => GameSession.EnsureLegalMove(board, CellState.Enemy, -1, 0)); // вне поля
            Assert.ThrowsException<InvalidOperationException>(
                () => GameSession.EnsureLegalMove(board, CellState.Enemy, 0, 5)); // вне поля
        }

        /// <summary>
        /// Участник со скриптом из двух ходов: первый применяется, второй
        /// (нелегальный) должен быть отклонён движком. Доска запоминается,
        /// чтобы проверить состояние после исключения.
        /// </summary>
        private sealed class ScriptedParticipant : IGameParticipant
        {
            private readonly (int Row, int Col)[] _moves;
            private int _index;

            public ScriptedParticipant((int Row, int Col) first, (int Row, int Col) second)
            {
                _moves = new[] { first, second };
            }

            /// <summary>Доска, переданная последнему ChooseMove (для проверки).</summary>
            public GameBoard? LastBoard { get; private set; }

            public bool LastMoveWasRandom => false;

            public (int Row, int Col)? ChooseMove(GameBoard board, CellState me)
            {
                LastBoard = board;
                if (_index >= _moves.Length) return null;
                return _moves[_index++];
            }

            public double LearnFromTranscript(GameTranscript game) => 0.0;

            public void ResetForNewGame() => _index = 0;
        }

        /// <summary>Плагин, всегда возвращающий нелегальный ход.</summary>
        private sealed class IllegalPlugin : IMovePlugin
        {
            private readonly PluginMoveKind _kind;

            public IllegalPlugin(PluginMoveKind kind) => _kind = kind;

            public string Name => "Illegal";

            public PluginMove? ChooseMove(Playfield field)
            {
                // X — столбец, Y — строка.
                return _kind switch
                {
                    PluginMoveKind.Occupied => new PluginMove(0, 0),
                    PluginMoveKind.OutOfBounds => new PluginMove(0, field.Height),
                    _ => throw new ArgumentOutOfRangeException()
                };
            }
        }

        private enum PluginMoveKind
        {
            Occupied,
            OutOfBounds
        }
    }
}