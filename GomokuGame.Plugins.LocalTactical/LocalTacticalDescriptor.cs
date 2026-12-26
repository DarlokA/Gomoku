using GomokuGame.AI;
using GomokuGame.AI.Plugins;
using GomokuGame.GradeMainCore;

namespace GomokuGame.Plugins.LocalTactical
{
    /// <summary>Дескриптор плагина режима E (LocalTactical).</summary>
    public sealed class LocalTacticalDescriptor : GradeMainPluginDescriptorBase
    {
        public const string PluginName = "LocalTactical";

        public override string Name => PluginName;

        public override bool Owns(IGamePlugin plugin) => plugin is LocalTacticalPlugin;

        protected override IGamePlugin CreatePluginCore(
            NeuralNetwork network,
            bool useRotatingEvaluation,
            CriticalSampleBuffer criticalBuffer) =>
            new LocalTacticalPlugin(network, useRotatingEvaluation, criticalBuffer);
    }
}
