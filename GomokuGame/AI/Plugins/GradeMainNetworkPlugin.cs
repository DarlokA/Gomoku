using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using GomokuGame.AI.Training;
using GomokuGame.Models;

namespace GomokuGame.AI.Plugins
{
    /// <summary>
    /// Первый плагин поверх существующей сети GradeMain {324,128,64,1}.
    ///
    /// Внутри — прежняя механика выбора хода, без переобучения и без
    /// изменения порядка вычислений:
    /// - конвертер универсального поля во внутреннюю доску (свои=X, чужие=O);
    /// - обход пустых клеток в прежнем порядке (снаружи строки, внутри столбцы);
    /// - четыре плоскости 9×9 вокруг кандидата (StateEncoder GradeMain);
    /// - один числовой выход сети на кандидата (ForwardStateless);
    /// - ротация (TTA) — усреднение по 4 ориентациям, если включена;
    /// - выбор — строгий аргмакс, при равенстве выигрывает первая клетка
    ///   в порядке обхода (как в AiPlayer.ChooseMove).
    ///
    /// ε-greedy и обучающая обвязка (критичность, LastBestCandidate)
    /// остаются у AiPlayer — плагин отвечает только на «поле → ход».
    /// </summary>
    public sealed class GradeMainNetworkPlugin : ITrainingMovePlugin
    {
        private readonly NeuralNetwork _network;
        private readonly bool _useRotatingEvaluation;

        public string Name { get; }

        /// <param name="network">Сеть с входом 324 (окно 9×9 × 4 канала) и одним выходом.</param>
        /// <param name="useRotatingEvaluation">
        /// Ротация (TTA): усреднение оценки по 4 ориентациям, как
        /// AiPlayer.UseRotatingEvaluation в прежнем пути.
        /// </param>
        public GradeMainNetworkPlugin(
            NeuralNetwork network,
            bool useRotatingEvaluation = false)
        {
            if (network == null)
                throw new ArgumentNullException(nameof(network));

            if (network.InputSize != GradeMain.StateEncoder.InputSize)
                throw new ArgumentException(
                    $"Плагин ожидает сеть с входом {GradeMain.StateEncoder.InputSize} " +
                    $"(окно {GradeMain.StateEncoder.WindowSize}×{GradeMain.StateEncoder.WindowSize} " +
                    $"x {GradeMain.StateEncoder.Channels} канала), " +
                    $"получена сеть с входом {network.InputSize}.",
                    nameof(network));

            if (network.OutputSize != 1)
                throw new ArgumentException(
                    $"Плагин ожидает один числовой выход, " +
                    $"получено выходов: {network.OutputSize}.",
                    nameof(network));

            _network = network;
            _useRotatingEvaluation = useRotatingEvaluation;

            Name = useRotatingEvaluation
                ? "GradeMain 9x9x4 + TTA"
                : "GradeMain 9x9x4";
        }

        public PluginMove? ChooseMove(Playfield field)
        {
            if (field == null)
                throw new ArgumentNullException(nameof(field));

            // Конвертер входа: универсальное поле -> внутренняя доска.
            var board = ToGameBoard(field);

            // Плагин видит поле как «свои/чужие»: внутренне свои = X.
            const CellState me = CellState.X;

            // Обход поля в прежнем порядке: сначала строки (Y), затем столбцы (X).
            var empties = new List<(int Row, int Col)>();
            for (int y = 0; y < field.Height; y++)
                for (int x = 0; x < field.Width; x++)
                    if (board[y, x] == CellState.Empty)
                        empties.Add((y, x));

            if (empties.Count == 0) return null;

            // Оценка кандидатов: кодирование читает доску, запись — по индексу,
            // состояние сети не меняется (ForwardStateless). Результат
            // не зависит от расписания потоков — как в прежнем Parallel.For.
            var values = new double[empties.Count];

            Parallel.For(0, empties.Count, idx =>
            {
                var (r, c) = empties[idx];
                values[idx] = EvaluateStateless(board, r, c, me);
            });

            // Прежний алгоритм выбора: строгий аргмакс, первый максимум
            // в порядке обхода выигрывает ничью.
            int bestIdx = 0;
            double bestValue = values[0];

            for (int i = 1; i < values.Length; i++)
            {
                if (values[i] > bestValue)
                {
                    bestValue = values[i];
                    bestIdx = i;
                }
            }

            var (bestRow, bestCol) = empties[bestIdx];

            // Конвертер выхода: строка/столбец -> X (столбец), Y (строка).
            return new PluginMove(bestCol, bestRow);
        }

        /// <summary>
        /// Оценка кандидата — копия прежней AiPlayer.EvaluateMoveStateless:
        /// TTA = среднее по ориентациям 0..3, иначе одиночный проход.
        /// </summary>
        private double EvaluateStateless(GameBoard board, int row, int col, CellState me)
        {
            if (_useRotatingEvaluation)
            {
                double sum = 0;
                for (int orient = 0; orient < 4; orient++)
                {
                    var input = GradeMain.StateEncoder.Encode(board, row, col, me, orient);
                    sum += _network.ForwardStateless(input)[0];
                }
                return sum / 4.0;
            }

            var single = GradeMain.StateEncoder.Encode(board, row, col, me, 0);
            return _network.ForwardStateless(single)[0];
        }

        // ----- Обучение через плагин (ITrainingMovePlugin) -----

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

            var board = ToGameBoard(field);

            // Плагин видит поле как «свои/чужие»: внутренне свои = X.
            return GradeMain.StateEncoder.Encode(board, y, x, CellState.X, orientation);
        }

        /// <summary>
        /// Сетевая оценка хода с внутренней ротацией плагина (TTA),
        /// совпадает с прежней AiPlayer.EvaluateMoveStateless.
        /// </summary>
        public double EvaluateMove(Playfield field, int x, int y)
        {
            if (field == null)
                throw new ArgumentNullException(nameof(field));

            var board = ToGameBoard(field);
            return EvaluateStateless(board, y, x, CellState.X);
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
        /// Конвертер универсального поля во внутреннюю доску GradeMain.
        /// Сеть обучена на квадратном окне, поэтому первая реализация
        /// поддерживает квадратные поля в привычных GameBoard пределах.
        /// </summary>
        private static GameBoard ToGameBoard(Playfield field)
        {
            if (field.Width != field.Height)
                throw new NotSupportedException(
                    $"Плагин '{nameof(GradeMainNetworkPlugin)}' поддерживает только " +
                    $"квадратные поля, получено {field.Width}×{field.Height}.");

            // GameBoard сам проверит допустимые размеры (5..30) и winLength.
            var board = new GameBoard(field.Width, field.WinLength);

            for (int y = 0; y < field.Height; y++)
                for (int x = 0; x < field.Width; x++)
                    board[y, x] = field.CellAt(x, y) switch
                    {
                        PlayfieldCell.Own => CellState.X,
                        PlayfieldCell.Enemy => CellState.O,
                        _ => CellState.Empty
                    };

            return board;
        }
    }
}
