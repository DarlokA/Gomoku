using System.Collections.Generic;
using GomokuGame.AI;
using GomokuGame.AI.Plugins;
using GomokuGame.Models;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace GomokuGame.Tests
{
    /// <summary>
    /// Проверки нейтральной записи партии (<see cref="GameTranscript"/>),
    /// которую <see cref="GameSession.PlayOneGame"/> ведёт рядом со старой
    /// историей обучения.
    ///
    /// Свойство 1 — запись воспроизводит партию: из начальной позиции и
    /// записанных ходов получается та же конечная доска и тот же исход.
    /// Свойство 2 — запись не меняет поведение (ходы и результаты обучения
    /// совпадают с эталонами до правок: TrainingRunReferenceTests,
    /// TrainingSamplesReferenceTests).
    /// </summary>
    [TestClass]
    public class GameTranscriptTests
    {
        private static GameTranscript Record(int seed, out GameResult result,
            int size = 9, int winLength = 5)
        {
            var ai = TrainingPlayerFactory.CreateWithPlugin(seed);
            result = GameSession.PlayOneGame(ai, size, size, winLength);
            Assert.IsNotNull(result.Transcript, "PlayOneGame обязан вернуть запись партии");
            return result.Transcript;
        }

        // ===== Свойство 1: воспроизводимость =====

        [TestMethod]
        public void Transcript_Replays_Same_Final_Board_And_Result()
        {
            var transcript = Record(seed: 76, out var game);

            var replay = new GameBoard(transcript.Width, transcript.Height, transcript.WinLength);
            foreach (var move in transcript.Moves)
                replay[move.Y, move.X] = move.Player;

            // Та же конечная доска клетка в клетку.
            Assert.IsNotNull(game.FinalBoard);
            Assert.AreEqual(game.FinalBoard.Width, replay.Width);
            Assert.AreEqual(game.FinalBoard.WinLength, replay.WinLength);

            for (int r = 0; r < replay.Height; r++)
                for (int c = 0; c < replay.Width; c++)
                    Assert.AreEqual(game.FinalBoard[r, c], replay[r, c],
                        $"Клетка ({r},{c}) расходится с реальной доской партии");

            // Тот же исход и то же число ходов.
            Assert.AreEqual(game.Winner, transcript.Winner, "Исход в записи");
            Assert.AreEqual(game.Moves, transcript.Moves.Count, "Число ходов в записи");
            Assert.AreEqual(transcript.Moves.Count, replay.GetMoveCount());
        }

        [TestMethod]
        public void Transcript_Every_Recorded_Field_Matches_Replayed_Position()
        {
            // Каждый записанный снимок поля должен совпадать с позицией,
            // собранной только из ПРЕДЫДУЩИХ записанных ходов: запись
            // непротиворечива и полностью воспроизводима с пустой доски.
            var transcript = Record(seed: 42, out _);

            var replay = new GameBoard(transcript.Width, transcript.Height, transcript.WinLength);

            for (int i = 0; i < transcript.Moves.Count; i++)
            {
                var move = transcript.Moves[i];

                for (int y = 0; y < transcript.Height; y++)
                    for (int x = 0; x < transcript.Width; x++)
                    {
                        var expected = move.Field.CellAt(x, y);
                        var actual = replay[y, x] switch
                        {
                            CellState.Empty => PlayfieldCell.Empty,
                            var s when s == move.Player => PlayfieldCell.Own,
                            _ => PlayfieldCell.Enemy
                        };

                        Assert.AreEqual(expected, actual,
                            $"Ход {i}: позиция в записи не совпадает с собранной из ходов");
                    }

                replay[move.Y, move.X] = move.Player;
            }
        }

        [TestMethod]
        public void Transcript_Recorded_Moves_Are_Legal_And_Alternate()
        {
            var transcript = Record(seed: 7, out var game);

            var replay = new GameBoard(transcript.Width, transcript.Height, transcript.WinLength);
            var expected = CellState.Own; // X всегда ходит первым

            for (int i = 0; i < transcript.Moves.Count; i++)
            {
                var move = transcript.Moves[i];

                Assert.AreEqual(expected, move.Player, $"Ход {i}: очередь хода");
                Assert.AreEqual(CellState.Empty, replay[move.Y, move.X],
                    $"Ход {i}: записанная клетка ({move.Y},{move.X}) уже занята");

                replay[move.Y, move.X] = move.Player;
                expected = expected == CellState.Own ? CellState.Enemy : CellState.Own;
            }

            // Последний ход подтверждает исход на восстановленной доске.
            var last = transcript.Moves[^1];
            var winLine = replay.GetWinningLine(last.Y, last.X, last.Player);

            if (game.Winner != CellState.Empty)
            {
                Assert.IsNotNull(winLine, "Последний ход обязан давать победную линию");
                Assert.AreEqual(game.Winner, last.Player);
            }
        }

        [TestMethod]
        public void Transcript_Carries_Board_Rules()
        {
            var transcript = Record(11, out _, 9, 5);

            Assert.AreEqual(9, transcript.Width);
            Assert.AreEqual(9, transcript.Height);
            Assert.AreEqual(5, transcript.WinLength);
        }

        // ===== Свойство 2: запись — только наблюдение =====

        [TestMethod]
        public void Transcript_Random_Move_Is_Recorded_But_Has_No_Sample()
        {
            var transcript = Record(seed: 76, out var game);

            int random = 0, withSample = 0;
            foreach (var move in transcript.Moves)
            {
                if (move.IsRandom)
                {
                    random++;
                    Assert.IsNull(move.Sample, "Случайный ход не даёт обучающего примера");
                }
                else if (move.Sample != null)
                {
                    withSample++;
                }
            }

            Assert.IsTrue(random > 0, "Фикстура должна содержать случайный ход");
            Assert.AreEqual(transcript.Moves.Count - random, withSample);
            Assert.AreEqual(game.Moves, transcript.Moves.Count);
        }

        [TestMethod]
        public void Transcript_Substituted_Training_Cell_Is_Not_A_Played_Move()
        {
            var transcript = Record(70, out _, 5, 3);

            int forced = 0;
            foreach (var move in transcript.Moves)
            {
                if (move.Sample is not { IsForcedCorrection: true }) continue;

                forced++;

                // Подменённая клетка отличается от сыгранной.
                Assert.IsFalse(move.Sample.X == move.X && move.Sample.Y == move.Y,
                    "Форс-коррекция записана как сыгранный ход");

                // Восстановленная только по сыгранным ходам доска не знает
                // про подменённую клетку — она не попала в партию.
                var replay = new GameBoard(transcript.Width, transcript.Height, transcript.WinLength);
                for (int i = 0; i < transcript.Moves.Count; i++)
                {
                    var previous = transcript.Moves[i];
                    if (previous.Player == move.Player && previous.X == move.X &&
                        previous.Y == move.Y)
                        break;

                    replay[previous.Y, previous.X] = previous.Player;
                }

                Assert.AreEqual(CellState.Empty, replay[move.Sample.Y, move.Sample.X],
                    "Подставленная обучающая клетка оказалась на игровой доске");
            }

            Assert.IsTrue(forced > 0, "Фикстура должна содержать форсированную коррекцию");
        }

        [TestMethod]
        public void Transcript_Does_Not_Change_Game_Outcome()
        {
            // Поведение не изменилось: на фикстуре A ходы, исход и loss
            // совпадают со значениями, снятыми ДО появления записи партии.
            var ai = TrainingPlayerFactory.CreateWithPlugin(76);
            var result = GameSession.PlayOneGame(ai, 9, 9, 5);

            Assert.AreEqual(CellState.Enemy, result.Winner);
            Assert.AreEqual(14, result.Moves);
            Assert.AreEqual(0.049495082036351966, result.AverageLoss, 0.0);
            Assert.AreEqual("4aff7a6ca5b0be7d", ReferenceHash.WeightsChecksum(ai.Network));
            Assert.AreEqual(3, ai.CriticalBuffer.BufferSize);
        }
    }
}
