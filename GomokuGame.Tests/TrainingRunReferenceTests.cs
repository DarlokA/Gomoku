using System;
using System.Collections.Generic;
using GomokuGame.AI;
using GomokuGame.AI.Plugins;
using GomokuGame.Models;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace GomokuGame.Tests
{
    /// <summary>
    /// Эталон обучения: три партии подряд на дефолтной конфигурации
    /// (Correction = Full, Epsilon = 0.3 — то есть в прогоне есть и
    /// ε-greedy случайные ходы, и форсированные коррекции, и подмесь
    /// буфера критичных семплов).
    ///
    /// Значения сняты ДО рефакторинга в плагинную архитектуру на коммите
    /// e1a826a наблюдателем, который не менял ход вычислений.
    ///
    /// Прежний эталон (<see cref="CriticalBufferSeedTests"/>) сравнивал loss
    /// последней партии и веса после всей серии. Здесь замеры зафиксированы
    /// после КАЖДОЙ партии: если поведение разойдётся, будет видно, на какой
    /// именно партии это произошло.
    ///
    /// Конфигурация прогона (<c>AiPlayer.CreateFresh(42)</c>, доска 9×9, win 5):
    ///   LearningRate 0.01, Epsilon 0.3 (min 0.02, decay 0.995),
    ///   Mode DiscountedWithShaping (C), Correction Full,
    ///   Discount 0.9, AttackWeight 0.4, DefenseWeight 0.6,
    ///   UseRotatingEvaluation false,
    ///   сид сети 42, сид буфера критичных семплов 42 ^ 0x5EED = 24263.
    /// </summary>
    [TestClass]
    public class TrainingRunReferenceTests
    {
        private const int Seed = 42;
        private const int BoardSize = 9;
        private const int WinLength = 5;

        /// <summary>Контрольная сумма весов и смещений свежей сети CreateFresh(42).</summary>
        private const string InitialChecksum = "7c6677c036f2fd63";

        /// <summary>
        /// Ожидание после каждой партии: победитель, число ходов, loss партии,
        /// контрольная сумма весов, размер буфера, epsilon после decay, номер эпизода.
        /// </summary>
        private static readonly (CellState Winner, int Moves, double Loss, string Checksum,
            int BufferSize, double Epsilon, int Episodes)[] Expected =
        {
            (CellState.X, 81, 0.022741031890574186, "756a86ded86c58c6", 36, 0.2985, 1),
            (CellState.X, 39, 0.10599635091661924, "66dfe9735df6548e", 26, 0.2970075, 2),
            (CellState.O, 50, 0.038368707655155626, "40b1bd120096f835", 33, 0.29552246249999997, 3),
        };

        /// <summary>
        /// Фактически сыгранные ходы каждой партии, формат «игрок:строка,столбец».
        /// </summary>
        private static readonly string[] ExpectedPlayed =
        {
            "X:3,2 O:4,2 X:1,0 O:3,4 X:4,4 O:5,7 X:3,5 O:3,3 " +
            "X:2,4 O:3,0 X:1,4 O:4,5 X:1,2 O:2,2 X:8,2 O:5,4 " +
            "X:3,1 O:2,3 X:4,3 O:5,3 X:2,0 O:4,1 X:0,2 O:3,6 " +
            "X:8,3 O:1,7 X:4,6 O:5,5 X:5,2 O:7,0 X:2,1 O:6,1 " +
            "X:2,5 O:2,6 X:2,7 O:6,3 X:3,7 O:1,3 X:6,5 O:4,8 " +
            "X:3,8 O:4,0 X:5,8 O:7,3 X:4,7 O:7,1 X:2,8 O:0,5 " +
            "X:1,5 O:0,8 X:5,0 O:7,4 X:5,1 O:6,7 X:8,6 O:6,2 " +
            "X:8,4 O:0,1 X:1,1 O:1,6 X:0,7 O:1,8 X:0,4 O:8,8 " +
            "X:5,6 O:7,7 X:8,0 O:7,5 X:7,6 O:8,5 X:7,2 O:7,8 " +
            "X:6,0 O:8,1 X:0,3 O:0,0 X:6,8 O:0,6 X:8,7 O:6,4 " +
            "X:6,6",

            "X:2,1 O:3,1 X:2,0 O:1,1 X:1,3 O:3,0 X:0,6 O:2,2 " +
            "X:6,1 O:2,3 X:5,6 O:6,6 X:6,4 O:6,7 X:2,8 O:1,6 " +
            "X:4,6 O:3,2 X:3,8 O:6,3 X:1,0 O:6,5 X:5,5 O:3,3 " +
            "X:6,0 O:8,0 X:5,7 O:1,7 X:6,2 O:7,5 X:8,6 O:0,2 " +
            "X:2,6 O:3,7 X:5,0 O:1,4 X:5,3 O:7,7 X:5,4",

            "X:2,1 O:3,1 X:7,6 O:2,3 X:2,2 O:1,4 X:1,3 O:3,2 " +
            "X:5,6 O:5,0 X:7,3 O:6,1 X:6,6 O:1,0 X:2,0 O:0,3 " +
            "X:3,6 O:6,0 X:1,1 O:6,3 X:2,7 O:1,5 X:3,7 O:2,4 " +
            "X:5,1 O:2,5 X:1,2 O:1,6 X:2,6 O:7,7 X:4,1 O:6,2 " +
            "X:6,5 O:3,0 X:8,7 O:1,7 X:7,0 O:5,3 X:8,6 O:5,4 " +
            "X:0,2 O:5,2 X:2,8 O:0,0 X:4,5 O:4,6 X:5,5 O:5,7 " +
            "X:8,5 O:6,4",
        };

        private static AiPlayer CreateRefPlayer() => AiPlayer.CreateFresh(Seed);

        private static void AssertGame(int game, GameResult result, AiPlayer ai)
        {
            var exp = Expected[game];
            string ctx = $"Партия {game}";

            Assert.AreEqual(exp.Winner, result.Winner, $"{ctx}: победитель");
            Assert.AreEqual(exp.Moves, result.Moves, $"{ctx}: число ходов");
            Assert.AreEqual(exp.Loss, result.AverageLoss, 0.0, $"{ctx}: loss");
            Assert.AreEqual(exp.Checksum, ReferenceHash.WeightsChecksum(ai.Network),
                $"{ctx}: контрольная сумма весов и смещений");
            Assert.AreEqual(exp.BufferSize, ai.CriticalBuffer.BufferSize, $"{ctx}: размер буфера");
            Assert.AreEqual(exp.Epsilon, ai.Epsilon, 0.0, $"{ctx}: epsilon после decay");
            Assert.AreEqual(exp.Episodes, ai.EpisodesTrained, $"{ctx}: номер эпизода");
        }

        [TestMethod]
        public void Golden_ThreeGames_DirectPath_Matches_Reference()
        {
            var ai = CreateRefPlayer();

            Assert.AreEqual(InitialChecksum, ReferenceHash.WeightsChecksum(ai.Network),
                "Исходные веса сети до обучения");

            for (int game = 0; game < Expected.Length; game++)
            {
                var result = GameSession.PlayOneGame(ai, BoardSize, WinLength);
                AssertGame(game, result, ai);
            }
        }

        [TestMethod]
        public void Golden_ThreeGames_PluginPath_Matches_Reference()
        {
            // Тот же прогон через плагин обязан дать те же замеры после каждой партии,
            // а не только совпасть финальными весами.
            // Буфер — тот же, что у игрока (сид seed ^ 0x5EED), иначе порядок
            // подмеси TrainMix не совпадёт с эталоном.
            var ai = CreateRefPlayer();
            ai.MovePlugin = new GradeMainNetworkPlugin(
                ai.Network, criticalBuffer: ai.CriticalBuffer);

            Assert.AreEqual(InitialChecksum, ReferenceHash.WeightsChecksum(ai.Network),
                "Исходные веса сети до обучения");

            for (int game = 0; game < Expected.Length; game++)
            {
                var result = GameSession.PlayOneGame(ai, BoardSize, WinLength);
                AssertGame(game, result, ai);
            }
        }

        [TestMethod]
        public void Golden_ThreeGames_Transcript_LearningPath_Matches_Reference()
        {
            // Тренировка по записи партии: плагин сам восстанавливает историю
            // из GameTranscript и ведёт общий цикл обучения своими параметрами.
            // Обязан дать те же веса, loss и буфер, что и эталон.

            // Эталонный прогон: партии играются прямым путём, у каждой партии
            // остаётся нейтральная запись.
            var reference = CreateRefPlayer();
            var transcripts = new List<GameTranscript>();

            for (int game = 0; game < Expected.Length; game++)
            {
                var result = GameSession.PlayOneGame(reference, BoardSize, WinLength);
                transcripts.Add(result.Transcript);
            }

            // Ученик: свежая сеть того же сида, обучение — только по транскриптам.
            // Буфер — тот, что сидирован в CreateFresh (seed ^ 0x5EED), чтобы
            // порядок подмеси совпал с эталоном.
            var learner = CreateRefPlayer();
            var plugin = new GradeMainNetworkPlugin(
                learner.Network, criticalBuffer: learner.CriticalBuffer);

            Assert.AreEqual(InitialChecksum, ReferenceHash.WeightsChecksum(learner.Network),
                "Исходные веса сети ученика до обучения");

            for (int game = 0; game < Expected.Length; game++)
            {
                var exp = Expected[game];

                double loss = plugin.LearnFromGame(transcripts[game]);
                string ctx = $"Партия {game} (путь транскрипта)";

                Assert.AreEqual(exp.Loss, loss, 0.0, $"{ctx}: loss");
                Assert.AreEqual(exp.Checksum, ReferenceHash.WeightsChecksum(learner.Network),
                    $"{ctx}: контрольная сумма весов и смещений");
                Assert.AreEqual(exp.BufferSize, learner.CriticalBuffer.BufferSize,
                    $"{ctx}: размер буфера");
                Assert.AreEqual(exp.Episodes, plugin.TrainingSettings.EpisodesTrained,
                    $"{ctx}: номер эпизода");
            }
        }

        [TestMethod]
        public void Plugin_Path_PlayOneGame_Does_Not_Encode_States()
        {
            // Шаг 2: когда подключён обучающий плагин, движок НЕ кодирует
            // обучающие состояния и не заполняет старую историю MoveRecord —
            // всё обучение идёт по нейтральной записи партии.
            var ai = CreateRefPlayer();
            ai.MovePlugin = new GradeMainNetworkPlugin(
                ai.Network, criticalBuffer: ai.CriticalBuffer);

            var result = GameSession.PlayOneGame(ai, BoardSize, WinLength);

            Assert.AreEqual(0, ai.HistoryCount,
                "В plugin-пути движок не должен заполнять старую историю MoveRecord");
            Assert.IsTrue(result.Transcript.Moves.Count > 0,
                "Но запись партии при этом заполнена");
            Assert.IsTrue(result.AverageLoss > 0,
                "И сеть реально обучилась (ненулевой loss)");
        }

        [TestMethod]
        public void Direct_Path_PlayOneGame_Still_Uses_Legacy_History()
        {
            // Без плагина прежний путь сохраняется: история MoveRecord заполняется.
            var ai = CreateRefPlayer();

            GameSession.PlayOneGame(ai, BoardSize, WinLength);

            // После LearnFromGame история очищается, но EpisodesTrained вырос —
            // значит цикл прошёл по старому пути с историей.
            Assert.AreEqual(1, ai.EpisodesTrained);
        }

        [TestMethod]
        public void Golden_ThreeGames_Transcript_Reproduces_Played_Moves()
        {
            var ai = CreateRefPlayer();

            for (int game = 0; game < Expected.Length; game++)
            {
                var result = GameSession.PlayOneGame(ai, BoardSize, WinLength);

                var actual = new List<string>();
                foreach (var move in result.Transcript.Moves)
                    actual.Add($"{move.Player}:{move.Y},{move.X}"); // эталон — «строка,столбец»

                CollectionAssert.AreEqual(
                    ExpectedPlayed[game].Split(' '), actual,
                    $"Партия {game}: ходы из записи партии не совпадают с эталоном");
            }
        }
    }
}
