using System;
using System.Collections.Generic;
using GomokuGame.AI;
using GomokuGame.AI.Plugins;
using GomokuGame.AI.Training;
using GomokuGame.Models;

namespace GomokuGame.Plugins.WinnerMoves
{
    /// <summary>
    /// Режим H (WinnerMoves): самостоятельный плагин со своей Q-сетью
    /// «вся доска 9×9 → 81 оценка клетки» (та же архитектура, что у плагина G).
    ///
    /// Поле произвольного размера обходится окнами 9×9 (см. <see cref="QBoardEncoder"/>,
    /// <see cref="QBoardSearch"/>): для 9×9 это одна доска, для большего/меньшего поля —
    /// окно с центром на клетке (прижатое к границам; клетки вне поля — стена).
    /// Обучение кодирует такое же окно вокруг клетки хода.
    ///
    /// Идея: сеть учится на ходах сильного противника — но только на ходах,
    /// которые привели к победе. Ход победителя считается правильным: позиция
    /// ДО хода (Playfield уже закодирован со стороны ходившего) оценивается сетью,
    /// и клетка этого хода получает цель, остальные клетки — текущий выход сети
    /// (нулевой градиент).
    ///
    /// Обучение по ЗАВЕРШЕНИЮ ПАРТИИ: <see cref="ObserveMove"/> только копит ходы
    /// партии (и свои, и соперника; случайные ε-greedy ходы пропускаются).
    /// <see cref="LearnFromGame"/> берёт накопленные ходы ПОБЕДИТЕЛЯ — и чужие
    /// (соперник выиграл), и свои (мы выиграли) — и обучает их с линейным градиентом
    /// цели: последний ход победителя получает WinnerMoveValue (по умолчанию 1.0),
    /// каждый предыдущий — меньше, первый ход получает нейтральное значение
    /// <see cref="NeutralValue"/> (0.5). При ничьей обучение не выполняется.
    ///
    /// Выбор хода: прямой проход сети по всей доске, обход клеток row-major
    /// (сверху вниз, слева направо), занятые клетки маскируются, берётся
    /// строгий argmax (при равенстве — первая клетка обхода).
    /// </summary>
    public sealed class WinnerMovesPlugin : IGamePlugin, ITrainingPlugin
    {
        /// <summary>Нейтральное значение цели у первого хода победителя (середина sigmoid Q-сети).</summary>
        public const double NeutralValue = 0.5;

        private readonly NeuralNetwork _network;
        private readonly bool _useRotatingEvaluation;

        // Ходы текущей партии, накопленные ObserveMove (уже без случайных).
        private readonly List<TranscriptMove> _pending = new();

        public WinnerMovesPlugin(
            NeuralNetwork network,
            bool useRotatingEvaluation = false,
            CriticalSampleBuffer? criticalBuffer = null)
        {
            _network = network ?? throw new ArgumentNullException(nameof(network));
            _useRotatingEvaluation = useRotatingEvaluation;

            TrainingSettings = new TrainingRunSettings
            {
                Mode = AiPlayer.LearningMode.WinnerMoves,
                Buffer = criticalBuffer ?? new CriticalSampleBuffer()
            };
        }

        public TrainingRunSettings TrainingSettings { get; }

        public CriticalSampleBuffer CriticalBuffer => TrainingSettings.Buffer;

        /// <summary>Читаемое имя плагина (для логов и диагностики).</summary>
        public string Name => _useRotatingEvaluation
            ? WinnerMovesDescriptor.PluginName + " (Q, ротация)"
            : WinnerMovesDescriptor.PluginName + " (Q)";

        /// <summary>Всего обученных ходов с момента создания плагина (по завершению партий).</summary>
        public long TotalTrainedMoves { get; private set; }

        public PluginMove? ChooseMove(Playfield field)
        {
            if (field == null) throw new ArgumentNullException(nameof(field));

            var best = QBoardSearch.ChooseMove(_network, field);
            return best?.Move;
        }

        /// <summary>
        /// Копит ход текущей партии — и свой, и соперника (обучение — по завершению
        /// партии в <see cref="LearnFromGame"/>). Случайные (ε-greedy) ходы пропускаются.
        /// </summary>
        public void ObserveMove(TranscriptMove move)
        {
            if (move == null) throw new ArgumentNullException(nameof(move));

            if (move.IsRandom) return;

            _pending.Add(move);
        }

        /// <summary>
        /// Обучение по завершению партии: берутся ходы ПОБЕДИТЕЛЯ (соперника, если
        /// выиграл он; свои, если выиграли мы — так сеть закрепляет свои победные
        /// ходы). Цель на клетке k-го хода из n: линейный градиент от
        /// <see cref="NeutralValue"/> (первый ход) до WinnerMoveValue (последний).
        /// При ничьей обучение не выполняется.
        /// </summary>
        public double LearnFromGame(GameTranscript game)
        {
            if (game == null) throw new ArgumentNullException(nameof(game));

            var winner = game.Winner;

            // Ходы победителя: при ничьей winner = Empty — таких ходов нет.
            var winnerMoves = new List<TranscriptMove>();
            foreach (var move in _pending)
                if (move.Player == winner && !move.IsRandom)
                    winnerMoves.Add(move);

            _pending.Clear();

            double totalLoss = 0.0;
            int n = winnerMoves.Count;

            if (n > 0)
            {
                double neutral = NeutralValue;
                double final = TrainingSettings.WinnerMoveValue;
                double lr = TrainingSettings.LearningRate;

                for (int k = 0; k < n; k++)
                {
                    // Линейный градиент: последний ход — final, первый — neutral.
                    double w = n == 1 ? 1.0 : (double)k / (n - 1);
                    double target = neutral + (final - neutral) * w;

                    var move = winnerMoves[k];
                    var field = move.Field;
                    var (originX, originY) = QBoardEncoder.WindowOrigin(
                        move.X, move.Y, field.Width, field.Height);
                    var state = QBoardEncoder.EncodeWindow(field, originX, originY);
                    int chosenIndex = QBoardEncoder.WindowCellIndex(
                        move.X, move.Y, originX, originY);

                    var y = _network.Forward(state);
                    var targets = (double[])y.Clone();
                    targets[chosenIndex] = target;

                    totalLoss += _network.TrainOnExample(state, targets, lr);
                }

                TotalTrainedMoves += n;
            }

            double averageLoss = n > 0 ? totalLoss / n : 0.0;

            TrainingSettings.LastAverageLoss = averageLoss;
            TrainingSettings.EpisodesTrained++;
            TrainingSettings.OnEpisodeCompleted?.Invoke();
            return averageLoss;
        }
    }
}
