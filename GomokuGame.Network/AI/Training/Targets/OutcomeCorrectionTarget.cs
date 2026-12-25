using System;
using GomokuGame.Models;

namespace GomokuGame.AI.Training.Targets
{
    /// <summary>
    /// Режим F (OutcomeCorrection): обучение по исходу партии с локальным
    /// кредитным присвоением.
    ///
    /// Цель по исходу y_t:
    /// - победа learner'а — ходы победителя с дисконтом γ^dist (dist — расстояние
    ///   до последнего хода победителя), как и раньше;
    /// - ничья — все ходы правильные (y = 1.0): сеть играла на уровне соперника;
    /// - поражение — последние два хода проигравшей стороны неправильные (y = 0),
    ///   остальные ходы проигравшего нейтральные (y = 0.5): они не определили исход.
    ///
    /// Коррекция e_t = y_t − y1_t, где y1_t — оценка сети выбранного хода
    /// (<see cref="MoveRecord.NetworkValue"/>). Обучение идёт к скорректированной
    /// оценке y1_t + α·e_t (α — <see cref="Alpha"/>), то есть оценка сети
    /// подтягивается к исходу на часть коррекции, а не заменяется ей целиком.
    /// </summary>
    public sealed class OutcomeCorrectionTarget : ITrainingTarget
    {
        /// <summary>
        /// Демпфирование шага коррекции α ∈ (0, 1]. При α = 1 target = y_t (тождество);
        /// при α &lt; 1 оценка сети подтягивается к исходу на часть коррекции.
        /// </summary>
        public const double Alpha = 0.3;

        /// <summary>Нейтральная цель: ход не определил исход партии.</summary>
        public const double NeutralTarget = 0.5;

        /// <summary>Цель правильного хода при ничьей (игры на уровне соперника).</summary>
        public const double DrawTarget = 1.0;

        public double Compute(
            MoveRecord move,
            int index,
            TrainingContext context)
        {
            double y;

            if (context.Winner == CellState.Empty)
            {
                // Ничья — все ходы правильные: сеть играла на уровне соперника.
                y = DrawTarget;
            }
            else if (move.Player == context.Winner)
            {
                // Ход победителя — правильный, с дисконтом по расстоянию до победы.
                // Если индекс победного хода неизвестен (страховка), считаем
                // максимальной наградой: победа есть.
                if (context.LastWinnerIndex >= 0)
                {
                    int dist = context.LastWinnerIndex - index;
                    y = Math.Pow(context.Discount, dist);
                }
                else
                {
                    y = 1.0;
                }
            }
            else
            {
                // Поражение: последние два хода проигравшего — неправильные,
                // остальные нейтральные (исход они не определили).
                bool isMistakeTail = context.LoserTailStart >= 0
                    && index >= context.LoserTailStart;
                y = isMistakeTail ? 0.0 : NeutralTarget;
            }

            // Коррекция e_t = y_t − y1_t с демпфированием α:
            // target = y1_t + α·e_t (при α = 1 — тождество target = y_t).
            double y1 = move.NetworkValue;
            double e = y - y1;

            return Math.Clamp(y1 + Alpha * e, 0.0, 1.0);
        }
    }
}
