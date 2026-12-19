using System;
using System.Collections.Generic;
using GomokuGame.AI.Plugins;
// Алиас: имя namespace плагина совпадает с именем класса бота.
using BotPlugin = GomokuGame.AI.Plugins.ThreatBlockBot;

namespace GomokuGame.Plugins.ThreatBlockBot
{
    /// <summary>
    /// Описание правилового бота <see cref="BotPlugin"/> для UI и
    /// загрузчика плагинов. Бот не работает с сетями — в UI сеть для него
    /// не выбирается (<see cref="HasNetworks"/> = false).
    /// </summary>
    public sealed class ThreatBlockBotDescriptor : IGamePluginDescriptor
    {
        /// <summary>Имя плагина (совпадает с именем папки его сетей — не используется).</summary>
        public const string PluginName = "ThreatBlockBot";

        public string Name => PluginName;

        /// <summary>Правиловый бот — сетей нет.</summary>
        public bool HasNetworks => false;

        public IReadOnlyList<string> GetAvailableNetworks() => Array.Empty<string>();

        /// <summary>Создать бота. Имя сети игнорируется (бот не использует сети).</summary>
        public IGamePlugin CreatePlugin(string? networkName) => new BotPlugin();
    }
}