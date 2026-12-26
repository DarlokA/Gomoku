using System.Collections.Generic;
using System.IO;
using System.Runtime.CompilerServices;
using GomokuGame.AI;
using GomokuGame.AI.Configuration;
using GomokuGame.AI.Plugins;
using GomokuGame.AI.Training.Targets;
using GomokuGame.Services;

namespace GomokuGame.Plugins.TdOutcome
{
    /// <summary>
    /// Дескриптор плагина режима G (TdOutcome): самостоятельный плагин со своей
    /// Q-сетью (топология <see cref="QBoardTopology"/>: 243 → 128 → 64 → 81).
    /// Сети хранятся в Documents\My Games\GomokuGame\TdOutcome\.
    /// </summary>
    public sealed class TdOutcomeDescriptor : IGamePluginDescriptor
    {
        public const string PluginName = "TdOutcome";

        public const string DefaultNetwork = "default";

        public string Name => PluginName;

        public bool Owns(IGamePlugin plugin) => plugin is TdOutcomePlugin;

        public bool HasNetworks => true;

        public bool SupportsTraining => true;

        public IReadOnlyList<string> GetAvailableNetworks() =>
            PluginNetworkStore.GetNetworkNames(Name);

        public IGamePlugin CreatePlugin(string? networkName)
        {
            var name = string.IsNullOrWhiteSpace(networkName)
                ? DefaultNetwork
                : networkName;

            var path = PluginNetworkStore.NetworkPath(Name, name);
            bool isNew = !File.Exists(path);

            // Новая сеть создаётся сразу с Q-топологией; существующая проверяется
            // на совпадение с ней (AiPlayer.LoadOrCreate).
            var player = PluginNetworkStore.LoadOrCreate(
                Name, name, topology: QBoardTopology.Create());

            if (isNew)
                player.Save();

            var plugin = new TdOutcomePlugin(
                player.Network,
                false,
                player.CriticalBuffer);

            _players.Add(plugin, player);
            return plugin;
        }

        public IGamePlugin? CreateTrainingPlugin(
            NeuralNetwork network,
            bool useRotatingEvaluation,
            CriticalSampleBuffer criticalBuffer) =>
            new TdOutcomePlugin(network, useRotatingEvaluation, criticalBuffer);

        public void SavePlugin(IGamePlugin plugin, string? networkName)
        {
            if (plugin == null) return;
            if (_players.TryGetValue(plugin, out var player))
                player.Save();
        }

        public string? TrainingSettingsPath =>
            PluginNetworkStore.TrainingSettingsPath(Name);

        public NetworkTopology? DefaultTopology => QBoardTopology.Create();

        public double? DefaultDiscount => TdOutcomeTarget.GammaDefault;

        private readonly ConditionalWeakTable<IGamePlugin, AiPlayer> _players = new();
    }
}
