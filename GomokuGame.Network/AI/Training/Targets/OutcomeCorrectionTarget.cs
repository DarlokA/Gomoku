using System;
using GomokuGame.Models;

namespace GomokuGame.AI.Training.Targets
{
    /// <summary>
    /// Режим F (OutcomeCorrection): вознаграждение только за победу.
    /// Цель по исходу y_t: ходы победителя — полный дисконт γ^dist,
    /// остальные ходы и ничья — 0 (наказание).
    /// Коррекция e_t = y_t − y1_t, где y1_t — оценка сети выбранного хода
    /// (<see cref="MoveRecord.NetworkValue"/>). Обучение идёт к скорректированной
    /// оценке y1_t + α·e_t (α — <see cref="Alpha"/>), то есть оценка сети
    /// подтягивается к исходу на часть коррекции, а не заменяется ей целиком.
    /// </summary>
    public sealed class OutcomeCorrectionTarget : ITrainingTarget
    {
        /// <summary>
        /// Демпфирование шага коррекции α ∈ (0, 1]. При α = 1 target = y_t (тождество,
        /// режим F совпадает с абсолютной целью); при α &lt; 1 оценка сети подтягивается
        /// к исходу на часть коррекции e_t = y_t − y1_t.
        /// </summary>
        public const double Alpha = 0.3;

        public double Compute(
            MoveRecord move,
            int index,
            TrainingContext context)
        {
            // Цель по исходу партии: только победа даёт ненулевое вознаграждение.
            double y = 0.0;

            if (context.Winner != CellState.Empty
                && move.Player == context.Winner
                && context.LastWinnerIndex >= 0)
            {
                int dist = context.LastWinnerIndex - index;
                y = Math.Pow(context.Discount, dist);
            }

            // Коррекция e_t = y_t − y1_t, где y1_t — оценка сети выбранного хода.
            // Шаг подтягивания с демпфированием α: target = y1_t + α·e_t.
            // При α = 1 это тождество (target = y_t), при α < 1 оценка сети
            // подтягивается к исходу на часть коррекции — y1_t не сокращается.
            double y1 = move.NetworkValue;
            double e = y - y1;

            return Math.Clamp(y1 + Alpha * e, 0.0, 1.0);
        }
    }
}
