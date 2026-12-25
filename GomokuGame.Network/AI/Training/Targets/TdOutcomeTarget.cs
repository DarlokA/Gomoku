using System;
using GomokuGame.Models;

namespace GomokuGame.AI.Training.Targets
{
    /// <summary>
    /// Режим G (TdOutcome): TD-цель для Q-сети «вся доска → оценка клетки».
    ///
    /// Терминальный ход (последний семпл партии):
    ///   победа learner'а → 1.0, поражение → 0.0, ничья → 0.5.
    /// Промежуточный ход:
    ///   V_t = 0.5 + γ·(V_{t+1} − 0.5),
    /// где V_{t+1} — оценка сети следующего хода (NetworkValue). Если следующий
    /// ход сделал другой игрок (self-play), применяется negamax: 0.5 − V_{t+1}.
    /// Если следующий ход случайный (ε-greedy), bootstrap обрывается: V_{t+1} = 0.5.
    ///
    /// Демпфирование: target = y1 + α·(V_t − y1), α = 0.3 (y1 — свежий выход сети
    /// для выбранной клетки), с обрезкой в [0, 1].
    /// </summary>
    public static class TdOutcomeTarget
    {
        /// <summary>Демпфирование шага коррекции α.</summary>
        public const double Alpha = 0.3;

        /// <summary>Дисконт γ по умолчанию для режима G.</summary>
        public const double GammaDefault = 0.95;

        /// <summary>Нейтральное значение (ничья / обрыв bootstrap).</summary>
        public const double Neutral = 0.5;

        /// <summary>Терминальная цель по исходу партии для хода игрока player.</summary>
        public static double Terminal(CellState winner, CellState player)
        {
            if (winner == CellState.Empty) return Neutral;
            return winner == player ? 1.0 : 0.0;
        }

        /// <summary>
        /// TD-цель V_t для хода move. next — следующий семпл истории (null для
        /// последнего семпла партии — тогда цель терминальная по winner).
        /// </summary>
        public static double ComputeV(
            MoveRecord move,
            MoveRecord? next,
            CellState winner,
            double gamma)
        {
            if (next == null)
                return Terminal(winner, move.Player);

            double vNext = next.IsRandom ? Neutral : next.NetworkValue;
            double vFromMover = next.Player == move.Player
                ? vNext
                : 1.0 - vNext;

            return Neutral + gamma * (vFromMover - Neutral);
        }

        /// <summary>
        /// Демпфированная цель для выхода выбранной клетки: y1 + α·(V − y1),
        /// с обрезкой в [0, 1].
        /// </summary>
        public static double ApplyDamping(
            double y1,
            double v,
            double alpha = Alpha)
        {
            double target = y1 + alpha * (v - y1);
            return Math.Clamp(target, 0.0, 1.0);
        }
    }
}
