using System;
using GomokuGame.AI;
using GomokuGame.AI.Configuration;
using GomokuGame.AI.Plugins;
using GomokuGame.AI.Training;
using GomokuGame.Models;
using GomokuGame.Plugins.WinnerMoves;
using GomokuGame.Plugins.OutcomeCorrection;
using GomokuGame.Plugins.TdOutcome;

namespace GomokuGame.Tests
{
    /// <summary>
    /// Обход поля произвольного размера окнами 9×9 (Q-сеть плагинов G и H):
    /// WindowOrigin/WindowCellIndex/EncodeWindow/EncodeWindow(GameBoard),
    /// QBoardSearch, QBoardTrainer, а также работа плагинов F, G, H на поле
    /// 15×15 и неквадратном поле.
    /// </summary>
    [TestClass]
    public class QBoardWindowTests
    {
        private static NeuralNetwork CreateQNetwork(int seed = 42) =>
            SingleNetworkFactory.Create(QBoardTopology.Create(), new Random(seed));

        private static Playfield EmptyField(int width, int height) =>
            Playfield.Create(width, height, 5, (_, _) => PlayfieldCell.Empty);

        // ===== Окно 9×9 =====

        [TestMethod]
        public void WindowOrigin_ClampsToBoardBounds()
        {
            // Поле 15×15: центр — окно с центром на клетке, край — прижато.
            Assert.AreEqual((0, 0), QBoardEncoder.WindowOrigin(0, 0, 15, 15));
            Assert.AreEqual((0, 0), QBoardEncoder.WindowOrigin(4, 4, 15, 15));
            Assert.AreEqual((1, 1), QBoardEncoder.WindowOrigin(5, 5, 15, 15));
            Assert.AreEqual((6, 6), QBoardEncoder.WindowOrigin(10, 10, 15, 15));
            Assert.AreEqual((6, 6), QBoardEncoder.WindowOrigin(14, 14, 15, 15));

            // Поле 9×9 — всегда одно окно (0, 0), как раньше.
            Assert.AreEqual((0, 0), QBoardEncoder.WindowOrigin(0, 0, 9, 9));
            Assert.AreEqual((0, 0), QBoardEncoder.WindowOrigin(8, 8, 9, 9));

            // Поле меньше окна — (0, 0), окно выходит за поле.
            Assert.AreEqual((0, 0), QBoardEncoder.WindowOrigin(2, 2, 5, 5));
        }

        [TestMethod]
        public void WindowCellIndex_MapsCellInsideWindow()
        {
            var (ox, oy) = QBoardEncoder.WindowOrigin(10, 12, 15, 15);
            int idx = QBoardEncoder.WindowCellIndex(10, 12, ox, oy);

            Assert.AreEqual((12 - oy) * 9 + (10 - ox), idx);
            Assert.AreEqual(QBoardEncoder.CellIndex(10 - ox, 12 - oy), idx);
        }

        [TestMethod]
        public void EncodeWindow_9x9_MatchesFullBoardEncode()
        {
            var board = new GameBoard(9, 9, 5);
            board[2, 3] = CellState.Own;
            board[5, 6] = CellState.Enemy;
            var field = Playfield.From(board, CellState.Own);

            CollectionAssert.AreEqual(
                QBoardEncoder.Encode(field),
                QBoardEncoder.EncodeWindow(field, 0, 0));
            CollectionAssert.AreEqual(
                QBoardEncoder.Encode(board, CellState.Own),
                QBoardEncoder.EncodeWindow(board, CellState.Own, 0, 0));
        }

        [TestMethod]
        public void EncodeWindow_15x15_EncodesOnlyWindowCells()
        {
            var board = new GameBoard(15, 15, 5);
            board[10, 12] = CellState.Own;   // внутри окна (6..14, 6..14)
            board[0, 0] = CellState.Enemy;   // вне окна
            var field = Playfield.From(board, CellState.Own);

            var input = QBoardEncoder.EncodeWindow(field, 6, 6);

            Assert.AreEqual(QBoardEncoder.InputSize, input.Length);
            int inside = QBoardEncoder.CellIndex(12 - 6, 10 - 6);
            Assert.AreEqual(1.0, input[0 * QBoardEncoder.CellCount + inside]);
            Assert.AreEqual(0.0, input[1 * QBoardEncoder.CellCount + inside]);
            Assert.AreEqual(0.0, input[2 * QBoardEncoder.CellCount + inside]);
            // Клетка (6,6) окна — пустая.
            int corner = QBoardEncoder.CellIndex(0, 0);
            Assert.AreEqual(1.0, input[2 * QBoardEncoder.CellCount + corner]);
            // Вся доска (0,0) в окно не попала.
            Assert.AreEqual(0.0, input[1 * QBoardEncoder.CellCount + inside]);
        }

        [TestMethod]
        public void EncodeWindow_SmallField_PadsOutsideAsWall()
        {
            var field = Playfield.Create(5, 5, 5, (_, _) => PlayfieldCell.Empty);

            var input = QBoardEncoder.EncodeWindow(field, 0, 0);

            // Клетка (0,0) поля — пустая.
            Assert.AreEqual(1.0, input[2 * QBoardEncoder.CellCount + QBoardEncoder.CellIndex(0, 0)]);
            // Клетка (5,0) окна — за полем (стена = «чужие»).
            Assert.AreEqual(1.0, input[1 * QBoardEncoder.CellCount + QBoardEncoder.CellIndex(5, 0)]);
            Assert.AreEqual(1.0, input[1 * QBoardEncoder.CellCount + QBoardEncoder.CellIndex(8, 8)]);
        }

        // ===== Поиск хода Q-сетью на произвольном поле =====

        [TestMethod]
        public void QBoardSearch_15x15_ChoosesArgmaxOverCenteredWindows()
        {
            var network = CreateQNetwork();
            var field = EmptyField(15, 15);

            var best = QBoardSearch.ChooseMove(network, field);

            Assert.IsNotNull(best);

            // Ручной перебор: для каждой клетки — окно по её WindowOrigin.
            PluginMove? expected = null;
            double expectedValue = double.NegativeInfinity;
            for (int y = 0; y < 15; y++)
                for (int x = 0; x < 15; x++)
                {
                    var (ox, oy) = QBoardEncoder.WindowOrigin(x, y, 15, 15);
                    var output = network.ForwardStateless(QBoardEncoder.EncodeWindow(field, ox, oy));
                    double q = output[QBoardEncoder.WindowCellIndex(x, y, ox, oy)];
                    if (q > expectedValue)
                    {
                        expectedValue = q;
                        expected = new PluginMove(x, y);
                    }
                }

            Assert.AreEqual(expected!.Value, best!.Value.Move);
            Assert.AreEqual(expectedValue, best.Value.Value, 1e-12);
        }

        [TestMethod]
        public void QBoardSearch_15x15_MasksOccupiedCells()
        {
            var network = CreateQNetwork();
            var board = new GameBoard(15, 15, 5);
            for (int y = 0; y < 15; y++)
                for (int x = 0; x < 15; x++)
                    if (!(x == 10 && y == 10))
                        board[y, x] = CellState.Own;
            var field = Playfield.From(board, CellState.Own);

            var best = QBoardSearch.ChooseMove(network, field);

            Assert.IsNotNull(best);
            Assert.AreEqual(10, best!.Value.Move.X);
            Assert.AreEqual(10, best.Value.Move.Y);
        }

        [TestMethod]
        public void QBoardSearch_Full15x15Board_ReturnsNull()
        {
            var network = CreateQNetwork();
            var board = new GameBoard(15, 15, 5);
            for (int y = 0; y < 15; y++)
                for (int x = 0; x < 15; x++)
                    board[y, x] = CellState.Enemy;

            Assert.IsNull(QBoardSearch.ChooseMove(network, Playfield.From(board, CellState.Own)));
        }

        [TestMethod]
        public void QBoardTrainer_15x15_EncodesWindowAroundCell()
        {
            var board = new GameBoard(15, 15, 5);
            board[12, 10] = CellState.Own;

            var state = new QBoardTrainer().Encode(board, row: 12, col: 10, CellState.Own);

            var (ox, oy) = QBoardEncoder.WindowOrigin(10, 12, 15, 15);
            CollectionAssert.AreEqual(
                QBoardEncoder.EncodeWindow(board, CellState.Own, ox, oy),
                state);
        }

        [TestMethod]
        public void QBoardTrainer_9x9_MatchesLegacyEncode()
        {
            var board = new GameBoard(9, 9, 5);
            board[2, 3] = CellState.Own;

            CollectionAssert.AreEqual(
                QBoardEncoder.Encode(board, CellState.Own),
                new QBoardTrainer().Encode(board, row: 5, col: 1, CellState.Own));
        }

        // ===== Поле меньше 9×9 (игровое поле 5..30) =====

        [TestMethod]
        public void WindowOrigin_SmallField_AlwaysOriginZero()
        {
            // Поле меньше окна: окно одно, клетки за полем — стена.
            Assert.AreEqual((0, 0), QBoardEncoder.WindowOrigin(0, 0, 5, 5));
            Assert.AreEqual((0, 0), QBoardEncoder.WindowOrigin(4, 4, 5, 5));
            Assert.AreEqual((0, 0), QBoardEncoder.WindowOrigin(6, 7, 7, 8));
            Assert.AreEqual((0, 0), QBoardEncoder.WindowOrigin(8, 8, 8, 8));
        }

        [TestMethod]
        public void QBoardSearch_5x5_ChoosesArgmaxInSingleWindow()
        {
            var network = CreateQNetwork();
            var field = Playfield.Create(5, 5, 3, (_, _) => PlayfieldCell.Empty);

            var best = QBoardSearch.ChooseMove(network, field);

            Assert.IsNotNull(best);

            // Поле 5×5 — одно окно (0,0); перебор только по клеткам 0..4.
            var output = network.ForwardStateless(QBoardEncoder.EncodeWindow(field, 0, 0));
            PluginMove? expected = null;
            double expectedValue = double.NegativeInfinity;
            for (int y = 0; y < 5; y++)
                for (int x = 0; x < 5; x++)
                {
                    double q = output[QBoardEncoder.CellIndex(x, y)];
                    if (q > expectedValue)
                    {
                        expectedValue = q;
                        expected = new PluginMove(x, y);
                    }
                }

            Assert.AreEqual(expected!.Value, best!.Value.Move);
            Assert.AreEqual(expectedValue, best.Value.Value, 1e-12);
            Assert.IsTrue(best.Value.Move.X < 5 && best.Value.Move.Y < 5);
        }

        [TestMethod]
        public void QBoardSearch_5x5_FullBoard_ReturnsNull()
        {
            var network = CreateQNetwork();
            var board = new GameBoard(5, 5, 3);
            for (int y = 0; y < 5; y++)
                for (int x = 0; x < 5; x++)
                    board[y, x] = CellState.Own;

            Assert.IsNull(QBoardSearch.ChooseMove(network, Playfield.From(board, CellState.Own)));
        }

        [TestMethod]
        public void TdOutcome_5x5_ChooseAndLearn()
        {
            var network = CreateQNetwork();
            var plugin = new TdOutcomePlugin(network);
            var field = Playfield.Create(5, 5, 3, (_, _) => PlayfieldCell.Empty);

            var move = plugin.ChooseMove(field);
            Assert.IsNotNull(move);
            Assert.IsTrue(move!.Value.X >= 0 && move.Value.X < 5);
            Assert.IsTrue(move.Value.Y >= 0 && move.Value.Y < 5);

            var transcript = new GameTranscript(5, 5, 3);
            transcript.AddMove(new TranscriptMove
            {
                Field = Playfield.Create(5, 5, 3, (_, _) => PlayfieldCell.Empty),
                Player = CellState.Own,
                X = 2,
                Y = 3,
                Sample = new TranscriptSample { X = 2, Y = 3, NetworkValue = 0.5, Weight = 1.0 }
            });
            transcript.Complete(CellState.Own);

            int idx = QBoardEncoder.CellIndex(2, 3);
            double before = network.ForwardStateless(
                QBoardEncoder.EncodeWindow(field, 0, 0))[idx];

            double loss = plugin.LearnFromGame(transcript);

            double after = network.ForwardStateless(
                QBoardEncoder.EncodeWindow(field, 0, 0))[idx];

            Assert.IsTrue(loss >= 0.0);
            Assert.AreEqual(1, plugin.TrainingSettings.EpisodesTrained);
            Assert.IsTrue(Math.Abs(after - 1.0) < Math.Abs(before - 1.0),
                $"выход клетки хода должен сдвинуться к 1.0: было {before}, стало {after}");
        }

        [TestMethod]
        public void WinnerMoves_5x5_ObserveMove_TrainsCell()
        {
            var network = CreateQNetwork();
            var plugin = new WinnerMovesPlugin(network);
            var field = Playfield.Create(5, 5, 3, (_, _) => PlayfieldCell.Empty);

            int idx = QBoardEncoder.CellIndex(1, 4);
            double before = network.ForwardStateless(
                QBoardEncoder.EncodeWindow(field, 0, 0))[idx];

            for (int i = 0; i < 300; i++)
            {
                plugin.ObserveMove(new TranscriptMove
                {
                    Field = field,
                    Player = CellState.Enemy,
                    X = 1,
                    Y = 4
                });
                var transcript = new GameTranscript(5, 5, 3);
                transcript.Complete(CellState.Enemy);
                plugin.LearnFromGame(transcript);
            }

            double after = network.ForwardStateless(
                QBoardEncoder.EncodeWindow(field, 0, 0))[idx];

            Assert.IsTrue(Math.Abs(after - 1.0) < Math.Abs(before - 1.0),
                $"выход клетки хода соперника должен приближаться к 1.0: было {before}, стало {after}");
            Assert.AreEqual(300, plugin.TotalTrainedMoves);
        }

        [TestMethod]
        public void OutcomeCorrection_5x5_ChooseAndLearn()
        {
            var network = AiPlayer.CreateFresh(42).Network;
            var plugin = new OutcomeCorrectionPlugin(network);
            var field = Playfield.Create(5, 5, 3, (_, _) => PlayfieldCell.Empty);

            var move = plugin.ChooseMove(field);
            Assert.IsNotNull(move);
            Assert.IsTrue(move!.Value.X >= 0 && move.Value.X < 5);
            Assert.IsTrue(move.Value.Y >= 0 && move.Value.Y < 5);

            var transcript = new GameTranscript(5, 5, 3);
            transcript.AddMove(new TranscriptMove
            {
                Field = Playfield.Create(5, 5, 3, (_, _) => PlayfieldCell.Empty),
                Player = CellState.Own,
                X = 2,
                Y = 2,
                Sample = new TranscriptSample { X = 2, Y = 2, NetworkValue = 0.5, Weight = 1.0 }
            });
            transcript.Complete(CellState.Own);

            double loss = plugin.LearnFromGame(transcript);

            Assert.IsTrue(loss >= 0.0);
            Assert.AreEqual(1, plugin.TrainingSettings.EpisodesTrained);
        }

        [TestMethod]
        public void SelfPlay_5x5_win3_WinnerMoves_CompletesGame()
        {
            var ai = AiPlayer.CreateFresh(7, QBoardTopology.Create());
            ai.Epsilon = 0.0;
            var plugin = new WinnerMovesPlugin(ai.Network, criticalBuffer: ai.CriticalBuffer);
            ai.MovePlugin = plugin;

            var result = GameSession.PlayOneGame(ai, boardWidth: 5, boardHeight: 5, winLength: 3);

            var transcript = result.Transcript!;
            int winnerMoves = 0;
            if (transcript.Winner != CellState.Empty)
                foreach (var move in transcript.Moves)
                    if (move.Player == transcript.Winner && !move.IsRandom)
                        winnerMoves++;

            Assert.IsNotNull(result.Transcript);
            Assert.AreEqual(winnerMoves, plugin.TotalTrainedMoves);
            Assert.AreEqual(1, plugin.TrainingSettings.EpisodesTrained);
        }

        [TestMethod]
        public void OpponentGame_5x5_win3_WinnerMoves_TrainsOnWinnerMoves()
        {
            var ai = AiPlayer.CreateFresh(7, QBoardTopology.Create());
            ai.Epsilon = 0.0;
            var plugin = new WinnerMovesPlugin(ai.Network, criticalBuffer: ai.CriticalBuffer);
            ai.MovePlugin = plugin;
            var opponent = new GamePluginParticipant(new FirstFreeCellPlugin());

            var result = GameSession.PlayOneGameAgainstFixed(
                ai, opponent, learnerPlays: CellState.Own,
                boardWidth: 5, boardHeight: 5, winLength: 3);

            var transcript = result.Transcript!;
            int winnerMoves = 0;
            if (transcript.Winner != CellState.Empty)
                foreach (var move in transcript.Moves)
                    if (move.Player == transcript.Winner && !move.IsRandom)
                        winnerMoves++;

            Assert.IsTrue(transcript.Moves.Count > 0);
            Assert.AreEqual(winnerMoves, plugin.TotalTrainedMoves);
            Assert.AreEqual(1, plugin.TrainingSettings.EpisodesTrained);
        }

        [TestMethod]
        public void SelfPlay_7x7_win4_TdOutcome_CompletesGame()
        {
            var ai = AiPlayer.CreateFresh(7, QBoardTopology.Create());
            ai.Epsilon = 0.0;
            var plugin = new TdOutcomePlugin(ai.Network, criticalBuffer: ai.CriticalBuffer);
            ai.MovePlugin = plugin;

            var result = GameSession.PlayOneGame(ai, boardWidth: 7, boardHeight: 7, winLength: 4);

            Assert.IsNotNull(result.Transcript);
            Assert.AreEqual(1, plugin.TrainingSettings.EpisodesTrained);
        }

        [TestMethod]
        public void SelfPlay_7x7_win4_OutcomeCorrection_CompletesGame()
        {
            var ai = AiPlayer.CreateFresh(7);
            ai.Epsilon = 0.0;
            var plugin = new OutcomeCorrectionPlugin(ai.Network, criticalBuffer: ai.CriticalBuffer);
            ai.MovePlugin = plugin;

            var result = GameSession.PlayOneGame(ai, boardWidth: 7, boardHeight: 7, winLength: 4);

            Assert.IsNotNull(result.Transcript);
            Assert.AreEqual(1, plugin.TrainingSettings.EpisodesTrained);
        }

        // ===== Плагин G (TdOutcome) на 15×15 =====

        [TestMethod]
        public void TdOutcome_15x15_ChooseAndLearn()
        {
            var network = CreateQNetwork();
            var plugin = new TdOutcomePlugin(network);
            var field = EmptyField(15, 15);

            var move = plugin.ChooseMove(field);
            Assert.IsNotNull(move);
            Assert.IsTrue(move!.Value.X >= 0 && move.Value.X < 15);
            Assert.IsTrue(move.Value.Y >= 0 && move.Value.Y < 15);

            var transcript = new GameTranscript(15, 15, 5);
            transcript.AddMove(new TranscriptMove
            {
                Field = EmptyField(15, 15),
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

            var (ox, oy) = QBoardEncoder.WindowOrigin(10, 12, 15, 15);
            int idx = QBoardEncoder.WindowCellIndex(10, 12, ox, oy);
            double before = network.ForwardStateless(
                QBoardEncoder.EncodeWindow(EmptyField(15, 15), ox, oy))[idx];

            double loss = plugin.LearnFromGame(transcript);

            double after = network.ForwardStateless(
                QBoardEncoder.EncodeWindow(EmptyField(15, 15), ox, oy))[idx];

            Assert.IsTrue(loss >= 0.0);
            Assert.AreEqual(1, plugin.TrainingSettings.EpisodesTrained);
            Assert.IsTrue(Math.Abs(after - 1.0) < Math.Abs(before - 1.0),
                $"выход клетки хода в окне должен сдвинуться к терминальной цели 1.0: было {before}, стало {after}");
        }

        // ===== Плагин F (OutcomeCorrection) на 15×15 =====

        [TestMethod]
        public void OutcomeCorrection_15x15_ChooseAndLearn()
        {
            var network = AiPlayer.CreateFresh(42).Network;
            var plugin = new OutcomeCorrectionPlugin(network);
            var field = EmptyField(15, 15);

            var move = plugin.ChooseMove(field);
            Assert.IsNotNull(move);
            Assert.IsTrue(move!.Value.X >= 0 && move.Value.X < 15);
            Assert.IsTrue(move.Value.Y >= 0 && move.Value.Y < 15);

            var transcript = new GameTranscript(15, 15, 5);
            transcript.AddMove(new TranscriptMove
            {
                Field = EmptyField(15, 15),
                Player = CellState.Own,
                X = 7,
                Y = 7,
                Sample = new TranscriptSample
                {
                    X = 7,
                    Y = 7,
                    NetworkValue = 0.5,
                    Weight = 1.0
                }
            });
            transcript.Complete(CellState.Own);

            double loss = plugin.LearnFromGame(transcript);

            Assert.IsTrue(loss >= 0.0);
            Assert.AreEqual(1, plugin.TrainingSettings.EpisodesTrained);
        }

        // ===== Интеграция с движком на 15×15 =====

        [TestMethod]
        public void SelfPlay_15x15_WinnerMoves_CompletesGame()
        {
            var ai = AiPlayer.CreateFresh(7, QBoardTopology.Create());
            ai.Epsilon = 0.0;
            var plugin = new WinnerMovesPlugin(ai.Network, criticalBuffer: ai.CriticalBuffer);
            ai.MovePlugin = plugin;

            var result = GameSession.PlayOneGame(ai, boardWidth: 15, boardHeight: 15, winLength: 5);

            var transcript = result.Transcript!;
            int winnerMoves = 0;
            if (transcript.Winner != CellState.Empty)
                foreach (var move in transcript.Moves)
                    if (move.Player == transcript.Winner && !move.IsRandom)
                        winnerMoves++;

            Assert.IsNotNull(result.Transcript);
            Assert.AreEqual(winnerMoves, plugin.TotalTrainedMoves);
            Assert.AreEqual(1, plugin.TrainingSettings.EpisodesTrained);
        }

        [TestMethod]
        public void OpponentGame_15x15_WinnerMoves_TrainsOnWinnerMoves()
        {
            var ai = AiPlayer.CreateFresh(7, QBoardTopology.Create());
            ai.Epsilon = 0.0;
            var plugin = new WinnerMovesPlugin(ai.Network, criticalBuffer: ai.CriticalBuffer);
            ai.MovePlugin = plugin;
            var opponent = new GamePluginParticipant(new FirstFreeCellPlugin());

            var result = GameSession.PlayOneGameAgainstFixed(
                ai, opponent, learnerPlays: CellState.Own,
                boardWidth: 15, boardHeight: 15, winLength: 5);

            var transcript = result.Transcript!;
            int winnerMoves = 0;
            if (transcript.Winner != CellState.Empty)
                foreach (var move in transcript.Moves)
                    if (move.Player == transcript.Winner && !move.IsRandom)
                        winnerMoves++;

            Assert.IsTrue(transcript.Moves.Count > 0);
            Assert.AreEqual(winnerMoves, plugin.TotalTrainedMoves);
            Assert.AreEqual(1, plugin.TrainingSettings.EpisodesTrained);
        }
    }
}
