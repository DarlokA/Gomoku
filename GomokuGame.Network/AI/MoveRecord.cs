using GomokuGame.Models;

namespace GomokuGame.AI
{
    public class MoveRecord
    {
        public double[] State { get; }
        public int Row { get; }
        public int Col { get; }
        public CellState Player { get; }

        /// <summary>Индекс клетки хода в State (в окне 9×9 для Q-сети); -1 — не задан (тогда CellIndex(Col, Row)).</summary>
        public int StateCellIndex { get; set; } = -1;

        public int LineLengthAfter { get; set; }
        public double AttackPotential { get; set; }
        public double OpponentPotential { get; set; }

        // объективная критичность момента (0..1), посчитанная MoveCriticality
        // именно для ЭТОГО хода, в момент его выбора — не зависит от исхода партии.
        public double Criticality { get; set; } = 0.0;

        // true, если это не реально сыгранный ход, а подмена — тот самый
        // mostCritical, который должен был выиграть/заблокировать угрозу, но не был сыгран.
        public bool IsForcedCorrection { get; set; } = false;

        /// <summary>
        /// Вес семпла в обучении.
        /// 1.0 — обычный ход.
        /// 3.0 — правильный критический ход.
        /// 5.0 — пропуск победы или угрозы.
        /// </summary>
        public double CriticalityWeight { get; set; } = 1.0;

        /// <summary>Заполнено для ВСЕХ семплов обучения — 4 симметрии для гарантированного x4.</summary>
        public double[][]? AllOrientationStates { get; set; }

        /// <summary>true только для редких критичных ходов (вес ≥ 5.0) — идёт в постоянный CriticalBuffer.</summary>
        public bool IsCritical { get; set; } = false;

        /// <summary>
        /// Оценка сети выбранного хода (y1_t) на момент выбора.
        /// Используется режимом F: коррекция e_t = y_t − y1_t.
        /// </summary>
        public double NetworkValue { get; set; } = 0.0;

        /// <summary>true — ход был ε-greedy случайным (не обучается, bootstrap обрывается).</summary>
        public bool IsRandom { get; set; } = false;

        public MoveRecord(double[] state, int row, int col, CellState player)
        {
            State = state;
            Row = row;
            Col = col;
            Player = player;
        }
    }
}