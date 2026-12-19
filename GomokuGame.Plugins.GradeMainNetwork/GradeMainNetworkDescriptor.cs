using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using GomokuGame.AI;
using GomokuGame.AI.Plugins;
using GomokuGame.Plugins.GradeMainNetwork.Controls;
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
    ///
    /// Плагин поддерживает обучение (<see cref="SupportsTraining"/> = true,
    /// реализует <see cref="ITrainingPlugin"/>): для окна обучения он отдаёт
    /// контрол настроек обучения, а его JSON-файл читает CLI-тренер.
    /// </summary>
    public sealed class GradeMainNetworkDescriptor : IGamePluginDescriptor
    {
        /// <summary>Имя плагина = имя папки его сетей и настроек.</summary>
        public const string PluginName = "GradeMainNetwork";

        /// <summary>Имя сети по умолчанию (создаётся при первом запуске).</summary>
        public const string DefaultNetwork = "default";

        public string Name => PluginName;

        /// <summary>Плагин работает с сетями — UI выбирает сеть.</summary>
        public bool HasNetworks => true;

        /// <summary>Плагин умеет учиться — доступен в окне обучения.</summary>
        public bool SupportsTraining => true;

        /// <summary>Сети плагина из его папки хранения.</summary>
        public IReadOnlyList<string> GetAvailableNetworks() =>
            PluginNetworkStore.GetNetworkNames(PluginName);

        /// <summary>
        /// Создать сетевой плагин. Сеть грузится из папки плагина; если такой
        /// сети ещё нет — создаётся новая (топология GradeMain по умолчанию)
        /// и сохраняется в папку, чтобы она появилась в списке выбора.
        /// Игровые настройки (TTA) берутся из JSON-файла плагина.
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

            var gameSettings = LoadGameSettings();

            var plugin = new GradeMainNetworkPlugin(
                player.Network,
                useRotatingEvaluation: gameSettings.UseRotatingEvaluation,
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

        /// <summary>Контрол игровых настроек плагина (TTA).</summary>
        public IPluginSettingsControl? CreateGameSettingsControl() =>
            new GradeMainGameSettingsControl();

        /// <summary>Контрол настроек обучения плагина (JSON training.json).</summary>
        public IPluginSettingsControl? CreateTrainingSettingsControl() =>
            new GradeMainTrainingSettingsControl();

        /// <summary>JSON-файл настроек обучения — его читает CLI-тренер.</summary>
        public string? TrainingSettingsPath =>
            PluginNetworkStore.TrainingSettingsPath(PluginName);

        private static GradeMainGameSettings LoadGameSettings()
        {
            try
            {
                var path = PluginNetworkStore.SettingsPath(PluginName);
                if (File.Exists(path))
                {
                    var loaded = JsonSerializer.Deserialize<GradeMainGameSettings>(
                        File.ReadAllText(path));
                    if (loaded != null) return loaded;
                }
            }
            catch
            {
                // Битый файл — значения по умолчанию.
            }

            return new GradeMainGameSettings();
        }

        private readonly System.Runtime.CompilerServices.ConditionalWeakTable<IGamePlugin, AiPlayer> _players = new();
    }
}