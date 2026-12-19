using GomokuGame.AI;
using GomokuGame.AI.Training;
using GomokuGame.AI.Training.Targets;
using GomokuGame.GradeMainCore;

namespace GomokuGame.Plugins.AttackDefenseShaping
{
    /// <summary>
    /// Режим D (AttackDefenseShaping): дисконтированный исход + shaping
    /// по своему потенциалу атаки и потенциалу противника.
    /// Свои настройки режима — Discount, вес атаки (α), вес защиты (β).
    /// </summary>
    public sealed class AttackDefenseShapingPlugin : GradeMainPluginBase
    {
        public AttackDefenseShapingPlugin(
            NeuralNetwork network,
            bool useRotatingEvaluation = false,
            CriticalSampleBuffer? criticalBuffer = null)
            : base(
                network,
                AiPlayer.LearningMode.AttackDefenseShaping,
                new AttackDefenseTarget(),
                useRotatingEvaluation,
                criticalBuffer)
        {
        }
    }
}
