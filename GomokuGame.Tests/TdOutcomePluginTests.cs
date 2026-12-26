using System;
using GomokuGame.AI;
using GomokuGame.AI.Configuration;
using GomokuGame.AI.Plugins;
using GomokuGame.AI.Training;
using GomokuGame.AI.Training.Targets;
using GomokuGame.Models;
using GomokuGame.Plugins.TdOutcome;

namespace GomokuGame.Tests
{
    /// <summary>
    /// Плагин G (TdOutcome): Q-сеть «вся доска 9×9 → 81 Q-значение» с TD-целью.
    /// Проверяются выбор хода (обход доски, маскирование занятых, строгий argmax),
    /// TD-цель (терминал, negamax, обрыв bootstrap, α-демпфирование), обучение
    /// по записи партии и контракт дескриптора (дефолтная топология/дисконт).
    /// </summary>
    [TestClass]
    public class TdOutcomePluginTests
    {
        private static NeuralNetwork CreateNetwork(int seed = 42) =>
            SingleNetworkFactory.Create(QBoardTopology.Create(), new Random(seed));

        private static TdOutcomePlugin CreatePlugin(
            out NeuralNetwork network,
            int seed = 42)
        {
            network = CreateNetwork(seed);
            return new TdOutcomePlugin(network);
        }

        private static Playfield EmptyField() =>
            Playfield.Create(9, 9, 5, (_, _) => PlayfieldCell.Empty);

        // ===== Выбор хода =====

        [TestMethod]
        public void ChooseMove_EmptyBoard_PicksArgmaxCell()
        {
            var plugin = CreatePlugin(out var network);
            var field = EmptyField();

            var move = plugin.ChooseMove(field);

            Assert.IsNotNull(move);
            var output = network.ForwardStateless(QBoardEncoder.Encode(field));
            int bestIndex = 0;
            for (int i = 1; i < output.Length; i++)
                if (output[i] > output[bestIndex])
                    bestIndex = i;

            Assert.AreEqual(bestIndex % 9, move!.Value.X);
            Assert.AreEqual(bestIndex / 9, move!.Value.Y);
            Assert.AreEqual(output[bestIndex], plugin.LastMoveValue, 1e-12);
        }

        [TestMethod]
        public void ChooseMove_MasksOccupiedCells()
        {
            var plugin = CreatePlugin(out _);
            var board = new GameBoard(9, 9, 5);
            board[0, 0] = CellState.Own;
            board[4, 4] = CellState.Enemy;
            var field = Playfield.From(board, CellState.Own);

            var move = plugin.ChooseMove(field);

            Assert.IsNotNull(move);
            Assert.IsFalse(move!.Value.X == 0 && move.Value.Y == 0,
                "занятая клетка (0,0) не должна выбираться");
            Assert.IsFalse(move.Value.X == 4 && move.Value.Y == 4,
                "занятая клетка (4,4) не должна выбираться");
        }

        [TestMethod]
        public void ChooseMove_FullBoard_ReturnsNull()
        {
            var plugin = CreatePlugin(out _);
            var board = new GameBoard(9, 9, 5);
            for (int y = 0; y < 9; y++)
                for (int x = 0; x < 9; x++)
                    board[y, x] = CellState.Own;

            Assert.IsNull(plugin.ChooseMove(Playfield.From(board, CellState.Own)));
        }

        [TestMethod]
        public void ChooseMove_15x15Field_ReturnsLegalMove()
        {
            var plugin = CreatePlugin(out _);
            var field = Playfield.Create(15, 15, 5, (_, _) => PlayfieldCell.Empty);

            var move = plugin.ChooseMove(field);

            Assert.IsNotNull(move);
            Assert.IsTrue(move!.Value.X >= 0 && move.Value.X < 15);
            Assert.IsTrue(move.Value.Y >= 0 && move.Value.Y < 15);
        }

        // ===== TD-цель =====

        [TestMethod]
        public void TdTarget_Terminal_ByOutcome()
        {
            Assert.AreEqual(1.0, TdOutcomeTarget.Terminal(CellState.Own, CellState.Own));
            Assert.AreEqual(0.0, TdOutcomeTarget.Terminal(CellState.Enemy, CellState.Own));
            Assert.AreEqual(0.5, TdOutcomeTarget.Terminal(CellState.Empty, CellState.Own));
        }

        [TestMethod]
        public void TdTarget_Intermediate_SamePlayer_UsesOwnValue()
        {
            var move = new MoveRecord(Array.Empty<double>(), 0, 0, CellState.Own);
            var next = new MoveRecord(Array.Empty<double>(), 1, 1, CellState.Own)
            {
                NetworkValue = 0.8
            };

            double v = TdOutcomeTarget.ComputeV(move, next, CellState.Empty, 0.95);

            Assert.AreEqual(0.5 + 0.95 * (0.8 - 0.5), v, 1e-12);
        }

        [TestMethod]
        public void TdTarget_Intermediate_OtherPlayer_UsesNegamax()
        {
            var move = new MoveRecord(Array.Empty<double>(), 0, 0, CellState.Own);
            var next = new MoveRecord(Array.Empty<double>(), 1, 1, CellState.Enemy)
            {
                NetworkValue = 0.8
            };

            double v = TdOutcomeTarget.ComputeV(move, next, CellState.Empty, 0.95);

            Assert.AreEqual(0.5 + 0.95 * ((1.0 - 0.8) - 0.5), v, 1e-12);
        }

        [TestMethod]
        public void TdTarget_RandomNext_CutsBootstrap()
        {
            var move = new MoveRecord(Array.Empty<double>(), 0, 0, CellState.Own);
            var next = new MoveRecord(Array.Empty<double>(), 1, 1, CellState.Own)
            {
                NetworkValue = 0.9,
                IsRandom = true
            };

            double v = TdOutcomeTarget.ComputeV(move, next, CellState.Empty, 0.95);

            Assert.AreEqual(0.5, v, 1e-12, "случайный следующий ход обрывает bootstrap на 0.5");
        }

        [TestMethod]
        public void TdTarget_Damping_ClampsToUnitInterval()
        {
            Assert.AreEqual(0.5 + 0.3 * (1.0 - 0.5), TdOutcomeTarget.ApplyDamping(0.5, 1.0), 1e-12);
            Assert.AreEqual(1.0, TdOutcomeTarget.ApplyDamping(0.5, 5.0));
            Assert.AreEqual(0.0, TdOutcomeTarget.ApplyDamping(0.5, -5.0));
        }

        // ===== Обучение =====

        [TestMethod]
        public void LearnFromGame_UpdatesWeights_AndCountsEpisode()
        {
            var plugin = CreatePlugin(out var network);
            var transcript = MakeTranscript(CellState.Own);

            var before = (double[])network.ForwardStateless(QBoardEncoder.Encode(EmptyField())).Clone();
            double loss = plugin.LearnFromGame(transcript);
            var after = network.ForwardStateless(QBoardEncoder.Encode(EmptyField()));

            Assert.IsTrue(loss >= 0.0);
            Assert.AreEqual(1, plugin.TrainingSettings.EpisodesTrained);
            Assert.AreEqual(loss, plugin.TrainingSettings.LastAverageLoss, 1e-12);

            bool changed = false;
            for (int i = 0; i < before.Length; i++)
                if (Math.Abs(before[i] - after[i]) > 1e-12)
                    changed = true;
            Assert.IsTrue(changed, "обучение должно изменить выход сети");
        }

        [TestMethod]
        public void LearnFromGame_RandomMoves_AreNotTrained()
        {
            var plugin = CreatePlugin(out var network);
            var transcript = MakeTranscript(CellState.Own, random: true);

            var before = (double[])network.ForwardStateless(QBoardEncoder.Encode(EmptyField())).Clone();
            double loss = plugin.LearnFromGame(transcript);
            var after = network.ForwardStateless(QBoardEncoder.Encode(EmptyField()));

            Assert.AreEqual(0.0, loss, "случайные ходы не обучаются — loss 0");
            Assert.AreEqual(1, plugin.TrainingSettings.EpisodesTrained);
            for (int i = 0; i < before.Length; i++)
                Assert.AreEqual(before[i], after[i], 1e-12, "веса не должны меняться");
        }

        [TestMethod]
        public void LearnFromGame_15x15Board_LearnsWithoutThrowing()
        {
            var plugin = CreatePlugin(out _);
            var transcript = new GameTranscript(15, 15, 5);

            transcript.AddMove(new TranscriptMove
            {
                Field = Playfield.Create(15, 15, 5, (_, _) => PlayfieldCell.Empty),
                Player = CellState.Own,
                X = 10,
                Y = 12,
                Sample = new TranscriptSample
                {
                    X = 10,
                    Y = 12,
                    NetworkValue = 0.5,
                    Weight = 1.0
                }
            });
            transcript.Complete(CellState.Own);

            double loss = plugin.LearnFromGame(transcript);

            Assert.IsTrue(loss >= 0.0);
            Assert.AreEqual(1, plugin.TrainingSettings.EpisodesTrained);
        }

        // ===== Контракт дескриптора =====

        [TestMethod]
        public void Descriptor_HasDefaultTopologyAndDiscount()
        {
            var descriptor = new TdOutcomeDescriptor();

            Assert.IsNotNull(descriptor.DefaultTopology);
            Assert.AreEqual(0.95, descriptor.DefaultDiscount);

            SingleNetworkFactory.ValidateTopology(descriptor.DefaultTopology!);
        }

        [TestMethod]
        public void QBoardTopology_Roundtrips_ThroughParser()
        {
            var topology = QBoardTopology.Create();
            string formatted = SingleNetworkFactory.Format(topology);

            var parsed = TopologyParser.Parse(formatted);

            Assert.AreEqual(QBoardEncoder.InputSize, parsed.Stages[0].InputSize);
            Assert.AreEqual(QBoardEncoder.OutputSize, parsed.Stages[0].OutputSize);
            Assert.AreEqual(topology.Stages[0].TrainerName, parsed.Stages[0].TrainerName);
        }

        [TestMethod]
        public void QBoardEncoder_RequiresSquare9x9()
        {
            var board = new GameBoard(9, 7, 5);

            Assert.ThrowsException<FormatException>(
                () => QBoardEncoder.Encode(board, CellState.Own));
        }

        [TestMethod]
        public void QBoardEncoder_EncodesOwnEnemyEmptyChannels()
        {
            var board = new GameBoard(9, 9, 5);
            board[2, 3] = CellState.Own;
            board[5, 6] = CellState.Enemy;

            var input = QBoardEncoder.Encode(board, CellState.Own);

            Assert.AreEqual(QBoardEncoder.InputSize, input.Length);
            Assert.AreEqual(1.0, input[0 * QBoardEncoder.CellCount + QBoardEncoder.CellIndex(3, 2)]);
            Assert.AreEqual(1.0, input[1 * QBoardEncoder.CellCount + QBoardEncoder.CellIndex(6, 5)]);
            Assert.AreEqual(1.0, input[2 * QBoardEncoder.CellCount + QBoardEncoder.CellIndex(0, 0)]);
        }

        // ===== Вспомогательные =====

        /// <summary>Небольшая партия: ход X, ход O и терминирующий исход.</summary>
        private static GameTranscript MakeTranscript(CellState winner, bool random = false)
        {
            var transcript = new GameTranscript(9, 9, 5);

            transcript.AddMove(new TranscriptMove
            {
                Field = Playfield.Create(9, 9, 5, (_, _) => PlayfieldCell.Empty),
                Player = CellState.Own,
                X = 4,
                Y = 4,
                IsRandom = random,
                Sample = new TranscriptSample
                {
                    X = 4,
                    Y = 4,
                    NetworkValue = 0.5,
                    Weight = 1.0,
                    IsRandom = random
                }
            });

            transcript.AddMove(new TranscriptMove
            {
                Field = Playfield.Create(9, 9, 5, (_, _) => PlayfieldCell.Empty),
                Player = CellState.Enemy,
                X = 5,
                Y = 5,
                Sample = new TranscriptSample
                {
                    X = 5,
                    Y = 5,
                    NetworkValue = 0.6,
                    Weight = 1.0,
                    IsRandom = random
                }
            });

            transcript.Complete(winner);
            return transcript;
        }
    }
}
