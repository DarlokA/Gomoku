using GomokuGame.AI;
using GomokuGame.AI.Plugins;
using GomokuGame.GradeMainCore;

namespace GomokuGame.Plugins.LineLengthOnly
{
    /// <summary>Дескриптор плагина режима A (LineLengthOnly).</summary>
    public sealed class LineLengthOnlyDescriptor : GradeMainPluginDescriptorBase
    {
        public const string PluginName = "LineLengthOnly";

        public override string Name => PluginName;

        public override bool Owns(IGamePlugin plugin) => plugin is LineLengthOnlyPlugin;

        protected override IGamePlugin CreatePluginCore(
            NeuralNetwork network,
            bool useRotatingEvaluation,
            CriticalSampleBuffer criticalBuffer) =>
            new LineLengthOnlyPlugin(network, useRotatingEvaluation, criticalBuffer);
    }
}
