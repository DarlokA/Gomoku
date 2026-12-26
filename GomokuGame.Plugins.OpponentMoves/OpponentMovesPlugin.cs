using System;
using GomokuGame.AI;
using GomokuGame.AI.Plugins;
using GomokuGame.AI.Training;
using GomokuGame.Models;

namespace GomokuGame.Plugins.OpponentMoves
{
    /// <summary>
    /// Режим H (OpponentMoves): самостоятельный плагин со своей Q-сетью
    /// «вся доска 9×9 → 81 оценка клетки» (та же архитектура, что у плагина G).
    ///
    /// Поле произвольного размера обходится окнами 9×9 (см. <see cref="QBoardEncoder"/>,
    /// <see cref="QBoardSearch"/>): для 9×9 это одна доска, для большего/меньшего поля —
    /// окно с центром на клетке (прижатое к границам; клетки вне поля — стена).
    /// ObserveMove кодирует такое же окно вокруг клетки хода.
    ///
    /// Идея: сеть учится на ходах сильного противника. Ход противника
    /// считается правильным: позиция ДО хода (Playfield уже закодирован
    /// со стороны ходившего) оценивается сетью, и клетка этого хода получает
    /// цель OpponentMoveValue (по умолчанию 1.0). Остальные клетки не имеют
    /// смысла — их цель равна текущему выходу сети (нулевой градиент).
    ///
    /// Обучение ОНЛАЙН: движок вызывает <see cref="ObserveMove"/> после каждого
    /// хода — в партии против оппонента после хода соперника (перед нашим
    /// ходом), в self-play после каждого хода. Случайные (ε-greedy) ходы
    /// пропускаются. <see cref="LearnFromGame"/> завершает эпизод (средний
    /// loss партии) и повторно не обучает.
    ///
    /// Выбор хода: прямой проход сети по всей доске, обход клеток row-major
    /// (сверху вниз, слева направо), занятые клетки маскируются, берётся
    /// строгий argmax (при равенстве — первая клетка обхода).
    /// </summary>
    public sealed class OpponentMovesPlugin : IGamePlugin, ITrainingPlugin
    {
        private readonly NeuralNetwork _network;
        private readonly bool _useRotatingEvaluation;

        private double _lossSum;
        private int _trainedMoves;

        public OpponentMovesPlugin(
            NeuralNetwork network,
            bool useRotatingEvaluation = false,
            CriticalSampleBuffer? criticalBuffer = null)
        {
            _network = network ?? throw new ArgumentNullException(nameof(network));
            _useRotatingEvaluation = useRotatingEvaluation;

            TrainingSettings = new TrainingRunSettings
            {
                Mode = AiPlayer.LearningMode.OpponentMoves,
                Buffer = criticalBuffer ?? new CriticalSampleBuffer()
            };
        }

        public TrainingRunSettings TrainingSettings { get; }

        public CriticalSampleBuffer CriticalBuffer => TrainingSettings.Buffer;

        /// <summary>Читаемое имя плагина (для логов и диагностики).</summary>
        public string Name => _useRotatingEvaluation
            ? OpponentMovesDescriptor.PluginName + " (Q, ротация)"
            : OpponentMovesDescriptor.PluginName + " (Q)";

        /// <summary>Всего онлайн-шагов обучения с момента создания плагина.</summary>
        public long TotalTrainedMoves { get; private set; }

        public PluginMove? ChooseMove(Playfield field)
        {
            if (field == null) throw new ArgumentNullException(nameof(field));

            var best = QBoardSearch.ChooseMove(_network, field);
            return best?.Move;
        }

        /// <summary>
        /// Онлайн-обучение на сыгранном ходе: позиция ДО хода со стороны
        /// ходившего → цель на клетке хода = OpponentMoveValue (ход считается
        /// правильным), остальные выходы — нулевой градиент.
        /// Случайные (ε-greedy) ходы не обучаются.
        /// </summary>
        public void ObserveMove(TranscriptMove move)
        {
            if (move == null) throw new ArgumentNullException(nameof(move));

            if (move.IsRandom) return;

            // Окно 9×9 с центром на клетке хода (для поля 9×9 — вся доска).
            var field = move.Field;
            var (originX, originY) = QBoardEncoder.WindowOrigin(
                move.X, move.Y, field.Width, field.Height);
            var state = QBoardEncoder.EncodeWindow(field, originX, originY);
            int chosenIndex = QBoardEncoder.WindowCellIndex(
                move.X, move.Y, originX, originY);
            var y = _network.Forward(state);

            // Остальные клетки не имеют смысла: цель = текущий выход сети.
            var targets = (double[])y.Clone();
            targets[chosenIndex] = TrainingSettings.OpponentMoveValue;

            double lr = TrainingSettings.LearningRate;
            _lossSum += _network.TrainOnExample(state, targets, lr);
            _trainedMoves++;
            TotalTrainedMoves++;
        }

        public double LearnFromGame(GameTranscript game)
        {
            if (game == null) throw new ArgumentNullException(nameof(game));

            // Онлайн-обучение уже прошло в ObserveMove: здесь только
            // завершение эпизода и статистика партии.
            double averageLoss = _trainedMoves > 0 ? _lossSum / _trainedMoves : 0.0;
            _lossSum = 0.0;
            _trainedMoves = 0;

            TrainingSettings.LastAverageLoss = averageLoss;
            TrainingSettings.EpisodesTrained++;
            TrainingSettings.OnEpisodeCompleted?.Invoke();
            return averageLoss;
        }
    }
}
