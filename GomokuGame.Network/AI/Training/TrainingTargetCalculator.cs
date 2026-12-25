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
    /// </summary>
    public static class TrainingTargetCalculator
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
        /// Индекс первого из последних двух ходов проигравшей стороны
        /// (Player != winner). -1 — ничья или ходов проигравшего нет.
        /// Если ходов проигравшего меньше двух, возвращается индекс самого
        /// раннего из них (все его ходы считаются ошибочными).
        /// </summary>
        public static int FindLoserTailStart(List<MoveRecord> history, CellState winner)
        {
            if (winner == CellState.Empty) return -1;

            int found = 0;
            int earliest = -1;

            for (int i = history.Count - 1; i >= 0; i--)
            {
                if (history[i].Player == winner) continue;

                found++;
                earliest = i;
                if (found == 2) return i;
            }

            return earliest;
        }

        /// <summary>
        /// Целевое значение для одного хода истории. Приоритет — цель,
        /// заданная плагином в <see cref="TrainingRunSettings.Target"/>;
        /// иначе (прямой путь и старые тесты) — цель по режиму
        /// <see cref="TrainingRunSettings.Mode"/>.
        /// </summary>
        public static double ComputeTarget(
            TrainingRunSettings settings,
            MoveRecord move,
            int index,
            TrainingContext context)
        {
            // Форсированная коррекция не зависит ни от режима, ни от цели:
            // это показанный сети правильный ответ на прямую угрозу.
            if (move.IsForcedCorrection)
                return Math.Clamp(move.Criticality, 0.0, 1.0);

            if (settings.Target != null)
                return settings.Target.Compute(move, index, context);

            return ComputeTarget(settings.Mode, move, index, context);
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
