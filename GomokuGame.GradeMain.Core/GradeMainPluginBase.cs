using System;
using System.Collections.Generic;
using GomokuGame.AI;
using GomokuGame.AI.Plugins;
using GomokuGame.AI.Training;
using GomokuGame.Models;
using GradeMainEncoder = GomokuGame.AI.Training.GradeMain.StateEncoder;

namespace GomokuGame.GradeMainCore
{
    /// <summary>
    /// Базовый класс плагинов-режимов GradeMain.
    ///
    /// Общая часть (выбор хода, TTA, кодировка x4, восстановление истории из
    /// записи партии, цикл обучения через GameLearningRunner) — здесь.
    /// Режим-наследник задаёт только свою цель обучения (<see cref="ITrainingTarget"/>)
    /// и соответствующий <see cref="AiPlayer.LearningMode"/>; свои настройки
    /// режима (Discount, веса) плагин читает из training.json/CLI.
    ///
    /// ε-greedy и обучающая обвязка (критичность, LastBestCandidate)
    /// остаются у AiPlayer — плагин отвечает только на «поле → ход» и
    /// обучение по записи партии.
    /// </summary>
    public abstract class GradeMainPluginBase : IGamePlugin, ITrainingPlugin
    {
        private readonly NeuralNetwork _network;
        private readonly bool _useRotatingEvaluation;

        /// <summary>
        /// Параметры и состояние обучения плагина (цель режима, коррекция,
        /// lr, буфер критичных семплов, счётчик эпизодов).
        /// По умолчанию совпадают с дефолтами AiPlayer, чтобы путь плагина
        /// совпадал с прежним прямым путём бит-в-бит.
        /// </summary>
        private readonly TrainingRunSettings _training;

        public string Name { get; }

        /// <summary>Буфер критичных семплов, в который плагин кладёт редкие позиции.</summary>
        public CriticalSampleBuffer CriticalBuffer => _training.Buffer;

        /// <summary>Чему и как обучается плагин (параметры общего цикла).</summary>
        public TrainingRunSettings TrainingSettings => _training;

        /// <param name="network">Сеть с входом 324 (окно 9×9 × 4 канала) и одним выходом.</param>
        /// <param name="mode">Режим обучения, реализуемый плагином (для имён/логов).</param>
        /// <param name="target">Цель обучения этого режима.</param>
        /// <param name="useRotatingEvaluation">
        /// Ротация (TTA): усреднение оценки по 4 ориентациям, как
        /// AiPlayer.UseRotatingEvaluation в прежнем пути.
        /// </param>
        /// <param name="criticalBuffer">
        /// Буфер критичных семплов для обучения. По умолчанию — собственный
        /// новый буфер плагина; внешний передаётся, чтобы плагин учился
        /// в тот же буфер, что и игрок/прежний прямой путь (эквивалентность).
        /// </param>
        protected GradeMainPluginBase(
            NeuralNetwork network,
            AiPlayer.LearningMode mode,
            ITrainingTarget target,
            bool useRotatingEvaluation = false,
            CriticalSampleBuffer? criticalBuffer = null)
        {
            if (network == null)
                throw new ArgumentNullException(nameof(network));
            if (target == null)
                throw new ArgumentNullException(nameof(target));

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

            _training = new TrainingRunSettings
            {
                Mode = mode,
                Target = target,
                Buffer = criticalBuffer ?? new CriticalSampleBuffer()
            };

            Name = useRotatingEvaluation
                ? $"{mode} 9x9x4 + TTA"
                : $"{mode} 9x9x4";
        }

        public PluginMove? ChooseMove(Playfield field) =>
            GradeMainBoard.ChooseMove(_network, field, _useRotatingEvaluation);

        // ----- Публичные обучающие примитивы (не часть контракта) -----

        /// <summary>GradeMain кодирует каждую клетку в 4 ориентации.</summary>
        public int TrainingStateCount => 4;

        /// <summary>
        /// Кодировка клетки в обучающий вход сети (4 плоскости 9×9)
        /// для ориентации 0..3 — тот же StateEncoder, что и в прямом пути.
        /// </summary>
        public double[] EncodeState(Playfield field, int x, int y, int orientation)
        {
            if (field == null)
                throw new ArgumentNullException(nameof(field));
            if (orientation < 0 || orientation >= TrainingStateCount)
                throw new ArgumentOutOfRangeException(nameof(orientation),
                    $"Ориентация должна быть 0..{TrainingStateCount - 1}.");

            var board = GradeMainBoard.ToGameBoard(field);

            // Плагин видит поле как «свои/чужие»: внутренне свои = X.
            return GradeMainEncoder.Encode(board, y, x, CellState.Own, orientation);
        }

        /// <summary>
        /// Сетевая оценка хода с внутренней ротацией плагина (TTA),
        /// совпадает с прежней AiPlayer.EvaluateMoveStateless.
        /// </summary>
        public double EvaluateMove(Playfield field, int x, int y)
        {
            if (field == null)
                throw new ArgumentNullException(nameof(field));

            var board = GradeMainBoard.ToGameBoard(field);
            return GradeMainBoard.EvaluateStateless(
                _network, board, y, x, CellState.Own, _useRotatingEvaluation);
        }

        /// <summary>
        /// Один SGD-шаг сети плагина (forward + MSE + backward + шаг) —
        /// тот же NeuralNetwork.TrainOnExample, что и в прямом пути.
        /// </summary>
        public double TrainOnState(double[] state, double target, double learningRate)
        {
            if (state == null)
                throw new ArgumentNullException(nameof(state));

            return _network.TrainOnExample(state, new[] { target }, learningRate);
        }

        /// <summary>
        /// Обучение по нейтральной записи партии. Плагин восстанавливает
        /// историю обучающих примеров из транскрипта (позиция + клетка семпла
        /// + подсказки движка) и прогоняет общий цикл <see cref="GameLearningRunner"/>
        /// со своими параметрами, своей целью и своим буфером.
        ///
        /// Эквивалентность прежнему пути: кодировка клетки семпла на позиции
        /// ДО фактического хода, метрики (длина линии, потенциалы) считаются на
        /// доске с временно поставленным семплом — ровно так же, как это делал
        /// движок в прямом пути, поэтому веса совпадают бит-в-бит.
        /// </summary>
        public double LearnFromGame(GameTranscript game)
        {
            if (game == null)
                throw new ArgumentNullException(nameof(game));

            var history = BuildHistory(game);

            return GameLearningRunner.LearnFromGame(
                _training,
                history,
                game.Winner,
                game.WinLength,
                (state, target, lr) => TrainOnState(state, target[0], lr));
        }

        /// <summary>
        /// Восстановление истории обучения из записи партии.
        /// Случайные ходы (Sample == null) в историю не входят — как и в
        /// прежнем пути, где движок не записывал для них MoveRecord.
        /// </summary>
        private List<MoveRecord> BuildHistory(GameTranscript game)
        {
            var history = new List<MoveRecord>(game.Moves.Count);

            foreach (var move in game.Moves)
            {
                var sample = move.Sample;
                if (sample == null) continue;

                // Позиция ДО фактического хода, со стороны ходящего
                // (внутренне свои = X) — та же, на которой кодировал движок.
                var board = GradeMainBoard.ToGameBoard(move.Field);

                int sr = sample.Y;
                int sc = sample.X;

                // Метрики считаются с временно поставленным семплом —
                // ровно как движок считал их для прежней истории обучения.
                board[sr, sc] = CellState.Own;
                int lineLengthAfter = board.GetLineLengthAt(sr, sc, CellState.Own);
                double attackPotential = board.GetLinePotential(sr, sc, CellState.Own, game.WinLength);
                double opponentPotential = board.GetMaxPotential(CellState.Enemy, game.WinLength);
                board[sr, sc] = CellState.Empty;

                // Гарантированный x4: 4 ориентации той же позиции (семпл убран).
                var allOrientationStates = new double[TrainingStateCount][];
                for (int o = 0; o < TrainingStateCount; o++)
                    allOrientationStates[o] =
                        GradeMainEncoder.Encode(board, sr, sc, CellState.Own, o);

                history.Add(new MoveRecord(allOrientationStates[0], sr, sc, move.Player)
                {
                    LineLengthAfter = lineLengthAfter,
                    AttackPotential = attackPotential,
                    OpponentPotential = opponentPotential,
                    Criticality = sample.Criticality,
                    CriticalityWeight = sample.Weight,
                    IsForcedCorrection = sample.IsForcedCorrection,
                    AllOrientationStates = allOrientationStates,
                    IsCritical = sample.IsCritical,
                    NetworkValue = sample.NetworkValue,
                    IsRandom = sample.IsRandom
                });
            }

            return history;
        }
    }
}
