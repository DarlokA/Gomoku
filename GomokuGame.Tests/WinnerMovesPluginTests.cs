using System;
using GomokuGame.AI;
using GomokuGame.AI.Configuration;
using GomokuGame.AI.Plugins;
using GomokuGame.AI.Training;
using GomokuGame.GradeMainCore;
using GomokuGame.Models;
using GomokuGame.Plugins.WinnerMoves;
using GomokuGame.Plugins.TdOutcome;
using GradeMainEncoder = GomokuGame.AI.Training.GradeMain.StateEncoder;

namespace GomokuGame.Tests
{
    /// <summary>
    /// Плагин H (WinnerMoves): GradeMain-сеть «окно 9×9×4 вокруг клетки → одна оценка»
    /// с обучением по ЗАВЕРШЕНИЮ ПАРТИИ на контрастных целях. Проверяются выбор хода
    /// (обход свободных клеток, маскирование занятых, строгий argmax), накопление ходов в
    /// ObserveMove без обучения, линейный градиент положительной цели в LearnFromGame
    /// (последний ход победителя — WinnerMoveValue, первый — NeutralValue 0.5,
    /// остальные — пропорционально), отрицательные цели 0.0 (ходы проигравшего и
    /// NegativeSamplesPerMove случайных свободных клеток на позицию хода победителя;
    /// случайные ходы пропускаются; при ничьей обучение не выполняется),
    /// интеграция с движком и контракт дескриптора.
    /// </summary>
    [TestClass]
    public class WinnerMovesPluginTests
    {
        private static NeuralNetwork CreateNetwork(int seed = 42) =>
            SingleNetworkFactory.Create(TopologyParser.Parse(null), new Random(seed));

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
            var ai = AiPlayer.CreateFresh(seed);
            ai.Epsilon = 0.0;
            plugin = new WinnerMovesPlugin(ai.Network, criticalBuffer: ai.CriticalBuffer);
            ai.MovePlugin = plugin;
            return ai;
        }

        /// <summary>Оценка сети для клетки (x, y) на поле (ориентация 0).</summary>
        private static double Evaluate(NeuralNetwork network, Playfield field, int x, int y)
        {
            var board = GradeMainBoard.ToGameBoard(field);
            var state = GradeMainEncoder.Encode(board, y, x, CellState.Own, 0);
            return network.ForwardStateless(state)[0];
        }

        // ===== Выбор хода =====

        [TestMethod]
        public void ChooseMove_EmptyBoard_PicksArgmaxCell()
        {
            var plugin = CreatePlugin(out var network);
            var field = EmptyField();

            var move = plugin.ChooseMove(field);

            Assert.IsNotNull(move);
            var board = GradeMainBoard.ToGameBoard(field);
            double bestValue = double.NegativeInfinity;
            int bestX = -1, bestY = -1;
            for (int y = 0; y < 9; y++)
                for (int x = 0; x < 9; x++)
                {
                    double v = GradeMainBoard.EvaluateStateless(
                        network, board, y, x, CellState.Own, false);
                    if (v > bestValue)
                    {
                        bestValue = v;
                        bestX = x;
                        bestY = y;
                    }
                }

            Assert.AreEqual(bestX, move!.Value.X);
            Assert.AreEqual(bestY, move.Value.Y);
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

        [TestMethod]
        public void Constructor_RejectsQNetwork()
        {
            var qNetwork = SingleNetworkFactory.Create(QBoardTopology.Create(), new Random(42));

            Assert.ThrowsException<ArgumentException>(() => new WinnerMovesPlugin(qNetwork));
        }

        // ===== Обучение по завершению партии (ObserveMove копит, LearnFromGame учит) =====

        [TestMethod]
        public void ObserveMove_DoesNotTrain()
        {
            var plugin = CreatePlugin(out var network);
            var field = EmptyField();
            double before = Evaluate(network, field, 4, 4);

            plugin.ObserveMove(MakeMove(4, 4));

            double after = Evaluate(network, field, 4, 4);
            Assert.AreEqual(0, plugin.TotalTrainedMoves, "ObserveMove только копит ходы");
            Assert.AreEqual(before, after, 1e-12, "веса не должны меняться до конца партии");
        }

        [TestMethod]
        public void LearnFromGame_SingleWinnerMove_PullsValueToTarget()
        {
            var plugin = CreatePlugin(out var network);
            var field = EmptyField();

            double before = Evaluate(network, field, 4, 4);

            for (int i = 0; i < 300; i++)
            {
                plugin.ObserveMove(MakeMove(4, 4, player: CellState.Own));
                var transcript = new GameTranscript(9, 9, 5);
                transcript.Complete(CellState.Own);
                plugin.LearnFromGame(transcript);
            }

            double after = Evaluate(network, field, 4, 4);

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
            double before = Evaluate(network, field, 2, 7);

            for (int i = 0; i < 300; i++)
            {
                plugin.ObserveMove(MakeMove(2, 7, player: CellState.Own));
                var transcript = new GameTranscript(9, 9, 5);
                transcript.Complete(CellState.Own);
                plugin.LearnFromGame(transcript);
            }

            double after = Evaluate(network, field, 2, 7);

            Assert.IsTrue(
                Math.Abs(after - 0.2) < Math.Abs(before - 0.2),
                $"последний ход победителя должен сдвинуться к WinnerMoveValue=0.2: было {before}, стало {after}");
        }

        [TestMethod]
        public void LearnFromGame_RandomMoves_Skipped()
        {
            var plugin = CreatePlugin(out var network);
            var field = EmptyField();
            double before = Evaluate(network, field, 4, 4);

            plugin.ObserveMove(MakeMove(4, 4, isRandom: true));
            var transcript = new GameTranscript(9, 9, 5);
            transcript.Complete(CellState.Own);
            double loss = plugin.LearnFromGame(transcript);

            double after = Evaluate(network, field, 4, 4);
            Assert.AreEqual(0.0, loss);
            Assert.AreEqual(0, plugin.TotalTrainedMoves, "случайный ход не обучается");
            Assert.AreEqual(before, after, 1e-12, "веса не должны меняться");
        }

        [TestMethod]
        public void LearnFromGame_15x15Field_TrainsWindowAroundMove()
        {
            var plugin = CreatePlugin(out var network);
            var field = Playfield.Create(15, 15, 5, (_, _) => PlayfieldCell.Empty);

            double before = Evaluate(network, field, 10, 12);

            for (int i = 0; i < 300; i++)
            {
                plugin.ObserveMove(MakeMove(10, 12, field, player: CellState.Own));
                var transcript = new GameTranscript(15, 15, 5);
                transcript.Complete(CellState.Own);
                plugin.LearnFromGame(transcript);
            }

            double after = Evaluate(network, field, 10, 12);

            Assert.IsTrue(
                Math.Abs(after - 1.0) < Math.Abs(before - 1.0),
                $"выход клетки хода в окне должен приближаться к 1.0: было {before}, стало {after}");
            Assert.AreEqual(300, plugin.TotalTrainedMoves);
        }

        [TestMethod]
        public void LearnFromGame_LinearGradient_FirstNeutralLastFull()
        {
            var plugin = CreatePlugin(out var network);

            // Три разных позиции (15×15, окна 9×9 целиком в поле): у клетки хода (7,7)
            // своя линия длиной 1, 2 и 3 — входы GradeMain различимы.
            Playfield FieldWithLine(int count) =>
                Playfield.Create(15, 15, 5, (x, y) =>
                    y == 7 && x > 7 && x <= 7 + count ? PlayfieldCell.Own : PlayfieldCell.Empty);

            var fieldFirst = FieldWithLine(1);
            var fieldMiddle = FieldWithLine(2);
            var fieldLast = FieldWithLine(3);

            double bFirst = Evaluate(network, fieldFirst, 7, 7);
            double bMiddle = Evaluate(network, fieldMiddle, 7, 7);
            double bLast = Evaluate(network, fieldLast, 7, 7);

            for (int i = 0; i < 500; i++)
            {
                plugin.ObserveMove(MakeMove(7, 7, fieldFirst, player: CellState.Own));
                plugin.ObserveMove(MakeMove(7, 7, fieldMiddle, player: CellState.Own));
                plugin.ObserveMove(MakeMove(7, 7, fieldLast, player: CellState.Own));
                var transcript = new GameTranscript(15, 15, 5);
                transcript.Complete(CellState.Own);
                plugin.LearnFromGame(transcript);
            }

            double aFirst = Evaluate(network, fieldFirst, 7, 7);
            double aMiddle = Evaluate(network, fieldMiddle, 7, 7);
            double aLast = Evaluate(network, fieldLast, 7, 7);

            // n = 3: цели 0.5 (первый), 0.75 (средний), 1.0 (последний).
            Assert.IsTrue(Math.Abs(aLast - 1.0) < Math.Abs(bLast - 1.0),
                $"последний ход победителя должен сдвинуться к 1.0: было {bLast}, стало {aLast}");
            Assert.IsTrue(Math.Abs(aMiddle - 0.75) < Math.Abs(bMiddle - 0.75),
                $"средний ход победителя должен сдвинуться к 0.75: было {bMiddle}, стало {aMiddle}");
            Assert.IsTrue(aLast > aMiddle && aMiddle > aFirst,
                $"цели линейны: последний ({aLast}) > средний ({aMiddle}) > первый ({aFirst})");
            Assert.IsTrue(Math.Abs(aFirst - 0.5) < 0.15,
                $"первый ход победителя остаётся около нейтрали 0.5: стало {aFirst}");
            Assert.AreEqual(1500, plugin.TotalTrainedMoves);
        }

        [TestMethod]
        public void LearnFromGame_LoserMoves_TrainedAsNegative()
        {
            var plugin = CreatePlugin(out var network);
            var field = EmptyField();
            double before = Evaluate(network, field, 4, 4);

            // Ходы соперника (Enemy), но выиграл learner (Own): ходы проигравшего
            // теперь обучаются как отрицательные примеры (цель 0.0).
            for (int i = 0; i < 300; i++)
            {
                plugin.ObserveMove(MakeMove(4, 4, player: CellState.Enemy));
                plugin.ObserveMove(MakeMove(3, 3, player: CellState.Enemy));
                var transcript = new GameTranscript(9, 9, 5);
                transcript.Complete(CellState.Own);
                plugin.LearnFromGame(transcript);
            }

            double after = Evaluate(network, field, 4, 4);
            Assert.IsTrue(Math.Abs(after - WinnerMovesPlugin.NegativeValue)
                    < Math.Abs(before - WinnerMovesPlugin.NegativeValue),
                $"ходы проигравшего должны сдвинуться к {WinnerMovesPlugin.NegativeValue}: было {before}, стало {after}");
            Assert.AreEqual(0, plugin.TotalTrainedMoves,
                "TotalTrainedMoves считает только ходы победителя");
            Assert.AreEqual(300, plugin.TrainingSettings.EpisodesTrained);
        }

        [TestMethod]
        public void LearnFromGame_OwnWinnerMoves_Positive_EnemyMoves_Negative()
        {
            var plugin = CreatePlugin(out var network);
            var field = EmptyField();

            double bOwn = Evaluate(network, field, 4, 4);
            double bEnemy = Evaluate(network, field, 2, 2);

            for (int i = 0; i < 300; i++)
            {
                plugin.ObserveMove(MakeMove(2, 2, player: CellState.Enemy));
                plugin.ObserveMove(MakeMove(4, 4, player: CellState.Own));
                var transcript = new GameTranscript(9, 9, 5);
                transcript.Complete(CellState.Own);   // выиграли мы
                plugin.LearnFromGame(transcript);
            }

            double aOwn = Evaluate(network, field, 4, 4);
            double aEnemy = Evaluate(network, field, 2, 2);

            Assert.IsTrue(Math.Abs(aOwn - 1.0) < Math.Abs(bOwn - 1.0),
                $"свой победный ход должен сдвинуться к 1.0: было {bOwn}, стало {aOwn}");
            Assert.IsTrue(Math.Abs(aEnemy - WinnerMovesPlugin.NegativeValue)
                    < Math.Abs(bEnemy - WinnerMovesPlugin.NegativeValue),
                $"ход проигравшего должен сдвинуться к {WinnerMovesPlugin.NegativeValue}: было {bEnemy}, стало {aEnemy}");
            // Считаются только ходы победителя (по одному своему за партию): 300, а не 600.
            Assert.AreEqual(300, plugin.TotalTrainedMoves);
        }

        [TestMethod]
        public void LearnFromGame_NonWinnerCells_TrainedToNegative()
        {
            var plugin = CreatePlugin(out var network);
            var field = EmptyField();

            // Среднее по всем свободным клеткам, кроме клетки хода победителя (4,4):
            // отрицательные примеры (2 случайные клетки на позицию хода) должны
            // тянуть их вниз, к 0.0.
            double AverageOthers()
            {
                double sum = 0.0;
                int count = 0;
                for (int y = 0; y < 9; y++)
                    for (int x = 0; x < 9; x++)
                    {
                        if (x == 4 && y == 4) continue;
                        sum += Evaluate(network, field, x, y);
                        count++;
                    }
                return sum / count;
            }

            double beforeOthers = AverageOthers();
            double beforeMove = Evaluate(network, field, 4, 4);

            for (int i = 0; i < 300; i++)
            {
                plugin.ObserveMove(MakeMove(4, 4, player: CellState.Own));
                var transcript = new GameTranscript(9, 9, 5);
                transcript.Complete(CellState.Own);
                plugin.LearnFromGame(transcript);
            }

            double afterOthers = AverageOthers();
            double afterMove = Evaluate(network, field, 4, 4);

            Assert.IsTrue(afterOthers < beforeOthers,
                $"остальные свободные клетки должны тянуться к {WinnerMovesPlugin.NegativeValue}: было {beforeOthers}, стало {afterOthers}");
            Assert.IsTrue(Math.Abs(afterMove - 1.0) < Math.Abs(beforeMove - 1.0),
                $"клетка хода победителя должна сдвинуться к 1.0: было {beforeMove}, стало {afterMove}");
        }

        [TestMethod]
        public void LearnFromGame_Draw_DoesNotTrainLoserMoves()
        {
            var plugin = CreatePlugin(out var network);
            var field = EmptyField();
            double beforeOwn = Evaluate(network, field, 4, 4);
            double beforeEnemy = Evaluate(network, field, 2, 2);

            plugin.ObserveMove(MakeMove(4, 4, player: CellState.Own));
            plugin.ObserveMove(MakeMove(2, 2, player: CellState.Enemy));
            var transcript = new GameTranscript(9, 9, 5);
            transcript.Complete(CellState.Empty);   // ничья

            double loss = plugin.LearnFromGame(transcript);

            double afterOwn = Evaluate(network, field, 4, 4);
            double afterEnemy = Evaluate(network, field, 2, 2);
            Assert.AreEqual(0.0, loss);
            Assert.AreEqual(0, plugin.TotalTrainedMoves, "при ничьей обучение не выполняется");
            Assert.AreEqual(beforeOwn, afterOwn, 1e-12, "веса не должны меняться");
            Assert.AreEqual(beforeEnemy, afterEnemy, 1e-12, "веса не должны меняться");
        }

        [TestMethod]
        public void LearnFromGame_Draw_NotTrained()
        {
            var plugin = CreatePlugin(out var network);
            var field = EmptyField();
            double before = Evaluate(network, field, 4, 4);

            plugin.ObserveMove(MakeMove(4, 4, player: CellState.Own));
            var transcript = new GameTranscript(9, 9, 5);
            transcript.Complete(CellState.Empty);   // ничья

            double loss = plugin.LearnFromGame(transcript);

            double after = Evaluate(network, field, 4, 4);
            Assert.AreEqual(0.0, loss);
            Assert.AreEqual(0, plugin.TotalTrainedMoves, "при ничьей обучение не выполняется");
            Assert.AreEqual(before, after, 1e-12, "веса не должны меняться");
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
            Assert.IsNull(((IGamePluginDescriptor)descriptor).DefaultDiscount,
                "дисконт плагин H не использует");

            // Плагин H использует стандартную GradeMain-топологию (324 → 128 → 64 → 1).
            SingleNetworkFactory.ValidateTopology(TopologyParser.Parse(null));

            var plugin = new WinnerMovesPlugin(CreateNetwork());
            Assert.IsTrue(descriptor.Owns(plugin), "дескриптор должен узнавать свой плагин");
            Assert.IsFalse(new TdOutcomeDescriptor().Owns(plugin),
                "чужой дескриптор не должен узнавать плагин H");
        }
    }
}
