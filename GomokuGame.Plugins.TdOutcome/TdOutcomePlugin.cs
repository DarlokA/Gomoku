using System;
using System.Collections.Generic;
using GomokuGame.AI;
using GomokuGame.AI.Plugins;
using GomokuGame.AI.Training;
using GomokuGame.AI.Training.Targets;
using GomokuGame.Models;

namespace GomokuGame.Plugins.TdOutcome
{
    /// <summary>
    /// Режим G (TdOutcome): самостоятельный плагин со своей Q-сетью
    /// «вся доска 9×9 → 81 Q-значение (по клетке)».
    ///
    /// Выбор хода: прямой проход сети по всей доске, обход клеток row-major
    /// (сверху вниз, слева направо), занятые клетки маскируются, берётся строгий
    /// argmax (при равенстве — первая клетка обхода).
    ///
    /// Обучение (TD-цель, <see cref="TdOutcomeTarget"/>): терминальный ход — по
    /// исходу партии (1.0/0.0/0.5), промежуточный — V_t = 0.5 + γ·(V_{t+1} − 0.5)
    /// (negamax, если следующий ход другого игрока), α-демпфирование 0.3.
    /// Случайные ε-greedy ходы не обучаются, bootstrap на них обрывается.
    /// Обновляется только выход выбранной клетки; остальные выходы — без градиента.
    /// </summary>
    public sealed class TdOutcomePlugin : IGamePlugin, ITrainingPlugin, IMoveValueSource
    {
        private readonly NeuralNetwork _network;
        private readonly bool _useRotatingEvaluation;

        public TdOutcomePlugin(
            NeuralNetwork network,
            bool useRotatingEvaluation = false,
            CriticalSampleBuffer? criticalBuffer = null)
        {
            _network = network ?? throw new ArgumentNullException(nameof(network));
            _useRotatingEvaluation = useRotatingEvaluation;

            TrainingSettings = new TrainingRunSettings
            {
                Mode = AiPlayer.LearningMode.TdOutcome,
                Discount = TdOutcomeTarget.GammaDefault,
                Buffer = criticalBuffer ?? new CriticalSampleBuffer()
            };
        }

        public TrainingRunSettings TrainingSettings { get; }

        public CriticalSampleBuffer CriticalBuffer => TrainingSettings.Buffer;

        /// <summary>Читаемое имя плагина (для логов и диагностики).</summary>
        public string Name => _useRotatingEvaluation
            ? TdOutcomeDescriptor.PluginName + " (Q, ротация)"
            : TdOutcomeDescriptor.PluginName + " (Q)";

        /// <summary>Оценка сети для клетки, выбранной последним ChooseMove.</summary>
        public double LastMoveValue { get; private set; }

        public PluginMove? ChooseMove(Playfield field)
        {
            if (field == null) throw new ArgumentNullException(nameof(field));

            if (field.Width != QBoardEncoder.BoardSize
                || field.Height != QBoardEncoder.BoardSize)
            {
                throw new FormatException(
                    $"Плагин TdOutcome рассчитан на поле " +
                    $"{QBoardEncoder.BoardSize}×{QBoardEncoder.BoardSize}, " +
                    $"а получено {field.Width}×{field.Height}.");
            }

            var input = QBoardEncoder.Encode(field);
            var output = _network.ForwardStateless(input);

            PluginMove? best = null;
            double bestValue = double.NegativeInfinity;

            // Обход доски row-major; занятые клетки маскируются.
            for (int y = 0; y < field.Height; y++)
            {
                for (int x = 0; x < field.Width; x++)
                {
                    if (field.CellAt(x, y) != PlayfieldCell.Empty)
                        continue;

                    double q = output[QBoardEncoder.CellIndex(x, y)];
                    if (q > bestValue)
                    {
                        bestValue = q;
                        best = new PluginMove(x, y);
                    }
                }
            }

            LastMoveValue = best != null ? bestValue : 0.0;
            return best;
        }

        public double LearnFromGame(GameTranscript game)
        {
            if (game == null) throw new ArgumentNullException(nameof(game));

            if (game.Width != QBoardEncoder.BoardSize
                || game.Height != QBoardEncoder.BoardSize)
            {
                throw new FormatException(
                    $"Плагин TdOutcome рассчитан на поле " +
                    $"{QBoardEncoder.BoardSize}×{QBoardEncoder.BoardSize}, " +
                    $"а получено {game.Width}×{game.Height}.");
            }

            var history = BuildHistory(game);

            double gamma = TrainingSettings.Discount;
            double lr = TrainingSettings.LearningRate;

            double totalLoss = 0.0;
            int trained = 0;

            for (int i = 0; i < history.Count; i++)
            {
                var move = history[i];

                // Случайный ход ε-greedy не обучается (и не имеет оценки сети).
                if (move.IsRandom) continue;

                var next = i + 1 < history.Count ? history[i + 1] : null;
                double v = TdOutcomeTarget.ComputeV(
                    move, next, game.Winner, gamma);

                var y = _network.Forward(move.State);
                int chosenIndex = QBoardEncoder.CellIndex(move.Col, move.Row);
                double targetValue = TdOutcomeTarget.ApplyDamping(
                    y[chosenIndex], v);

                // Остальные выходы — равны текущему выходу сети (нулевой градиент).
                var targets = (double[])y.Clone();
                targets[chosenIndex] = targetValue;

                double weight = move.CriticalityWeight;
                totalLoss += _network.TrainOnExample(
                    move.State, targets, lr * weight);
                trained++;
            }

            double averageLoss = trained > 0 ? totalLoss / trained : 0.0;
            TrainingSettings.LastAverageLoss = averageLoss;
            TrainingSettings.EpisodesTrained++;
            TrainingSettings.OnEpisodeCompleted?.Invoke();
            return averageLoss;
        }

        /// <summary>
        /// История обучения из записи партии: только ходы с семплом
        /// (случайные ходы в fixed/opponent-ветке тоже попадают сюда с IsRandom = true).
        /// </summary>
        private static List<MoveRecord> BuildHistory(GameTranscript game)
        {
            var history = new List<MoveRecord>(game.Moves.Count);

            foreach (var move in game.Moves)
            {
                var sample = move.Sample;
                if (sample == null) continue;

                var state = QBoardEncoder.Encode(move.Field);

                history.Add(new MoveRecord(
                    state,
                    sample.Y,
                    sample.X,
                    move.Player)
                {
                    Criticality = sample.Criticality,
                    CriticalityWeight = sample.Weight,
                    IsForcedCorrection = sample.IsForcedCorrection,
                    IsCritical = sample.IsCritical,
                    NetworkValue = sample.NetworkValue,
                    IsRandom = sample.IsRandom
                });
            }

            return history;
        }
    }
}
