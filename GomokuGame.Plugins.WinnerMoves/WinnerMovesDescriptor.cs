using GomokuGame.AI;
using GomokuGame.AI.Plugins;
using GomokuGame.GradeMainCore;

namespace GomokuGame.Plugins.WinnerMoves
{
    /// <summary>
    /// Дескриптор плагина режима H (WinnerMoves): GradeMain-сеть
    /// (окно 9×9×4 вокруг клетки → одна оценка, 324 → 128 → 64 → 1).
    /// Сети хранятся в Documents\My Games\GomokuGame\WinnerMoves\.
    /// </summary>
    public sealed class WinnerMovesDescriptor : GradeMainPluginDescriptorBase
    {
        public const string PluginName = "WinnerMoves";

        public override string Name => PluginName;

        public override bool Owns(IGamePlugin plugin) => plugin is WinnerMovesPlugin;

        protected override IGamePlugin CreatePluginCore(
            NeuralNetwork network,
            bool useRotatingEvaluation,
            CriticalSampleBuffer criticalBuffer) =>
            new WinnerMovesPlugin(network, useRotatingEvaluation, criticalBuffer);
    }
}
