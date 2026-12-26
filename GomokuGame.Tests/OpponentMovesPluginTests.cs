using System;
using GomokuGame.AI;
using GomokuGame.AI.Configuration;
using GomokuGame.AI.Plugins;
using GomokuGame.AI.Training;
using GomokuGame.Models;
using GomokuGame.Plugins.OpponentMoves;
using GomokuGame.Plugins.TdOutcome;

namespace GomokuGame.Tests
{
    /// <summary>
    /// Плагин H (OpponentMoves): Q-сеть «вся доска 9×9 → 81 оценка клетки»
    /// с ОНЛАЙН-обучением на ходе соперника. Проверяются выбор хода (обход
    /// доски, маскирование занятых, строгий argmax), онлайн-обучение
    /// (цель на клетке хода = OpponentMoveValue, остальные — нулевой градиент,
    /// случайные ходы пропускаются), завершение эпизода, интеграция с движком
    /// (в партии против оппонента обучаются только ходы соперника, в self-play —
    /// каждый ход) и контракт дескриптора.
    /// </summary>
    [TestClass]
    public class OpponentMovesPluginTests
    {
        private static NeuralNetwork CreateNetwork(int seed = 42) =>
            SingleNetworkFactory.Create(QBoardTopology.Create(), new Random(seed));

        private static OpponentMovesPlugin CreatePlugin(
            out NeuralNetwork network,
            int seed = 42)
        {
            network = CreateNetwork(seed);
            return new OpponentMovesPlugin(network);
        }

        private static Playfield EmptyField() =>
            Playfield.Create(9, 9, 5, (_, _) => PlayfieldCell.Empty);

        private static TranscriptMove MakeMove(
            int x, int y,
            Playfield? field = null,
            bool isRandom = false,
            CellState player = CellState.Own) =>
            new TranscriptMove
            {
                Field = field ?? EmptyField(),
                Player = player,
                X = x,
                Y = y,
                IsRandom = isRandom
            };

        private static AiPlayer CreateAi(out OpponentMovesPlugin plugin, int seed = 42)
        {
            var ai = AiPlayer.CreateFresh(seed, QBoardTopology.Create());
            ai.Epsilon = 0.0;
            plugin = new OpponentMovesPlugin(ai.Network, criticalBuffer: ai.CriticalBuffer);
            ai.MovePlugin = plugin;
            return ai;
        }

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
        public void ChooseMove_NonSquareField_ReturnsLegalMove()
        {
            var plugin = CreatePlugin(out _);
            var field = Playfield.Create(9, 7, 5, (_, _) => PlayfieldCell.Empty);

            var move = plugin.ChooseMove(field);

            Assert.IsNotNull(move);
            Assert.IsTrue(move!.Value.X >= 0 && move.Value.X < 9);
            Assert.IsTrue(move.Value.Y >= 0 && move.Value.Y < 7);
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

        // ===== Онлайн-обучение (ObserveMove) =====

        [TestMethod]
        public void ObserveMove_PullsOpponentCellValueToTarget()
        {
            var plugin = CreatePlugin(out var network);
            var field = EmptyField();
            var state = QBoardEncoder.Encode(field);
            int idx = QBoardEncoder.CellIndex(4, 4);

            double before = network.ForwardStateless(state)[idx];

            for (int i = 0; i < 300; i++)
                plugin.ObserveMove(MakeMove(4, 4));

            double after = network.ForwardStateless(state)[idx];

            Assert.IsTrue(
                Math.Abs(after - 1.0) < Math.Abs(before - 1.0),
                $"выход клетки хода должен приближаться к 1.0: было {before}, стало {after}");
            Assert.IsTrue(after <= 1.0 + 1e-12);
            Assert.AreEqual(300, plugin.TotalTrainedMoves);
        }

        [TestMethod]
        public void ObserveMove_UsesOpponentMoveValueSetting()
        {
            var plugin = CreatePlugin(out var network);
            plugin.TrainingSettings.OpponentMoveValue = 0.2;

            var field = EmptyField();
            var state = QBoardEncoder.Encode(field);
            int idx = QBoardEncoder.CellIndex(2, 7);

            double before = network.ForwardStateless(state)[idx];

            for (int i = 0; i < 300; i++)
                plugin.ObserveMove(MakeMove(2, 7));

            double after = network.ForwardStateless(state)[idx];

            Assert.IsTrue(
                Math.Abs(after - 0.2) < Math.Abs(before - 0.2),
                $"выход клетки хода должен приближаться к OpponentMoveValue=0.2: было {before}, стало {after}");
        }

        [TestMethod]
        public void ObserveMove_RandomMove_DoesNotChangeNetwork()
        {
            var plugin = CreatePlugin(out var network);
            var field = EmptyField();
            var state = QBoardEncoder.Encode(field);
            var before = (double[])network.ForwardStateless(state).Clone();

            plugin.ObserveMove(MakeMove(4, 4, isRandom: true));

            var after = network.ForwardStateless(state);
            Assert.AreEqual(0, plugin.TotalTrainedMoves, "случайный ход не обучается");
            for (int i = 0; i < before.Length; i++)
                Assert.AreEqual(before[i], after[i], 1e-12, "веса не должны меняться");
        }

        [TestMethod]
        public void ObserveMove_15x15Field_TrainsWindowAroundMove()
        {
            var plugin = CreatePlugin(out var network);
            var field = Playfield.Create(15, 15, 5, (_, _) => PlayfieldCell.Empty);

            var (ox, oy) = QBoardEncoder.WindowOrigin(10, 12, 15, 15);
            var state = QBoardEncoder.EncodeWindow(field, ox, oy);
            int idx = QBoardEncoder.WindowCellIndex(10, 12, ox, oy);

            double before = network.ForwardStateless(state)[idx];

            for (int i = 0; i < 300; i++)
                plugin.ObserveMove(MakeMove(10, 12, field));

            double after = network.ForwardStateless(state)[idx];

            Assert.IsTrue(
                Math.Abs(after - 1.0) < Math.Abs(before - 1.0),
                $"выход клетки хода в окне должен приближаться к 1.0: было {before}, стало {after}");
            Assert.AreEqual(300, plugin.TotalTrainedMoves);
        }

        // ===== Завершение эпизода =====

        [TestMethod]
        public void LearnFromGame_CompletesEpisode_WithoutRetraining()
        {
            var plugin = CreatePlugin(out _);
            plugin.TrainingSettings.OpponentMoveValue = 1.0;

            plugin.ObserveMove(MakeMove(4, 4));
            plugin.ObserveMove(MakeMove(3, 3));
            long trainedBefore = plugin.TotalTrainedMoves;

            int completed = 0;
            plugin.TrainingSettings.OnEpisodeCompleted = () => completed++;

            double loss = plugin.LearnFromGame(new GameTranscript(9, 9, 5));

            Assert.AreEqual(2, trainedBefore);
            Assert.AreEqual(trainedBefore, plugin.TotalTrainedMoves,
                "LearnFromGame не должен обучать повторно — обучение уже онлайн");
            Assert.AreEqual(1, plugin.TrainingSettings.EpisodesTrained);
            Assert.AreEqual(loss, plugin.TrainingSettings.LastAverageLoss, 1e-12);
            Assert.AreEqual(1, completed);
            Assert.IsTrue(loss > 0.0, "loss онлайн-шагов должен быть положительным");
        }

        [TestMethod]
        public void LearnFromGame_NoOnlineMoves_ReturnsZero()
        {
            var plugin = CreatePlugin(out _);

            double loss = plugin.LearnFromGame(new GameTranscript(9, 9, 5));

            Assert.AreEqual(0.0, loss);
            Assert.AreEqual(1, plugin.TrainingSettings.EpisodesTrained);
        }

        // ===== Интеграция с движком =====

        [TestMethod]
        public void OpponentGame_TrainsOnlyOnOpponentMoves()
        {
            var ai = CreateAi(out var plugin);
            var opponent = new GamePluginParticipant(new FirstFreeCellPlugin());

            var result = GameSession.PlayOneGameAgainstFixed(
                ai, opponent, learnerPlays: CellState.Own,
                boardWidth: 9, boardHeight: 9, winLength: 5);

            var transcript = result.Transcript!;
            int opponentMoves = 0;
            foreach (var move in transcript.Moves)
                if (move.Player == CellState.Enemy && !move.IsRandom)
                    opponentMoves++;

            Assert.IsTrue(opponentMoves > 0, "соперник должен сделать хотя бы один ход");
            Assert.AreEqual(opponentMoves, plugin.TotalTrainedMoves,
                "обучаемся ровно на ходах соперника (ходы learner не обучаются)");
            Assert.AreEqual(1, plugin.TrainingSettings.EpisodesTrained);
        }

        [TestMethod]
        public void SelfPlay_TrainsOnEveryMove()
        {
            var ai = CreateAi(out var plugin);

            var result = GameSession.PlayOneGame(ai, boardWidth: 9, boardHeight: 9, winLength: 5);

            var transcript = result.Transcript!;
            int trainedMoves = 0;
            foreach (var move in transcript.Moves)
                if (!move.IsRandom)
                    trainedMoves++;

            Assert.IsTrue(trainedMoves > 0);
            Assert.AreEqual(trainedMoves, plugin.TotalTrainedMoves,
                "в self-play обучаемся на каждом неслучайном ходе (обе стороны)");
            Assert.AreEqual(1, plugin.TrainingSettings.EpisodesTrained);
        }

        [TestMethod]
        public void AiPlayer_OpponentMoveValue_Facade_ReachesPlugin()
        {
            var ai = CreateAi(out var plugin);

            ai.OpponentMoveValue = 0.7;

            Assert.AreEqual(0.7, plugin.TrainingSettings.OpponentMoveValue, 1e-12);
        }

        // ===== Контракт дескриптора =====

        [TestMethod]
        public void Descriptor_Contract()
        {
            var descriptor = new OpponentMovesDescriptor();

            Assert.AreEqual("OpponentMoves", descriptor.Name);
            Assert.IsTrue(descriptor.HasNetworks);
            Assert.IsTrue(descriptor.SupportsTraining);
            Assert.IsNotNull(descriptor.DefaultTopology);
            Assert.IsNull(((IGamePluginDescriptor)descriptor).DefaultDiscount,
                "дисконт плагин H не использует");

            SingleNetworkFactory.ValidateTopology(descriptor.DefaultTopology!);

            var plugin = new OpponentMovesPlugin(CreateNetwork());
            Assert.IsTrue(descriptor.Owns(plugin), "дескриптор должен узнавать свой плагин");
            Assert.IsFalse(new TdOutcomeDescriptor().Owns(plugin),
                "чужой дескриптор не должен узнавать плагин H");
        }
    }
}
