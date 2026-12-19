using GomokuGame.AI;
using GomokuGame.AI.Training;
using GomokuGame.AI.Training.Targets;
using GomokuGame.GradeMainCore;

namespace GomokuGame.Plugins.DiscountedOutcome
{
    /// <summary>
    /// Режим B (DiscountedOutcome): дисконтированный финальный исход,
    /// ходы победителя — 0.5 + 0.5·γ^dist. Своя настройка режима — Discount.
    /// </summary>
    public sealed class DiscountedOutcomePlugin : GradeMainPluginBase
    {
        public DiscountedOutcomePlugin(
            NeuralNetwork network,
            bool useRotatingEvaluation = false,
            CriticalSampleBuffer? criticalBuffer = null)
            : base(
                network,
                AiPlayer.LearningMode.DiscountedOutcome,
                new DiscountedOutcomeTarget(),
                useRotatingEvaluation,
                criticalBuffer)
        {
        }
    }
}
