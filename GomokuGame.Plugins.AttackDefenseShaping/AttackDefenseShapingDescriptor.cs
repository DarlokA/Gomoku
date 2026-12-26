using GomokuGame.AI;
using GomokuGame.AI.Plugins;
using GomokuGame.GradeMainCore;

namespace GomokuGame.Plugins.AttackDefenseShaping
{
    /// <summary>Дескриптор плагина режима D (AttackDefenseShaping).</summary>
    public sealed class AttackDefenseShapingDescriptor : GradeMainPluginDescriptorBase
    {
        public const string PluginName = "AttackDefenseShaping";

        public override string Name => PluginName;

        public override bool Owns(IGamePlugin plugin) => plugin is AttackDefenseShapingPlugin;

        protected override bool ShowDiscount => true;

        protected override bool ShowAttackDefense => true;

        protected override IGamePlugin CreatePluginCore(
            NeuralNetwork network,
            bool useRotatingEvaluation,
            CriticalSampleBuffer criticalBuffer) =>
            new AttackDefenseShapingPlugin(network, useRotatingEvaluation, criticalBuffer);
    }
}
