using GomokuGame.AI;
using GomokuGame.AI.Plugins;
using GomokuGame.GradeMainCore;

namespace GomokuGame.Plugins.DiscountedOutcome
{
    /// <summary>Дескриптор плагина режима B (DiscountedOutcome).</summary>
    public sealed class DiscountedOutcomeDescriptor : GradeMainPluginDescriptorBase
    {
        public const string PluginName = "DiscountedOutcome";

        public override string Name => PluginName;

        public override bool Owns(IGamePlugin plugin) => plugin is DiscountedOutcomePlugin;

        protected override bool ShowDiscount => true;

        protected override IGamePlugin CreatePluginCore(
            NeuralNetwork network,
            bool useRotatingEvaluation,
            CriticalSampleBuffer criticalBuffer) =>
            new DiscountedOutcomePlugin(network, useRotatingEvaluation, criticalBuffer);
    }
}
