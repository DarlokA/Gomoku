using System;
using System.Collections.Generic;
using GomokuGame.AI;
using GomokuGame.AI.Plugins;
using GomokuGame.Models;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace GomokuGame.Tests
{
    /// <summary>
    /// Эквивалентность пути через плагин (IMovePlugin) прежнему прямому пути
    /// AiPlayer.ChooseMove. Критерий рефакторинга: на тех же эталонных
    /// позициях плагин даёт ровно тот же ход, что и зафиксированный эталон.
    /// </summary>
    [TestClass]
    public class MovePluginEquivalenceTests
    {
        private static AiPlayer CreateRefPlayer()
        {
            var ai = AiPlayer.CreateFresh(42);
            ai.SetDeterministic(); // Epsilon = 0 — без случайности
            return ai;
        }

        private static GameBoard CreateBoard(
            (int r, int c)[] xs,
            (int r, int c)[] os)
        {
            var board = new GameBoard(9, 5);
            foreach (var (r, c) in xs) board[r, c] = CellState.X;
            foreach (var (r, c) in os) board[r, c] = CellState.O;
            return board;
        }

        private static (int Row, int Col)? ChooseViaPlugin(
            GameBoard board,
            CellState me,
            bool rotating = false)
        {
            var ai = CreateRefPlayer();
            ai.UseRotatingEvaluation = rotating;
            ai.MovePlugin = new GradeMainNetworkPlugin(ai.Network, rotating);
            return ai.ChooseMove(board, me);
        }

        // === Ход совпадает с эталоном (те же позиции, что в MoveSelectionReferenceTests) ===

        [TestMethod]
        public void Plugin_P1_Empty_Board_Same_As_Reference()
        {
            var board = CreateBoard(new (int, int)[0], new (int, int)[0]);
            var move = ChooseViaPlugin(board, CellState.X);

            Assert.IsNotNull(move);
            Assert.AreEqual(3, move.Value.Row); // эталон P1
            Assert.AreEqual(2, move.Value.Col);
        }

        [TestMethod]
        public void Plugin_P2_OpenThree_Same_As_Reference()
        {
            var board = CreateBoard(
                new[] { (4, 4), (4, 5), (4, 6) },
                new[] { (3, 4), (3, 5) });
            var move = ChooseViaPlugin(board, CellState.X);

            Assert.IsNotNull(move);
            Assert.AreEqual(2, move.Value.Row); // эталон P2
            Assert.AreEqual(3, move.Value.Col);
        }

        [TestMethod]
        public void Plugin_P3_FourWithWin_Same_As_Reference()
        {
            var board = CreateBoard(
                new[] { (4, 2), (4, 3), (4, 4), (4, 5) },
                new[] { (2, 2), (6, 6), (5, 3) });
            var move = ChooseViaPlugin(board, CellState.X);

            Assert.IsNotNull(move);
            Assert.AreEqual(3, move.Value.Row); // эталон P3
            Assert.AreEqual(5, move.Value.Col);
        }

        [TestMethod]
        public void Plugin_P4_OwnerPerspective_Same_As_Reference()
        {
            var board = CreateBoard(
                new[] { (4, 4), (4, 5), (4, 6) },
                new[] { (3, 4), (3, 5) });
            var move = ChooseViaPlugin(board, CellState.O);

            Assert.IsNotNull(move);
            Assert.AreEqual(3, move.Value.Row); // эталон P4
            Assert.AreEqual(2, move.Value.Col);
        }

        [TestMethod]
        public void Plugin_P5_Rotating_Same_As_Reference()
        {
            var board = CreateBoard(
                new[] { (4, 4), (4, 5), (4, 6) },
                new[] { (3, 4), (3, 5) });
            var move = ChooseViaPlugin(board, CellState.X, rotating: true);

            Assert.IsNotNull(move);
            Assert.AreEqual(6, move.Value.Row); // эталон P5 (TTA)
            Assert.AreEqual(5, move.Value.Col);
        }

        // === Плагин vs прямой путь: одинаковый ход на произвольных позициях ===

        [TestMethod]
        public void Plugin_And_DirectPath_Choose_Same_Move_On_Scrambled_Boards()
        {
            var rng = new Random(123);

            for (int trial = 0; trial < 20; trial++)
            {
                var board = new GameBoard(9, 5);
                int stones = 4 + rng.Next(20);
                for (int i = 0; i < stones; i++)
                {
                    int r = rng.Next(9), c = rng.Next(9);
                    if (board[r, c] != CellState.Empty) continue;
                    board[r, c] = i % 2 == 0 ? CellState.X : CellState.O;
                }

                var me = trial % 2 == 0 ? CellState.X : CellState.O;

                var direct = CreateRefPlayer();
                var directMove = direct.ChooseMove(board, me);

                var pluginAi = CreateRefPlayer();
                pluginAi.MovePlugin = new GradeMainNetworkPlugin(pluginAi.Network);
                var pluginMove = pluginAi.ChooseMove(board, me);

                Assert.IsNotNull(directMove);
                Assert.IsNotNull(pluginMove);
                Assert.AreEqual(
                    directMove.Value, pluginMove.Value,
                    $"Проба {trial}: прямой путь и плагин разошлись");

                // Координаты хода согласованы с LastBestCandidate (обвязка обучения).
                Assert.IsNotNull(direct.LastBestCandidate);
                Assert.IsNotNull(pluginAi.LastBestCandidate);
                Assert.AreEqual(
                    direct.LastBestCandidate.Row, pluginAi.LastBestCandidate.Row);
                Assert.AreEqual(
                    direct.LastBestCandidate.Col, pluginAi.LastBestCandidate.Col);
            }
        }

        // === Полная партия через плагин = эталонная последовательность M1 ===

        [TestMethod]
        public void Plugin_Full_Selfplay_Match_Reproduces_Reference_M1()
        {
            var x = CreateRefPlayer();
            var o = CreateRefPlayer();
            x.MovePlugin = new GradeMainNetworkPlugin(x.Network);
            o.MovePlugin = new GradeMainNetworkPlugin(o.Network);

            var board = new GameBoard(9, 5);
            var current = CellState.X;
            var sequence = new List<string>();
            string result = "draw (full)";

            while (true)
            {
                var ai = current == CellState.X ? x : o;
                var move = ai.ChooseMove(board, current);
                if (move == null) break;

                var (row, col) = move.Value;
                board[row, col] = current;
                sequence.Add($"{current}:{row},{col}");

                if (board.GetWinningLine(row, col, current) != null)
                {
                    result = $"winner {current}";
                    break;
                }

                if (board.IsFull()) break;

                current = current == CellState.X ? CellState.O : CellState.X;
            }

            // Сравниваем с эталоном M1, полученным прямым путём.
            var reference = MoveSelectionReferenceTests
                .PlaySelfplayMatchSequence(out string referenceResult);

            Assert.AreEqual(referenceResult, result);
            CollectionAssert.AreEqual(reference, sequence);
        }

        // === Контракт: координаты X/Y, поле только для чтения ===

        [TestMethod]
        public void Playfield_From_Encodes_Own_And_Enemy_By_Mover()
        {
            var board = new GameBoard(9, 5);
            board[2, 7] = CellState.X; // строка 2, столбец 7
            board[5, 1] = CellState.O;

            var asX = Playfield.From(board, CellState.X);
            Assert.AreEqual(PlayfieldCell.Own, asX.CellAt(x: 7, y: 2));
            Assert.AreEqual(PlayfieldCell.Enemy, asX.CellAt(x: 1, y: 5));
            Assert.AreEqual(PlayfieldCell.Empty, asX.CellAt(0, 0));

            // С точки зрения O те же клетки зеркалятся.
            var asO = Playfield.From(board, CellState.O);
            Assert.AreEqual(PlayfieldCell.Enemy, asO.CellAt(x: 7, y: 2));
            Assert.AreEqual(PlayfieldCell.Own, asO.CellAt(x: 1, y: 5));

            Assert.AreEqual(9, asX.Width);
            Assert.AreEqual(9, asX.Height);
            Assert.AreEqual(5, asX.WinLength);
            Assert.AreEqual(79, asX.EmptyCount);
        }

        [TestMethod]
        public void Plugin_Returns_X_As_Column_Y_As_Row()
        {
            // Доска 5×5 вся занята O, кроме клетки (row=3, col=0):
            // единственный ход -> ожидаем X=0 (столбец), Y=3 (строка), не наоборот.
            var board = new GameBoard(5, 3);
            for (int r = 0; r < 5; r++)
                for (int c = 0; c < 5; c++)
                    board[r, c] = CellState.O;
            board[3, 0] = CellState.Empty;

            var field = Playfield.From(board, CellState.X);
            var plugin = new GradeMainNetworkPlugin(
                AiPlayer.CreateFresh(42).Network);

            var move = plugin.ChooseMove(field);

            Assert.IsNotNull(move);
            Assert.AreEqual(0, move.Value.X); // столбец
            Assert.AreEqual(3, move.Value.Y); // строка
        }

        [TestMethod]
        public void Plugin_Full_Field_Returns_Null()
        {
            var board = new GameBoard(5, 3);
            for (int r = 0; r < 5; r++)
                for (int c = 0; c < 5; c++)
                    board[r, c] = (r + c) % 2 == 0 ? CellState.X : CellState.O;

            var plugin = new GradeMainNetworkPlugin(
                AiPlayer.CreateFresh(42).Network);

            Assert.IsNull(plugin.ChooseMove(Playfield.From(board, CellState.X)));
        }

        [TestMethod]
        public void Plugin_Rejects_NonSquare_Field()
        {
            var field = Playfield.Create(9, 7, 5, (x, y) => PlayfieldCell.Empty);
            var plugin = new GradeMainNetworkPlugin(
                AiPlayer.CreateFresh(42).Network);

            Assert.ThrowsException<NotSupportedException>(
                () => plugin.ChooseMove(field));
        }

        [TestMethod]
        public void Plugin_Rejects_Wrong_Network_Shape()
        {
            var wrong = new NeuralNetwork(
                new Layer(10, 2, ActivationType.ReLU, new Random(1)));

            Assert.ThrowsException<ArgumentException>(
                () => new GradeMainNetworkPlugin(wrong));
        }

        // === Обучение через плагин ===

        [TestMethod]
        public void Plugin_BestCandidate_Value_Matches_Direct_Path()
        {
            var rng = new Random(77);

            for (int trial = 0; trial < 10; trial++)
            {
                var board = new GameBoard(9, 5);
                int stones = 6 + rng.Next(15);
                for (int i = 0; i < stones; i++)
                {
                    int r = rng.Next(9), c = rng.Next(9);
                    if (board[r, c] != CellState.Empty) continue;
                    board[r, c] = i % 2 == 0 ? CellState.X : CellState.O;
                }

                var me = trial % 2 == 0 ? CellState.X : CellState.O;
                bool rotating = trial % 3 == 2;

                var direct = CreateRefPlayer();
                direct.UseRotatingEvaluation = rotating;
                direct.ChooseMove(board, me);

                var pluginAi = CreateRefPlayer();
                pluginAi.UseRotatingEvaluation = rotating;
                pluginAi.MovePlugin =
                    new GradeMainNetworkPlugin(pluginAi.Network, rotating);
                pluginAi.ChooseMove(board, me);

                Assert.IsNotNull(direct.LastBestCandidate);
                Assert.IsNotNull(pluginAi.LastBestCandidate);

                // Сетевая оценка выбранной клетки — та же величина.
                Assert.AreEqual(
                    direct.LastBestCandidate.Value,
                    pluginAi.LastBestCandidate.Value,
                    1e-12,
                    $"Проба {trial} (TTA={rotating}): Value разошёлся");
            }
        }

        [TestMethod]
        public void Plugin_States_Match_Direct_Path()
        {
            var board = CreateBoard(
                new[] { (4, 4), (4, 5), (4, 6) },
                new[] { (3, 4), (3, 5) });

            var direct = CreateRefPlayer();
            direct.ChooseMove(board, CellState.X);

            var pluginAi = CreateRefPlayer();
            pluginAi.MovePlugin = new GradeMainNetworkPlugin(pluginAi.Network);
            pluginAi.ChooseMove(board, CellState.X);

            // State лучшего кандидата (ориентация 0) — бит-в-бит тот же.
            Assert.IsNotNull(direct.LastBestCandidate);
            Assert.IsNotNull(pluginAi.LastBestCandidate);
            CollectionAssert.AreEqual(
                direct.LastBestCandidate.State,
                pluginAi.LastBestCandidate.State);

            // 4 обучающие кодировки любой клетки — тоже бит-в-бит.
            var directStates = direct.EncodeTrainingStates(board, 2, 3, CellState.X);
            var pluginStates = pluginAi.EncodeTrainingStates(board, 2, 3, CellState.X);

            Assert.AreEqual(4, directStates.Length);
            Assert.AreEqual(4, pluginStates.Length);
            for (int ori = 0; ori < 4; ori++)
                CollectionAssert.AreEqual(directStates[ori], pluginStates[ori]);
        }

        [TestMethod]
        public void Plugin_Full_Training_Game_Matches_Direct_Path()
        {
            // Полная партия с обучением на одинаковых весах, Epsilon = 0:
            // выбор хода, кодировки и обучающие шаги идентичны,
            // поэтому loss и финальные веса совпадают бит-в-бит.
            //
            // Correction = Off — узкий тест без буфера критичных семплов;
            // эквивалентность с полным режимом коррекции (сидированная
            // подмесь TrainMix) покрывает
            // CriticalBufferSeedTests.Plugin_Path_Full_Correction_Matches_Direct_Path.
            var direct = CreateRefPlayer();
            direct.Correction = AiPlayer.CorrectionMode.Off;

            var viaPlugin = CreateRefPlayer();
            viaPlugin.Correction = AiPlayer.CorrectionMode.Off;
            viaPlugin.MovePlugin = new GradeMainNetworkPlugin(viaPlugin.Network);

            var directResult = GameSession.PlayOneGame(direct, 9, 5);
            var pluginResult = GameSession.PlayOneGame(viaPlugin, 9, 5);

            Assert.AreEqual(directResult.Winner, pluginResult.Winner);
            Assert.AreEqual(directResult.Moves, pluginResult.Moves);
            Assert.AreEqual(
                directResult.AverageLoss, pluginResult.AverageLoss, 0.0,
                "Loss партии через плагин должен совпадать с прямым путём бит-в-бит");

            for (int layer = 0; layer < direct.Network.LayerCount; layer++)
            {
                var d = direct.Network.GetLayer(layer);
                var p = viaPlugin.Network.GetLayer(layer);

                for (int r = 0; r < d.OutputSize; r++)
                    CollectionAssert.AreEqual(
                        d.W[r], p.W[r],
                        $"Веса слоя {layer}, строки {r} разошлись");

                CollectionAssert.AreEqual(d.B, p.B, $"Смещения слоя {layer} разошлись");
            }
        }

        [TestMethod]
        public void TrainingPlugin_Exposes_Evaluate_And_Encode()
        {
            var ai = CreateRefPlayer();
            var plugin = new GradeMainNetworkPlugin(ai.Network);
            Assert.IsInstanceOfType(plugin, typeof(IGamePlugin));

            var board = CreateBoard(
                new[] { (4, 4), (4, 5), (4, 6) },
                new[] { (3, 4), (3, 5) });
            var field = Playfield.From(board, CellState.X);

            Assert.AreEqual(4, plugin.TrainingStateCount);

            // Кодировка из плагина == кодировка прямого пути (x=столбец, y=строка).
            for (int ori = 0; ori < 4; ori++)
            {
                CollectionAssert.AreEqual(
                    ai.EncodeState(board, 2, 3, CellState.X, ori),
                    plugin.EncodeState(field, x: 3, y: 2, orientation: ori));
            }

            // Оценка через плагин == EvaluateMove прямого пути.
            Assert.AreEqual(
                ai.EvaluateMove(board, 2, 3, CellState.X),
                plugin.EvaluateMove(field, x: 3, y: 2),
                1e-12);

            // Выход за диапазон ориентаций — ошибка контракта.
            Assert.ThrowsException<ArgumentOutOfRangeException>(
                () => plugin.EncodeState(field, 3, 2, 4));
        }

        // === Сеть обучает именно плагин ===

        [TestMethod]
        public void LearnFromGame_Trains_Plugin_Network_Not_Player_Field()
        {
            // Плагин владеет ОТДЕЛЬНОЙ сетью (копия весов игрока).
            // После обучения по записи партии (чистый контракт
            // IGamePlugin.LearnFromGame) измениться должна сеть плагина,
            // а сеть AiPlayer (его «поле») — остаться нетронутой:
            // значит обучение действительно идёт через контракт плагина.
            var ai = CreateRefPlayer();

            var pluginNetwork = AiPlayer.CreateFresh(42).Network; // те же веса
            var plugin = new GradeMainNetworkPlugin(pluginNetwork);
            ai.MovePlugin = plugin;

            var board = CreateBoard(
                new[] { (4, 4), (4, 5), (4, 6) },
                new[] { (3, 4), (3, 5) });

            // Один обучающий пример — нейтральная запись партии:
            // позиция до хода + клетка семпла (подсказки движка).
            var transcript = new GameTranscript(9, 9, 5);
            transcript.AddMove(new TranscriptMove
            {
                Field = Playfield.From(board, CellState.X),
                Player = CellState.X,
                X = 3,
                Y = 2,
                Sample = new TranscriptSample
                {
                    X = 3,
                    Y = 2,
                    Criticality = 0.5,
                    Weight = 1.0,
                    IsForcedCorrection = false,
                    IsCritical = false
                }
            });
            transcript.Complete(CellState.X);

            double loss = plugin.LearnFromGame(transcript);

            Assert.IsTrue(loss > 0, "Обучающий шаг должен дать ненулевой loss");
            Assert.AreEqual(1, plugin.TrainingSettings.EpisodesTrained);

            // Сеть плагина сдвинулась.
            var before = AiPlayer.CreateFresh(42).Network.GetLayer(0);
            var after = pluginNetwork.GetLayer(0);
            bool pluginChanged = false;
            for (int r = 0; r < after.OutputSize && !pluginChanged; r++)
                for (int c = 0; c < after.InputSize && !pluginChanged; c++)
                    if (before.W[r][c] != after.W[r][c]) pluginChanged = true;
            Assert.IsTrue(pluginChanged, "Веса сети плагина должны измениться");

            // Сеть-«поле» AiPlayer не изменилась — её обучали не напрямую.
            var playerLayer = ai.Network.GetLayer(0);
            for (int r = 0; r < playerLayer.OutputSize; r++)
                CollectionAssert.AreEqual(before.W[r], playerLayer.W[r],
                    "AiPlayer.Network не должна обучаться, когда есть обучающий плагин");
            CollectionAssert.AreEqual(before.B, playerLayer.B);
        }
    }
}
