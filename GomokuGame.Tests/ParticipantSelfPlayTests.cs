using System.Linq;
using GomokuGame.AI;
using GomokuGame.AI.Plugins;
using GomokuGame.Models;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace GomokuGame.Tests
{
    /// <summary>
    /// Сквозная проверка минимальной границы участника: два адаптера
    /// <see cref="FirstFreeCellPlugin"/> проводят партию через
    /// <see cref="GameSession.PlayOneGame(IGameParticipant, IGameParticipant, int, int)"/>
    /// без AiPlayer, NeuralNetwork и кодировщика GradeMain на пути.
    /// Игра сама применяет ходы, проверяет легальность и исход, а завершённый
    /// транскрипт (без единого Sample) передаётся каждому плагину.
    /// </summary>
    [TestClass]
    public class ParticipantSelfPlayTests
    {
        // Партия «первая свободная клетка» на 5×5 win 3 (обход построчно):
        // X и O заполняют строки 0 и 1; X замыкает антидиагональ
        // (0,2)-(1,1)-(2,0) и побеждает ровно на 11-м ходу.
        private static readonly (CellState P, int X, int Y)[] ExpectedGame =
        {
            (CellState.Own, 0, 0), (CellState.Enemy, 1, 0), (CellState.Own, 2, 0),
            (CellState.Enemy, 3, 0), (CellState.Own, 4, 0), (CellState.Enemy, 0, 1),
            (CellState.Own, 1, 1), (CellState.Enemy, 2, 1), (CellState.Own, 3, 1),
            (CellState.Enemy, 4, 1), (CellState.Own, 0, 2),
        };

        [TestMethod]
        public void Two_Plugin_Adapters_Play_Game_And_Learn_Without_Network()
        {
            var pluginX = new FirstFreeCellPlugin();
            var pluginO = new FirstFreeCellPlugin();

            var result = GameSession.PlayOneGame(
                new GamePluginParticipant(pluginX),
                new GamePluginParticipant(pluginO),
                boardWidth: 5, boardHeight: 5,
                winLength: 3);

            // ── исход партии считает игра ──
            Assert.AreEqual(CellState.Own, result.Winner);
            Assert.AreEqual(ExpectedGame.Length, result.Moves);
            Assert.AreEqual(0.0, result.AverageLoss,
                "у табличного плагина нет сетевого loss");

            // ── транскрипт: фактические ходы, НИ ОДНОГО Sample ──
            var transcript = result.Transcript;
            Assert.IsNotNull(transcript, "Движок обязан приложить запись партии");
            Assert.AreEqual(CellState.Own, transcript.Winner);
            Assert.AreEqual(ExpectedGame.Length, transcript.Moves.Count);
            Assert.IsTrue(transcript.Moves.All(m => m.Sample == null),
                "путь участника без GradeMain не готовит обучающие семплы");
            Assert.IsTrue(transcript.Moves.All(m => !m.IsRandom),
                "у детерминированного плагина случайных ходов нет");

            for (int i = 0; i < ExpectedGame.Length; i++)
            {
                var move = transcript.Moves[i];
                Assert.AreEqual(ExpectedGame[i].P, move.Player, $"Ход {i}: сторона");
                Assert.AreEqual(ExpectedGame[i].X, move.X, $"Ход {i}: столбец");
                Assert.AreEqual(ExpectedGame[i].Y, move.Y, $"Ход {i}: строка");
            }

            // ── каждый плагин получил ХОДЫ ОБЕИХ сторон в порядке игры ──
            foreach (var plugin in new[] { pluginX, pluginO })
            {
                Assert.AreEqual(1, plugin.GamesLearned,
                    "транскрипт без Sample всё равно передан плагину");
                Assert.AreEqual(CellState.Own, plugin.LastWinner);
                Assert.AreEqual(ExpectedGame.Length, plugin.RecordedMoves.Count);

                for (int i = 0; i < ExpectedGame.Length; i++)
                {
                    var recorded = plugin.RecordedMoves[i];
                    Assert.AreEqual(ExpectedGame[i].P, recorded.Player,
                        $"{plugin.Name}: ход {i}: сторона");
                    Assert.AreEqual(ExpectedGame[i].X, recorded.X,
                        $"{plugin.Name}: ход {i}: столбец");
                    Assert.AreEqual(ExpectedGame[i].Y, recorded.Y,
                        $"{plugin.Name}: ход {i}: строка");
                }
            }

            // ── таблица обучения: конкретные значения после партии ──
            // Каждая сыгранная клетка — ровно один визит; несыгранные — ноль.
            foreach (var (_, x, y) in ExpectedGame)
                Assert.AreEqual(1, pluginX.VisitCount(x, y),
                    $"Клетка (X={x},Y={y}) сыграна один раз");

            Assert.AreEqual(0, pluginX.VisitCount(2, 2), "Клетка не игралась");
            Assert.AreEqual(0, pluginX.VisitCount(4, 4), "Клетка не игралась");
            Assert.AreEqual(0, pluginO.VisitCount(2, 2), "Клетка не игралась");

            // Победная клетка (2,0) — в таблице, финальная доска движка согласована.
            Assert.AreEqual(1, pluginX.VisitCount(0, 2));
            Assert.AreEqual(CellState.Own, result.FinalBoard![2, 0]);
        }

        [TestMethod]
        public void Participant_Random_Move_Is_Recorded_As_Played_Without_Sample()
        {
            // Тот же сценарий, но участник помечает часть ходов случайными
            // (аналог ε-greedy): ход записывается сыгранным с IsRandom=true,
            // без семпла, и последовательность партии не меняется.
            var participant = new ScriptedParticipant(
                moves: new (int Row, int Col)[]
                {
                    (0, 0), (0, 1), (0, 2), (0, 3), (0, 4),
                    (1, 0), (1, 1), (1, 2), (1, 3), (1, 4), (2, 0),
                },
                randomFlags: new[] { false, false, true, false, false, false,
                                     false, true, false, false, false });

            var result = GameSession.PlayOneGame(
                participant, participant, boardWidth: 5, boardHeight: 5, winLength: 3);

            Assert.AreEqual(CellState.Own, result.Winner);
            Assert.AreEqual(11, result.Moves);

            var transcript = result.Transcript!;
            Assert.AreEqual(11, transcript.Moves.Count);

            for (int i = 0; i < 11; i++)
            {
                Assert.AreEqual(ExpectedGame[i].P, transcript.Moves[i].Player,
                    $"Ход {i}: последовательность сторон не изменилась");
                Assert.AreEqual(ExpectedGame[i].X, transcript.Moves[i].X, $"Ход {i}: X");
                Assert.AreEqual(ExpectedGame[i].Y, transcript.Moves[i].Y, $"Ход {i}: Y");
                Assert.AreEqual(participant.IsRandomAt(i), transcript.Moves[i].IsRandom,
                    $"Ход {i}: флаг случайности");
                Assert.IsNull(transcript.Moves[i].Sample,
                    $"Ход {i}: путь участника семплов не содержит");
            }

            // Партия передана участнику один раз, включая случайные ходы.
            Assert.AreEqual(1, participant.LearnCalls);
            Assert.IsNotNull(participant.LastTranscript);
            Assert.AreEqual(11, participant.LastTranscript!.Moves.Count);
            Assert.AreEqual(CellState.Own, participant.LastTranscript.Winner);
        }

        /// <summary>
        /// Участник со скриптом ходов: задаёт последовательность клеток и
        /// какие из них «случайные» (LastMoveWasRandom после выбора хода).
        /// </summary>
        private sealed class ScriptedParticipant : IGameParticipant
        {
            private readonly (int Row, int Col)[] _moves;
            private readonly bool[] _randomFlags;
            private int _index;
            private bool _lastRandom;

            public ScriptedParticipant((int Row, int Col)[] moves, bool[] randomFlags)
            {
                _moves = moves;
                _randomFlags = randomFlags;
            }

            public int LearnCalls { get; private set; }
            public GameTranscript? LastTranscript { get; private set; }

            public bool IsRandomAt(int moveIndex) => _randomFlags[moveIndex];

            public bool LastMoveWasRandom => _lastRandom;

            public (int Row, int Col)? ChooseMove(GameBoard board, CellState me)
            {
                if (_index >= _moves.Length) return null;

                _lastRandom = _randomFlags[_index];
                return _moves[_index++];
            }

            public double LearnFromTranscript(GameTranscript game)
            {
                LearnCalls++;
                LastTranscript = game;
                return 0.0;
            }

            public void ResetForNewGame() => _index = 0;
        }
    }
}
