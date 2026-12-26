using GomokuGame.AI;
using GomokuGame.AI.Plugins;
using GomokuGame.GradeMainCore;

namespace GomokuGame.Plugins.DiscountedWithShaping
{
    /// <summary>Дескриптор плагина режима C (DiscountedWithShaping).</summary>
    public sealed class DiscountedWithShapingDescriptor : GradeMainPluginDescriptorBase
    {
        public const string PluginName = "DiscountedWithShaping";

        public override string Name => PluginName;

        public override bool Owns(IGamePlugin plugin) => plugin is DiscountedWithShapingPlugin;

        protected override bool ShowDiscount => true;

        protected override IGamePlugin CreatePluginCore(
            NeuralNetwork network,
            bool useRotatingEvaluation,
            CriticalSampleBuffer criticalBuffer) =>
            new DiscountedWithShapingPlugin(network, useRotatingEvaluation, criticalBuffer);
    }
}
