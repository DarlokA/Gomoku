using System;
using GomokuGame.AI;
using GomokuGame.AI.Configuration;
using GomokuGame.AI.Plugins;
using GomokuGame.AI.Training;
using GomokuGame.Models;
using GomokuGame.Plugins.WinnerMoves;
using GomokuGame.Plugins.TdOutcome;

namespace GomokuGame.Tests
{
    /// <summary>
    /// Плагин H (WinnerMoves): Q-сеть «вся доска 9×9 → 81 оценка клетки»
    /// с обучением по ЗАВЕРШЕНИЮ ПАРТИИ на ходах победителя. Проверяются выбор хода
    /// (обход доски, маскирование занятых, строгий argmax), накопление ходов в
    /// ObserveMove без обучения, линейный градиент цели в LearnFromGame
    /// (последний ход победителя — WinnerMoveValue, первый — NeutralValue 0.5,
    /// остальные — пропорционально; остальные клетки — нулевой градиент; случайные
    /// ходы пропускаются; при победе learner/ничьей обучение не выполняется),
    /// интеграция с движком и контракт дескриптора.
    /// </summary>
    [TestClass]
    public class WinnerMovesPluginTests
    {
        private static NeuralNetwork CreateNetwork(int seed = 42) =>
            SingleNetworkFactory.Create(QBoardTopology.Create(), new Random(seed));

        private static WinnerMovesPlugin CreatePlugin(
            out NeuralNetwork network,
            int seed = 42)
        {
            network = CreateNetwork(seed);
            return new WinnerMovesPlugin(network);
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

        private static AiPlayer CreateAi(out WinnerMovesPlugin plugin, int seed = 42)
        {
            var ai = AiPlayer.CreateFresh(seed, QBoardTopology.Create());
            ai.Epsilon = 0.0;
            plugin = new WinnerMovesPlugin(ai.Network, criticalBuffer: ai.CriticalBuffer);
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

        // ===== Обучение по завершению партии (ObserveMove копит, LearnFromGame учит) =====

        [TestMethod]
        public void ObserveMove_DoesNotTrain()
        {
            var plugin = CreatePlugin(out var network);
            var field = EmptyField();
            var state = QBoardEncoder.Encode(field);
            var before = (double[])network.ForwardStateless(state).Clone();

            plugin.ObserveMove(MakeMove(4, 4));

            var after = network.ForwardStateless(state);
            Assert.AreEqual(0, plugin.TotalTrainedMoves, "ObserveMove только копит ходы");
            for (int i = 0; i < before.Length; i++)
                Assert.AreEqual(before[i], after[i], 1e-12, "веса не должны меняться до конца партии");
        }

        [TestMethod]
        public void LearnFromGame_SingleWinnerMove_PullsCellValueToTarget()
        {
            var plugin = CreatePlugin(out var network);
            var field = EmptyField();
            var state = QBoardEncoder.Encode(field);
            int idx = QBoardEncoder.CellIndex(4, 4);

            double before = network.ForwardStateless(state)[idx];

            for (int i = 0; i < 300; i++)
            {
                plugin.ObserveMove(MakeMove(4, 4, player: CellState.Own));
                var transcript = new GameTranscript(9, 9, 5);
                transcript.Complete(CellState.Own);
                plugin.LearnFromGame(transcript);
            }

            double after = network.ForwardStateless(state)[idx];

            Assert.IsTrue(
                Math.Abs(after - 1.0) < Math.Abs(before - 1.0),
                $"единственный ход победителя должен сдвинуться к 1.0: было {before}, стало {after}");
            Assert.IsTrue(after <= 1.0 + 1e-12);
            Assert.AreEqual(300, plugin.TotalTrainedMoves);
            Assert.AreEqual(300, plugin.TrainingSettings.EpisodesTrained);
        }

        [TestMethod]
        public void LearnFromGame_SingleWinnerMove_UsesWinnerMoveValueSetting()
        {
            var plugin = CreatePlugin(out var network);
            plugin.TrainingSettings.WinnerMoveValue = 0.2;

            var field = EmptyField();
            var state = QBoardEncoder.Encode(field);
            int idx = QBoardEncoder.CellIndex(2, 7);

            double before = network.ForwardStateless(state)[idx];

            for (int i = 0; i < 300; i++)
            {
                plugin.ObserveMove(MakeMove(2, 7, player: CellState.Own));
                var transcript = new GameTranscript(9, 9, 5);
                transcript.Complete(CellState.Own);
                plugin.LearnFromGame(transcript);
            }

            double after = network.ForwardStateless(state)[idx];

            Assert.IsTrue(
                Math.Abs(after - 0.2) < Math.Abs(before - 0.2),
                $"последний ход победителя должен сдвинуться к WinnerMoveValue=0.2: было {before}, стало {after}");
        }

        [TestMethod]
        public void LearnFromGame_RandomMoves_Skipped()
        {
            var plugin = CreatePlugin(out var network);
            var field = EmptyField();
            var state = QBoardEncoder.Encode(field);
            var before = (double[])network.ForwardStateless(state).Clone();

            plugin.ObserveMove(MakeMove(4, 4, isRandom: true));
            var transcript = new GameTranscript(9, 9, 5);
            transcript.Complete(CellState.Own);
            double loss = plugin.LearnFromGame(transcript);

            var after = network.ForwardStateless(state);
            Assert.AreEqual(0.0, loss);
            Assert.AreEqual(0, plugin.TotalTrainedMoves, "случайный ход не обучается");
            for (int i = 0; i < before.Length; i++)
                Assert.AreEqual(before[i], after[i], 1e-12, "веса не должны меняться");
        }

        [TestMethod]
        public void LearnFromGame_15x15Field_TrainsWindowAroundMove()
        {
            var plugin = CreatePlugin(out var network);
            var field = Playfield.Create(15, 15, 5, (_, _) => PlayfieldCell.Empty);

            var (ox, oy) = QBoardEncoder.WindowOrigin(10, 12, 15, 15);
            var state = QBoardEncoder.EncodeWindow(field, ox, oy);
            int idx = QBoardEncoder.WindowCellIndex(10, 12, ox, oy);

            double before = network.ForwardStateless(state)[idx];

            for (int i = 0; i < 300; i++)
            {
                plugin.ObserveMove(MakeMove(10, 12, field, player: CellState.Own));
                var transcript = new GameTranscript(15, 15, 5);
                transcript.Complete(CellState.Own);
                plugin.LearnFromGame(transcript);
            }

            double after = network.ForwardStateless(state)[idx];

            Assert.IsTrue(
                Math.Abs(after - 1.0) < Math.Abs(before - 1.0),
                $"выход клетки хода в окне должен приближаться к 1.0: было {before}, стало {after}");
            Assert.AreEqual(300, plugin.TotalTrainedMoves);
        }

        [TestMethod]
        public void LearnFromGame_LinearGradient_FirstNeutralLastFull()
        {
            var plugin = CreatePlugin(out var network);
            var field = EmptyField();
            var state = QBoardEncoder.Encode(field);

            int first = QBoardEncoder.CellIndex(2, 2);
            int middle = QBoardEncoder.CellIndex(4, 4);
            int last = QBoardEncoder.CellIndex(6, 6);

            var before = network.ForwardStateless(state);
            double bFirst = before[first], bMiddle = before[middle], bLast = before[last];

            for (int i = 0; i < 500; i++)
            {
                plugin.ObserveMove(MakeMove(2, 2, player: CellState.Own));
                plugin.ObserveMove(MakeMove(4, 4, player: CellState.Own));
                plugin.ObserveMove(MakeMove(6, 6, player: CellState.Own));
                var transcript = new GameTranscript(9, 9, 5);
                transcript.Complete(CellState.Own);
                plugin.LearnFromGame(transcript);
            }

            var after = network.ForwardStateless(state);

            // n = 3: цели 0.5 (первый), 0.75 (средний), 1.0 (последний).
            Assert.IsTrue(Math.Abs(after[first] - 0.5) < Math.Abs(bFirst - 0.5),
                $"первый ход победителя должен сдвинуться к нейтральному 0.5: было {bFirst}, стало {after[first]}");
            Assert.IsTrue(Math.Abs(after[middle] - 0.75) < Math.Abs(bMiddle - 0.75),
                $"средний ход победителя должен сдвинуться к 0.75: было {bMiddle}, стало {after[middle]}");
            Assert.IsTrue(Math.Abs(after[last] - 1.0) < Math.Abs(bLast - 1.0),
                $"последний ход победителя должен сдвинуться к 1.0: было {bLast}, стало {after[last]}");
            Assert.AreEqual(1500, plugin.TotalTrainedMoves);
        }

        [TestMethod]
        public void LearnFromGame_LoserMoves_NotTrained()
        {
            var plugin = CreatePlugin(out var network);
            var field = EmptyField();
            var state = QBoardEncoder.Encode(field);
            var before = (double[])network.ForwardStateless(state).Clone();

            // Ходы соперника (Enemy), но выиграл learner (Own) — мы сыграли хорошо.
            plugin.ObserveMove(MakeMove(4, 4, player: CellState.Enemy));
            plugin.ObserveMove(MakeMove(3, 3, player: CellState.Enemy));
            var transcript = new GameTranscript(9, 9, 5);
            transcript.Complete(CellState.Own);

            double loss = plugin.LearnFromGame(transcript);

            var after = network.ForwardStateless(state);
            Assert.AreEqual(0.0, loss);
            Assert.AreEqual(0, plugin.TotalTrainedMoves, "ходы проигравшего не обучаются");
            for (int i = 0; i < before.Length; i++)
                Assert.AreEqual(before[i], after[i], 1e-12, "веса не должны меняться");
            Assert.AreEqual(1, plugin.TrainingSettings.EpisodesTrained);
        }

        [TestMethod]
        public void LearnFromGame_OwnWinnerMoves_Trained_EnemyMovesSkipped()
        {
            var plugin = CreatePlugin(out var network);
            var field = EmptyField();
            var state = QBoardEncoder.Encode(field);

            int own = QBoardEncoder.CellIndex(4, 4);

            var before = network.ForwardStateless(state);
            double bOwn = before[own];

            for (int i = 0; i < 300; i++)
            {
                plugin.ObserveMove(MakeMove(2, 2, player: CellState.Enemy));
                plugin.ObserveMove(MakeMove(4, 4, player: CellState.Own));
                var transcript = new GameTranscript(9, 9, 5);
                transcript.Complete(CellState.Own);   // выиграли мы
                plugin.LearnFromGame(transcript);
            }

            var after = network.ForwardStateless(state);

            Assert.IsTrue(Math.Abs(after[own] - 1.0) < Math.Abs(bOwn - 1.0),
                $"свой победный ход должен сдвинуться к 1.0: было {bOwn}, стало {after[own]}");
            // Обучено ровно 300 ходов (по одному своему за партию), а не 600:
            // ходы соперника при нашей победе не обучаются (выход enemy может
            // сдвинуться косвенно — веса сети общие).
            Assert.AreEqual(300, plugin.TotalTrainedMoves);
        }

        [TestMethod]
        public void LearnFromGame_Draw_NotTrained()
        {
            var plugin = CreatePlugin(out var network);
            var field = EmptyField();
            var state = QBoardEncoder.Encode(field);
            var before = (double[])network.ForwardStateless(state).Clone();

            plugin.ObserveMove(MakeMove(4, 4, player: CellState.Own));
            var transcript = new GameTranscript(9, 9, 5);
            transcript.Complete(CellState.Empty);   // ничья

            double loss = plugin.LearnFromGame(transcript);

            var after = network.ForwardStateless(state);
            Assert.AreEqual(0.0, loss);
            Assert.AreEqual(0, plugin.TotalTrainedMoves, "при ничьей обучение не выполняется");
            for (int i = 0; i < before.Length; i++)
                Assert.AreEqual(before[i], after[i], 1e-12, "веса не должны меняться");
        }

        [TestMethod]
        public void LearnFromGame_ClearsPendingMoves()
        {
            var plugin = CreatePlugin(out _);

            plugin.ObserveMove(MakeMove(4, 4, player: CellState.Own));
            plugin.ObserveMove(MakeMove(3, 3, player: CellState.Own));
            var transcript = new GameTranscript(9, 9, 5);
            transcript.Complete(CellState.Own);

            double first = plugin.LearnFromGame(transcript);
            double second = plugin.LearnFromGame(transcript);

            Assert.IsTrue(first > 0.0);
            Assert.AreEqual(0.0, second, "повторный LearnFromGame без новых ходов ничего не обучает");
            Assert.AreEqual(2, plugin.TotalTrainedMoves);
            Assert.AreEqual(2, plugin.TrainingSettings.EpisodesTrained);
        }

        [TestMethod]
        public void LearnFromGame_NoOnlineMoves_ReturnsZero()
        {
            var plugin = CreatePlugin(out _);

            double loss = plugin.LearnFromGame(new GameTranscript(9, 9, 5));

            Assert.AreEqual(0.0, loss);
            Assert.AreEqual(1, plugin.TrainingSettings.EpisodesTrained);
        }

        [TestMethod]
        public void LearnFromGame_CompletesEpisode_AndRaisesEvent()
        {
            var plugin = CreatePlugin(out _);
            int completed = 0;
            plugin.TrainingSettings.OnEpisodeCompleted = () => completed++;

            plugin.ObserveMove(MakeMove(4, 4, player: CellState.Own));
            var transcript = new GameTranscript(9, 9, 5);
            transcript.Complete(CellState.Own);

            double loss = plugin.LearnFromGame(transcript);

            Assert.AreEqual(1, plugin.TrainingSettings.EpisodesTrained);
            Assert.AreEqual(loss, plugin.TrainingSettings.LastAverageLoss, 1e-12);
            Assert.AreEqual(1, completed);
            Assert.IsTrue(loss > 0.0, "loss обученного хода должен быть положительным");
        }

        // ===== Интеграция с движком =====

        [TestMethod]
        public void OpponentGame_TrainsOnWinnerMoves()
        {
            var ai = CreateAi(out var plugin);
            var opponent = new GamePluginParticipant(new FirstFreeCellPlugin());

            var result = GameSession.PlayOneGameAgainstFixed(
                ai, opponent, learnerPlays: CellState.Own,
                boardWidth: 9, boardHeight: 9, winLength: 5);

            var transcript = result.Transcript!;
            int winnerMoves = 0;
            if (transcript.Winner != CellState.Empty)
                foreach (var move in transcript.Moves)
                    if (move.Player == transcript.Winner && !move.IsRandom)
                        winnerMoves++;

            Assert.IsTrue(transcript.Moves.Count > 0, "партия должна состояться");
            Assert.AreEqual(winnerMoves, plugin.TotalTrainedMoves,
                "обучаемся ходам победителя (своим при своей победе, соперника при его победе, 0 при ничьей)");
            Assert.AreEqual(1, plugin.TrainingSettings.EpisodesTrained);
        }

        [TestMethod]
        public void SelfPlay_TrainsOnlyOnWinnerMoves()
        {
            var ai = CreateAi(out var plugin);

            var result = GameSession.PlayOneGame(ai, boardWidth: 9, boardHeight: 9, winLength: 5);

            var transcript = result.Transcript!;
            int winnerMoves = 0;
            if (transcript.Winner != CellState.Empty)
                foreach (var move in transcript.Moves)
                    if (move.Player == transcript.Winner && !move.IsRandom)
                        winnerMoves++;

            Assert.AreEqual(winnerMoves, plugin.TotalTrainedMoves,
                "в self-play обучаемся только ходам победившей стороны (при ничьей — 0)");
            Assert.AreEqual(1, plugin.TrainingSettings.EpisodesTrained);
        }

        [TestMethod]
        public void AiPlayer_WinnerMoveValue_Facade_ReachesPlugin()
        {
            var ai = CreateAi(out var plugin);

            ai.WinnerMoveValue = 0.7;

            Assert.AreEqual(0.7, plugin.TrainingSettings.WinnerMoveValue, 1e-12);
        }

        // ===== Контракт дескриптора =====

        [TestMethod]
        public void Descriptor_Contract()
        {
            var descriptor = new WinnerMovesDescriptor();

            Assert.AreEqual("WinnerMoves", descriptor.Name);
            Assert.IsTrue(descriptor.HasNetworks);
            Assert.IsTrue(descriptor.SupportsTraining);
            Assert.IsNotNull(descriptor.DefaultTopology);
            Assert.IsNull(((IGamePluginDescriptor)descriptor).DefaultDiscount,
                "дисконт плагин H не использует");

            SingleNetworkFactory.ValidateTopology(descriptor.DefaultTopology!);

            var plugin = new WinnerMovesPlugin(CreateNetwork());
            Assert.IsTrue(descriptor.Owns(plugin), "дескриптор должен узнавать свой плагин");
            Assert.IsFalse(new TdOutcomeDescriptor().Owns(plugin),
                "чужой дескриптор не должен узнавать плагин H");
        }
    }
}
