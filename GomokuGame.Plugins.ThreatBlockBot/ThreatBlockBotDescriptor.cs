using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using GomokuGame.AI.Plugins;
using GomokuGame.Plugins.ThreatBlockBot.Controls;
using GomokuGame.Services;
// Алиас: имя namespace плагина совпадает с именем класса бота.
using BotPlugin = GomokuGame.AI.Plugins.ThreatBlockBot;

namespace GomokuGame.Plugins.ThreatBlockBot
{
    /// <summary>
    /// Описание правилового бота <see cref="BotPlugin"/> для UI и
    /// загрузчика плагинов. Бот не работает с сетями — в UI сеть для него
    /// не выбирается (<see cref="HasNetworks"/> = false), и не поддерживает
    /// обучение (<see cref="SupportsTraining"/> = false, контрола обучения
    /// нет) — в окне обучения такой плагин не выбирается.
    /// </summary>
    public sealed class ThreatBlockBotDescriptor : IGamePluginDescriptor
    {
        /// <summary>Имя плагина (совпадает с именем папки его настроек).</summary>
        public const string PluginName = "ThreatBlockBot";

        public string Name => PluginName;

        public bool Owns(IGamePlugin plugin) => plugin is BotPlugin;

        /// <summary>Правиловый бот — сетей нет.</summary>
        public bool HasNetworks => false;

        /// <summary>Бот не умеет учиться — обучения нет.</summary>
        public bool SupportsTraining => false;

        public IReadOnlyList<string> GetAvailableNetworks() => Array.Empty<string>();

        /// <summary>
        /// Создать бота. Имя сети игнорируется (бот не использует сети).
        /// Вес обороны берётся из игровых настроек плагина (settings.json).
        /// </summary>
        public IGamePlugin CreatePlugin(string? networkName) =>
            new BotPlugin(LoadGameSettings().DefenseWeight);

        /// <summary>Контрол игровых настроек бота (вес обороны).</summary>
        public IPluginSettingsControl? CreateGameSettingsControl() =>
            new BotGameSettingsControl();

        /// <summary>Обучения нет — контрола обучения нет.</summary>
        public IPluginSettingsControl? CreateTrainingSettingsControl() => null;

        /// <summary>Обучения нет — JSON-настроек обучения нет.</summary>
        public string? TrainingSettingsPath => null;

        private static BotGameSettings LoadGameSettings()
        {
            try
            {
                var path = PluginNetworkStore.SettingsPath(PluginName);
                if (File.Exists(path))
                {
                    var loaded = JsonSerializer.Deserialize<BotGameSettings>(
                        File.ReadAllText(path));
                    if (loaded != null) return loaded;
                }
            }
            catch
            {
                // Битый файл — значения по умолчанию.
            }

            return new BotGameSettings();
        }
    }
}