using GomokuGame.AI;
using GomokuGame.AI.Plugins;
using GomokuGame.GradeMainCore;

namespace GomokuGame.Plugins.OutcomeCorrection
{
    /// <summary>Дескриптор плагина режима F (OutcomeCorrection).</summary>
    public sealed class OutcomeCorrectionDescriptor : GradeMainPluginDescriptorBase
    {
        public const string PluginName = "OutcomeCorrection";

        public override string Name => PluginName;

        public override bool Owns(IGamePlugin plugin) => plugin is OutcomeCorrectionPlugin;

        protected override bool ShowDiscount => true;

        protected override IGamePlugin CreatePluginCore(
            NeuralNetwork network,
            bool useRotatingEvaluation,
            CriticalSampleBuffer criticalBuffer) =>
            new OutcomeCorrectionPlugin(network, useRotatingEvaluation, criticalBuffer);
    }
}
