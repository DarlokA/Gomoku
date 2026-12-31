using System;
using System.Collections.Generic;
using GomokuGame.AI;
using GomokuGame.AI.Plugins;
using GomokuGame.AI.Training;
using GomokuGame.GradeMainCore;
using GomokuGame.Models;
using GradeMainEncoder = GomokuGame.AI.Training.GradeMain.StateEncoder;

namespace GomokuGame.Plugins.WinnerMoves
{
    /// <summary>
    /// Плагин H (WinnerMoves): GradeMain-сеть «окно 9×9×4 вокруг клетки-кандидата → вес хода».
    ///
    /// Обучение оффлайн, по завершении партии (контрастные цели):
    /// - <see cref="ObserveMove"/> копит все неслучайные ходы партии, ничего не обучая;
    /// - положительные примеры — ходы победителя с линейным градиентом цели: первый ход
    ///   победителя → <see cref="NeutralValue"/> (0.5), последний →
    ///   <see cref="TrainingRunSettings.WinnerMoveValue"/> (по умолчанию 1.0);
    /// - отрицательные примеры → <see cref="NegativeValue"/> (0.0): ходы проигравшего и
    ///   <see cref="NegativeSamplesPerMove"/> случайных не-выбранных свободных клеток на
    ///   каждую позицию хода победителя.
    ///   При ничьей обучения нет; при своей победе обучаются свои ходы, при чужой — ходы
    ///   соперника (сеть всегда смотрит на поле с точки зрения ходящего).
    /// </summary>
    public sealed class WinnerMovesPlugin : IGamePlugin, ITrainingPlugin
    {
        /// <summary>Цель первого хода победителя (нейтральная оценка).</summary>
        public const double NeutralValue = 0.5;

        /// <summary>Цель отрицательного примера: ход проигравшего / не-выбранная свободная клетка.</summary>
        public const double NegativeValue = 0.0;

        /// <summary>Сколько случайных свободных клеток (кроме выбранной) добавлять
        /// отрицательными к позиции каждого хода победителя.</summary>
        public const int NegativeSamplesPerMove = 2;

        /// <summary>Число ориентаций GradeMain-энкодера (гориз, верт, две диагонали).</summary>
        private const int OrientationCount = 4;

        private readonly NeuralNetwork _network;
        private readonly bool _useRotatingEvaluation;
        private readonly List<TranscriptMove> _pending = new();

        /// <summary>Детерминированный RNG для выбора отрицательных клеток (воспроизводимость тестов).</summary>
        private readonly Random _negativeRng = new(12345);

        /// <param name="network">Сеть с входом 324 (окно 9×9×4) и одним выходом.</param>
        /// <param name="useRotatingEvaluation">TTA: усреднение оценки по 4 ориентациям.</param>
        /// <param name="criticalBuffer">Внешний буфер критических семплов (для эквивалентности игроку).</param>
        public WinnerMovesPlugin(
            NeuralNetwork network,
            bool useRotatingEvaluation = false,
            CriticalSampleBuffer? criticalBuffer = null)
        {
            if (network == null)
                throw new ArgumentNullException(nameof(network));

            if (network.InputSize != GradeMainEncoder.InputSize)
                throw new ArgumentException(
                    $"Плагин ожидает сеть с входом {GradeMainEncoder.InputSize} " +
                    $"(окно {GradeMainEncoder.WindowSize}×{GradeMainEncoder.WindowSize} " +
                    $"x {GradeMainEncoder.Channels} канала), " +
                    $"получена сеть с входом {network.InputSize}.",
                    nameof(network));

            if (network.OutputSize != 1)
                throw new ArgumentException(
                    $"Плагин ожидает один числовой выход, " +
                    $"получено выходов: {network.OutputSize}.",
                    nameof(network));

            _network = network;
            _useRotatingEvaluation = useRotatingEvaluation;

            TrainingSettings = new TrainingRunSettings
            {
                Mode = AiPlayer.LearningMode.WinnerMoves,
                Buffer = criticalBuffer ?? new CriticalSampleBuffer()
            };
        }

        /// <summary>Параметры и состояние обучения плагина.</summary>
        public TrainingRunSettings TrainingSettings { get; }

        /// <summary>Буфер критических семплов, в который плагин кладёт редкие позиции.</summary>
        public CriticalSampleBuffer CriticalBuffer => TrainingSettings.Buffer;

        public string Name => _useRotatingEvaluation
            ? WinnerMovesDescriptor.PluginName + " (GradeMain, TTA)"
            : WinnerMovesDescriptor.PluginName + " (GradeMain)";

        /// <summary>Сколько ходов победителя обучено за всё время.</summary>
        public long TotalTrainedMoves { get; private set; }

        /// <summary>
        /// Выбор хода: обход свободных клеток GradeMain, оценка окном 9×9×4 вокруг клетки,
        /// строгий argmax (первый максимум выигрывает).
        /// </summary>
        public PluginMove? ChooseMove(Playfield field)
        {
            if (field == null)
                throw new ArgumentNullException(nameof(field));

            return GradeMainBoard.ChooseMove(_network, field, _useRotatingEvaluation);
        }

        /// <summary>
        /// Копит ход партии для обучения по её завершении. Случайные ходы пропускаются.
        /// </summary>
        public void ObserveMove(TranscriptMove move)
        {
            if (move == null)
                throw new ArgumentNullException(nameof(move));

            if (move.IsRandom)
                return;

            _pending.Add(move);
        }

        /// <summary>
        /// Обучение по завершении партии (контрастные цели):
        /// - ходы победителя — положительные примеры, цель линейно растёт от 0.5 (первый ход)
        ///   до WinnerMoveValue (последний ход);
        /// - ходы проигравшего — отрицательные примеры, цель <see cref="NegativeValue"/> (0.0);
        /// - на каждую позицию хода победителя — ещё <see cref="NegativeSamplesPerMove"/>
        ///   случайных не-выбранных свободных клеток с целью 0.0 (клетка самого хода исключается).
        /// При ничьей обучения нет. TotalTrainedMoves считает только ходы победителя.
        /// </summary>
        public double LearnFromGame(GameTranscript game)
        {
            if (game == null)
                throw new ArgumentNullException(nameof(game));

            var winner = game.Winner;

            var winnerMoves = new List<TranscriptMove>();
            var loserMoves = new List<TranscriptMove>();
            foreach (var move in _pending)
            {
                if (move.IsRandom)
                    continue;
                if (move.Player == winner)
                    winnerMoves.Add(move);
                else
                    loserMoves.Add(move);
            }

            _pending.Clear();

            double totalLoss = 0.0;
            int examples = 0;
            int n = winnerMoves.Count;

            // Ничья — не обучаем ничему (ни положительным, ни отрицательным примерам).
            if (winner == CellState.Empty)
            {
                double avgLoss = examples > 0 ? totalLoss / examples : 0.0;
                TrainingSettings.LastAverageLoss = avgLoss;
                TrainingSettings.EpisodesTrained++;
                TrainingSettings.OnEpisodeCompleted?.Invoke();
                return avgLoss;
            }

            double neutral = NeutralValue;
            double final = TrainingSettings.WinnerMoveValue;
            double lr = TrainingSettings.LearningRate;

            // Положительные примеры: ходы победителя с линейным градиентом цели.
            for (int k = 0; k < n; k++)
            {
                // n = 1: единственный ход — последний (цель = WinnerMoveValue).
                double w = n == 1 ? 1.0 : (double)k / (n - 1);
                double target = neutral + (final - neutral) * w;

                var move = winnerMoves[k];
                var board = GradeMainBoard.ToGameBoard(move.Field);

                // GradeMain-энкодер: 4 ориентации одной позиции (семпл убран с доски,
                // центр окна — клетка хода, «свои» = ходящий).
                for (int orientation = 0; orientation < OrientationCount; orientation++)
                {
                    var state = GradeMainEncoder.Encode(
                        board, move.Y, move.X, CellState.Own, orientation);
                    totalLoss += _network.TrainOnExample(state, new[] { target }, lr);
                    examples++;
                }

                // Отрицательные примеры: K случайных не-выбранных свободных клеток
                // на позиции этого хода (клетка самого хода исключается).
                foreach (var (nx, ny) in PickNegativeCells(move))
                {
                    for (int orientation = 0; orientation < OrientationCount; orientation++)
                    {
                        var state = GradeMainEncoder.Encode(
                            board, ny, nx, CellState.Own, orientation);
                        totalLoss += _network.TrainOnExample(state, new[] { NegativeValue }, lr);
                        examples++;
                    }
                }
            }

            // Отрицательные примеры: ходы проигравшего (перспектива проигравшего, Own = он).
            foreach (var move in loserMoves)
            {
                var board = GradeMainBoard.ToGameBoard(move.Field);
                for (int orientation = 0; orientation < OrientationCount; orientation++)
                {
                    var state = GradeMainEncoder.Encode(
                        board, move.Y, move.X, CellState.Own, orientation);
                    totalLoss += _network.TrainOnExample(state, new[] { NegativeValue }, lr);
                    examples++;
                }
            }

            TotalTrainedMoves += n;

            double averageLoss = examples > 0 ? totalLoss / examples : 0.0;
            TrainingSettings.LastAverageLoss = averageLoss;
            TrainingSettings.EpisodesTrained++;
            TrainingSettings.OnEpisodeCompleted?.Invoke();
            return averageLoss;
        }

        /// <summary>
        /// До <see cref="NegativeSamplesPerMove"/> случайных свободных клеток поля,
        /// кроме клетки самого хода <paramref name="move"/>. Выбор детерминирован
        /// (_negativeRng), без повторов.
        /// </summary>
        private IEnumerable<(int X, int Y)> PickNegativeCells(TranscriptMove move)
        {
            var field = move.Field;
            var candidates = new List<(int X, int Y)>();
            for (int y = 0; y < field.Height; y++)
                for (int x = 0; x < field.Width; x++)
                {
                    if (field.CellAt(x, y) != PlayfieldCell.Empty)
                        continue;
                    if (x == move.X && y == move.Y)
                        continue;
                    candidates.Add((x, y));
                }

            // Перемешивание Фишера–Йетса на _negativeRng, берём первые K.
            int take = Math.Min(NegativeSamplesPerMove, candidates.Count);
            for (int i = 0; i < take; i++)
            {
                int j = i + _negativeRng.Next(candidates.Count - i);
                (candidates[i], candidates[j]) = (candidates[j], candidates[i]);
                yield return candidates[i];
            }
        }
    }
}
