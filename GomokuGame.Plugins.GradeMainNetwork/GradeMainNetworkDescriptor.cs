using System;
using System.Collections.Generic;
using System.IO;
using GomokuGame.AI;
using GomokuGame.AI.Plugins;
using GomokuGame.Services;

namespace GomokuGame.Plugins.GradeMainNetwork
{
    /// <summary>
    /// Описание сетевого плагина GradeMain для UI и загрузчика плагинов.
    ///
    /// Плагин работает с нейросетями (<see cref="HasNetworks"/> = true): UI
    /// выбирает конкретную сеть внутри плагина. Сети плагина хранятся в
    /// <c>Документы\My Games\GomokuGame\GradeMainNetwork\</c>
    /// (<see cref="PluginNetworkStore"/>), поэтому плагин видит только
    /// совместимые с ним сети и не смешивает их с чужими.
    /// </summary>
    public sealed class GradeMainNetworkDescriptor : IGamePluginDescriptor
    {
        /// <summary>Имя плагина = имя папки его сетей.</summary>
        public const string PluginName = "GradeMainNetwork";

        /// <summary>Имя сети по умолчанию (создаётся при первом запуске).</summary>
        public const string DefaultNetwork = "default";

        public string Name => PluginName;

        /// <summary>Плагин работает с сетями — UI выбирает сеть.</summary>
        public bool HasNetworks => true;

        /// <summary>Сети плагина из его папки хранения.</summary>
        public IReadOnlyList<string> GetAvailableNetworks() =>
            PluginNetworkStore.GetNetworkNames(PluginName);

        /// <summary>
        /// Создать сетевой плагин. Сеть грузится из папки плагина; если такой
        /// сети ещё нет — создаётся новая (топология GradeMain по умолчанию)
        /// и сохраняется в папку, чтобы она появилась в списке выбора.
        /// </summary>
        public IGamePlugin CreatePlugin(string? networkName)
        {
            var name = string.IsNullOrWhiteSpace(networkName)
                ? DefaultNetwork
                : networkName;

            var path = PluginNetworkStore.NetworkPath(PluginName, name);
            bool isNew = !File.Exists(path);

            // LoadOrCreate валидирует топологию и проставляет путь сохранения.
            var player = PluginNetworkStore.LoadOrCreate(PluginName, name);

            // Новая сеть фиксируется в папке плагина — иначе список выбора
            // сетей оставался бы пустым и игра каждый раз стартовала бы со
            // случайной сети.
            if (isNew)
                player.Save();

            var plugin = new GradeMainNetworkPlugin(
                player.Network,
                useRotatingEvaluation: false,
                criticalBuffer: player.CriticalBuffer);

            // Плагин работает с той же сетью, что и player: помним связку,
            // чтобы SavePlugin сохранил обученные веса в файл плагина.
            _players.Add(plugin, player);

            return plugin;
        }

        /// <summary>
        /// Сохранить обученную сеть плагина в его папку
        /// (<c>...\GomokuGame\GradeMainNetwork\*.json</c>).
        /// </summary>
        public void SavePlugin(IGamePlugin plugin, string? networkName)
        {
            if (plugin == null) return;
            if (_players.TryGetValue(plugin, out var player))
                player.Save();
        }

        private readonly System.Runtime.CompilerServices.ConditionalWeakTable<IGamePlugin, AiPlayer> _players = new();
    }
}