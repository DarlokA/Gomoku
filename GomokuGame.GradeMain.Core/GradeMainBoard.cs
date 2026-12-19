using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using GomokuGame.AI;
using GomokuGame.AI.Plugins;
using GomokuGame.AI.Training;
using GomokuGame.Models;
using GradeMainEncoder = GomokuGame.AI.Training.GradeMain.StateEncoder;

namespace GomokuGame.GradeMainCore
{
    /// <summary>
    /// Общая часть всех плагинов-режимов GradeMain: конвертер поля во
    /// внутреннюю доску и выбор хода после обхода свободных клеток.
    ///
    /// Механика 1-в-1 совпадает с прежним GradeMainNetworkPlugin:
    /// - обход пустых клеток в прежнем порядке (снаружи строки, внутри столбцы);
    /// - четыре плоскости 9×9 вокруг кандидата (StateEncoder GradeMain);
    /// - один числовой выход сети на кандидата (ForwardStateless);
    /// - ротация (TTA) — усреднение по 4 ориентациям, если включена;
    /// - выбор — строгий аргмакс, при равенстве выигрывает первая клетка
    ///   в порядке обхода (как в AiPlayer.ChooseMove).
    /// </summary>
    public static class GradeMainBoard
    {
        /// <summary>
        /// Конвертер универсального поля во внутреннюю доску GradeMain.
        /// Поддерживает произвольные размеры: GameBoard сам проверяет допустимые
        /// размеры (5..30 по каждой оси) и winLength.
        /// </summary>
        public static GameBoard ToGameBoard(Playfield field)
        {
            if (field == null)
                throw new ArgumentNullException(nameof(field));

            // GameBoard сам проверяет допустимые размеры (5..30) и winLength.
            var board = new GameBoard(field.Width, field.Height, field.WinLength);

            for (int y = 0; y < field.Height; y++)
                for (int x = 0; x < field.Width; x++)
                    board[y, x] = field.CellAt(x, y) switch
                    {
                        PlayfieldCell.Own => CellState.Own,
                        PlayfieldCell.Enemy => CellState.Enemy,
                        _ => CellState.Empty
                    };

            return board;
        }

        /// <summary>
        /// Выбор хода по полю: обход свободных клеток, параллельная оценка,
        /// строгий аргмакс. Null — если свободных клеток нет.
        /// </summary>
        public static PluginMove? ChooseMove(
            NeuralNetwork network,
            Playfield field,
            bool useRotatingEvaluation)
        {
            if (network == null)
                throw new ArgumentNullException(nameof(network));
            if (field == null)
                throw new ArgumentNullException(nameof(field));

            var board = ToGameBoard(field);

            // Плагин видит поле как «свои/чужие»: внутренне свои = X.
            const CellState me = CellState.Own;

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
                values[idx] = EvaluateStateless(
                    network, board, r, c, me, useRotatingEvaluation);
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
        public static double EvaluateStateless(
            NeuralNetwork network,
            GameBoard board,
            int row,
            int col,
            CellState me,
            bool useRotatingEvaluation)
        {
            if (useRotatingEvaluation)
            {
                double sum = 0;
                for (int orient = 0; orient < 4; orient++)
                {
                    var input = GradeMainEncoder.Encode(board, row, col, me, orient);
                    sum += network.ForwardStateless(input)[0];
                }
                return sum / 4.0;
            }

            var single = GradeMainEncoder.Encode(board, row, col, me, 0);
            return network.ForwardStateless(single)[0];
        }
    }
}
