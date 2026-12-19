using GomokuGame.AI;
using GomokuGame.AI.Training;
using GomokuGame.AI.Training.Targets;
using GomokuGame.GradeMainCore;

namespace GomokuGame.Plugins.DiscountedWithShaping
{
    /// <summary>
    /// Режим C (DiscountedWithShaping): дисконтированный исход + небольшой
    /// shaping-бонус за длину линии (максимум +0.1). Своя настройка — Discount.
    /// </summary>
    public sealed class DiscountedWithShapingPlugin : GradeMainPluginBase
    {
        public DiscountedWithShapingPlugin(
            NeuralNetwork network,
            bool useRotatingEvaluation = false,
            CriticalSampleBuffer? criticalBuffer = null)
            : base(
                network,
                AiPlayer.LearningMode.DiscountedWithShaping,
                new DiscountedWithShapingTarget(),
                useRotatingEvaluation,
                criticalBuffer)
        {
        }
    }
}
