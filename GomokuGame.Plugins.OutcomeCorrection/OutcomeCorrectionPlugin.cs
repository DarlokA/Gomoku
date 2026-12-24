using GomokuGame.AI;
using GomokuGame.AI.Training;
using GomokuGame.AI.Training.Targets;
using GomokuGame.GradeMainCore;

namespace GomokuGame.Plugins.OutcomeCorrection
{
    /// <summary>
    /// Режим F (OutcomeCorrection): вознаграждение только за победу.
    /// Ходы победителя — полный дисконт γ^dist, остальные — 0.
    /// Коррекция e_t = y_t − y1_t, где y1_t — оценка выбранного хода сетью.
    /// Своя настройка режима — Discount.
    /// </summary>
    public sealed class OutcomeCorrectionPlugin : GradeMainPluginBase
    {
        public OutcomeCorrectionPlugin(
            NeuralNetwork network,
            bool useRotatingEvaluation = false,
            CriticalSampleBuffer? criticalBuffer = null)
            : base(
                network,
                AiPlayer.LearningMode.OutcomeCorrection,
                new OutcomeCorrectionTarget(),
                useRotatingEvaluation,
                criticalBuffer)
        {
        }
    }
}
