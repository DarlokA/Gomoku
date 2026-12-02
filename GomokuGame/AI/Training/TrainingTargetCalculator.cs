using System;
using System.Collections.Generic;
using GomokuGame.AI.Training.Targets;
using GomokuGame.Models;

namespace GomokuGame.AI.Training
{
    /// <summary>
    /// Расчёт целевых значений обучения — чистая игровая логика,
    /// не зависит от кодировки и внутренней сети. Используется и тренером
    /// GradeMain (прямой путь), и AiPlayer при обучении через плагин.
    /// internal: параметр TrainingContext тоже internal (виден только в сборке).
    /// </summary>
    internal static class TrainingTargetCalculator
    {
        /// <summary>
        /// Индекс последнего хода победителя в истории (-1, если победителя нет
        /// или его ходов в истории не было).
        /// </summary>
        public static int FindLastWinnerIndex(List<MoveRecord> history, CellState winner)
        {
            if (winner == CellState.Empty) return -1;

            for (int i = history.Count - 1; i >= 0; i--)
            {
                if (history[i].Player == winner)
                    return i;
            }

            return -1;
        }

        /// <summary>
        /// Целевое значение для одного хода истории по режиму обучения.
        /// </summary>
        public static double ComputeTarget(
            AiPlayer.LearningMode mode,
            MoveRecord move,
            int index,
            TrainingContext context)
        {
            // Форсированная коррекция: это не реально сыгранный ход, а показанный сети
            // задним числом правильный ответ на прямую угрозу (своя победа или блок чужой).
            // Его цель — объективная критичность момента, а не то, как закончилась вся партия:
            // иначе дисконт по исходу и shaping по чужому потенциалу могут обнулить или даже
            // развернуть сигнал ровно там, где он важнее всего.
            if (move.IsForcedCorrection)
                return Math.Clamp(move.Criticality, 0.0, 1.0);

            var calculator = TrainingTargetFactory.Get(mode);

            return calculator?.Compute(move, index, context) ?? 0.5;
        }
    }
}
