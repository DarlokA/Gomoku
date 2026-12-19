using GomokuGame.AI;
using GomokuGame.AI.Training;
using GomokuGame.AI.Training.Targets;
using GomokuGame.GradeMainCore;

namespace GomokuGame.Plugins.LineLengthOnly
{
    /// <summary>
    /// Режим A (LineLengthOnly): цель — только длина линии.
    /// Победа/поражение в цели не учитываются.
    /// </summary>
    public sealed class LineLengthOnlyPlugin : GradeMainPluginBase
    {
        public LineLengthOnlyPlugin(
            NeuralNetwork network,
            bool useRotatingEvaluation = false,
            CriticalSampleBuffer? criticalBuffer = null)
            : base(
                network,
                AiPlayer.LearningMode.LineLengthOnly,
                new LineLengthTarget(),
                useRotatingEvaluation,
                criticalBuffer)
        {
        }
    }
}
