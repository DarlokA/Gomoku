using GomokuGame.AI;
using GomokuGame.AI.Training;
using GomokuGame.AI.Training.Targets;
using GomokuGame.GradeMainCore;

namespace GomokuGame.Plugins.LocalTactical
{
    /// <summary>
    /// Режим E (LocalTactical): локальная тактическая оценка центрального
    /// хода по окну 9×9 (победа, срочная/ранняя защита, развитие линии).
    /// Своих настроек режима нет — пороги зафиксированы в цели.
    /// </summary>
    public sealed class LocalTacticalPlugin : GradeMainPluginBase
    {
        public LocalTacticalPlugin(
            NeuralNetwork network,
            bool useRotatingEvaluation = false,
            CriticalSampleBuffer? criticalBuffer = null)
            : base(
                network,
                AiPlayer.LearningMode.LocalTactical,
                new LocalTacticalTarget(),
                useRotatingEvaluation,
                criticalBuffer)
        {
        }
    }
}
